using System.Globalization;
using Nightglass.Core.Device;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Performance;
namespace Nightglass.Platform.Linux;

public sealed class SystemControls(AppPaths paths, Action<string> log) : ISystemControls
{
    static string[] Folders(string at) { try { return Directory.GetDirectories(at); } catch (DirectoryNotFoundException) { return []; } }

    // ---- Battery, sound, brightness

    static readonly Lazy<string?> BatteryFolder = new(() => Folders("/sys/class/power_supply").FirstOrDefault(d => Tool.Read(d + "/type") == "Battery" && Tool.Read(d + "/scope") != "Device"));
    public BatteryInfo? Battery
    {
        get
        {
            if (BatteryFolder.Value is not { } b || Tool.Number(b + "/capacity") is not { } percent) return null;
            var volts = (Tool.Number(b + "/voltage_now") ?? 0) / 1e6;
            double? Value(string energy, string charge) => Tool.Number($"{b}/{energy}") is { } e ? Math.Abs(e) / 1e6 : Tool.Number($"{b}/{charge}") is { } c && volts > 0 ? Math.Abs(c) / 1e6 * volts : null;
            var (watts, now, full) = (Value("power_now", "current_now"), Value("energy_now", "charge_now"), Value("energy_full", "charge_full"));
            var state = Tool.Read(b + "/status");
            TimeSpan? left = watts is > .5 && now is { } h ? state == "Discharging" ? TimeSpan.FromHours(h / watts.Value) : state == "Charging" && full is { } f ? TimeSpan.FromHours(Math.Max(0, f - h) / watts.Value) : null : null;
            return new((int)Math.Clamp(percent, 0, 100), state is "Charging" or "Full" or "Not charging", left, watts);
        }
    }

    static (int Volume, bool Muted)? Sound() => Tool.Run("wpctl", "get-volume", "@DEFAULT_AUDIO_SINK@") is { Ok: true } a && a.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [_, var n, ..] && double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? ((int)Math.Round(v * 100), a.Text.Contains("MUTED")) : null;
    public int? Volume { get => Sound()?.Volume; set { if (value is { } v) Tool.Run("wpctl", "set-volume", "@DEFAULT_AUDIO_SINK@", $"{Math.Clamp(v, 0, 100)}%"); } }
    public bool Muted { get => Sound()?.Muted ?? false; set => Tool.Run("wpctl", "set-mute", "@DEFAULT_AUDIO_SINK@", value ? "1" : "0"); }

    static readonly Lazy<string?> Light = new(() => Folders("/sys/class/backlight").OrderByDescending(d => Tool.Number(d + "/max_brightness") ?? 0).FirstOrDefault());
    public int? Brightness
    {
        get => Light.Value is { } l && Tool.Number(l + "/brightness") is { } now && Tool.Number(l + "/max_brightness") is > 0 and var most ? (int)Math.Round(Math.Sqrt((double)now / most) * 100) : null; // squared, because eyes notice steps of the same ratio
        set
        {
            if (value is not { } v || Light.Value is not { } l || Tool.Number(l + "/max_brightness") is not (> 0 and var most)) return;
            var share = Math.Clamp(v, 1, 100) / 100.0;
            Tool.Run("busctl", "call", "org.freedesktop.login1", "/org/freedesktop/login1/session/auto", "org.freedesktop.login1.Session", "SetBrightness", "ssu", "backlight", Path.GetFileName(l), Math.Max(1, (long)(share * share * most)).ToString(CultureInfo.InvariantCulture));
        }
    }

    // gamescope chooses the best mode by itself.
    public DisplayModeInfo? CurrentDisplayMode => null;
    public IReadOnlyList<DisplayModeInfo> DisplayModes => [];
    public bool SetDisplayMode(DisplayModeInfo mode) => false;

    // ---- Networks

    public bool Online => (Tool.Read("/proc/net/route") ?? "").Split('\n').Skip(1).Any(l => l.Split('\t') is { Length: > 7 } f && f[1] == "00000000" && f[7] == "00000000")
        || (Tool.Read("/proc/net/ipv6_route") ?? "").Split('\n').Any(l => l.StartsWith("00000000000000000000000000000000 00 ", StringComparison.Ordinal) && !l.EndsWith(" lo", StringComparison.Ordinal));

    public async Task<bool?> GetRadioAsync(RadioKind kind)
    {
        if (kind == RadioKind.WiFi)
        {
            if (!Folders("/sys/class/net").Any(d => Directory.Exists(d + "/wireless") || Directory.Exists(d + "/phy80211"))) return null;
            return (await Tool.RunAsync("nmcli", ["radio", "wifi"])) is { Ok: true } a ? a.Text.Trim() == "enabled" : null;
        }
        if (Folders("/sys/class/bluetooth").Length == 0) return null;
        var show = await Tool.RunAsync("bluetoothctl", ["show"], 5);
        return show.Text.Contains("Powered:") ? show.Text.Contains("Powered: yes") : null;
    }
    public async Task<bool> SetRadioAsync(RadioKind kind, bool on)
    {
        if (kind == RadioKind.WiFi) return (await Tool.RunAsync("nmcli", ["radio", "wifi", on ? "on" : "off"])).Ok;
        if (on) await Tool.RunAsync("rfkill", ["unblock", "bluetooth"]);
        return (await Tool.RunAsync("bluetoothctl", ["power", on ? "on" : "off"])).Ok;
    }

    /// <summary>nmcli separates with ":" and writes a real one as "\:".</summary>
    internal static List<string> Fields(string line)
    {
        var all = new List<string>(); var now = new System.Text.StringBuilder();
        for (var i = 0; i < line.Length; i++) if (line[i] == '\\' && i + 1 < line.Length) now.Append(line[++i]); else if (line[i] == ':') { all.Add(now.ToString()); now.Clear(); } else now.Append(line[i]);
        all.Add(now.ToString());
        return all;
    }
    public async Task<IReadOnlyList<WifiNetwork>> ScanWifiAsync()
    {
        var a = await Tool.RunAsync("nmcli", ["-t", "-f", "IN-USE,SSID,SIGNAL,SECURITY", "dev", "wifi", "list", "--rescan", "yes"], 25);
        if (!a.Ok) a = await Tool.RunAsync("nmcli", ["-t", "-f", "IN-USE,SSID,SIGNAL,SECURITY", "dev", "wifi", "list"]);
        return [.. a.Text.Split('\n').Select(Fields).Where(f => f.Count >= 4 && f[1].Length > 0)
            .Select(f => (Net: new WifiNetwork(f[1], int.TryParse(f[2], out var s) ? Math.Clamp((s + 24) / 25, 1, 4) : 1, f[3].Length > 0, f[0] == "*"), Signal: s))
            .GroupBy(n => n.Net.Name).Select(g => g.OrderByDescending(n => n.Net.Connected).ThenByDescending(n => n.Signal).First()).OrderByDescending(n => n.Net.Connected).ThenByDescending(n => n.Signal).Select(n => n.Net)];
    }
    public async Task<string?> ConnectWifiAsync(string name, string? password)
    {
        // A network that is already known connects without its password.
        if (string.IsNullOrEmpty(password) && (await Tool.RunAsync("nmcli", ["-w", "25", "connection", "up", "id", name], 30)).Ok) return null;
        string[] with = string.IsNullOrEmpty(password) ? [] : ["password", password];
        var a = await Tool.RunAsync("nmcli", ["-w", "30", "device", "wifi", "connect", name, .. with], 40);
        if (a.Ok) return null;
        log($"Wi-Fi: {a.Errors.Trim()}");
        if (with.Length > 0) await Tool.RunAsync("nmcli", ["connection", "delete", "id", name]); // or the wrong password would stay
        return a.Errors.Contains("ecrets were required") || a.Errors.Contains("property is") ? "The password is not right." : a.Errors.Trim().Split('\n')[0];
    }

    public async Task<IReadOnlyList<BluetoothDevice>> FindBluetoothAsync()
    {
        await Tool.RunAsync("bluetoothctl", ["--timeout", "8", "scan", "on"], 12);
        var known = (await PairedBluetoothAsync()).ToDictionary(d => d.Id);
        return [.. (await DevicesAsync()).Where(d => known.ContainsKey(d.Id) || d.Name.Replace('-', ':') != d.Id).Select(d => known.GetValueOrDefault(d.Id) ?? new BluetoothDevice(d.Id, d.Name, false)).OrderByDescending(d => d.Connected).ThenByDescending(d => d.Paired).ThenBy(d => d.Name)];
    }
    static async Task<List<(string Id, string Name)>> DevicesAsync(params string[] which) =>
        [.. (await Tool.RunAsync("bluetoothctl", ["devices", .. which], 5)).Text.Split('\n').Select(l => l.Trim().Split(' ', 3)).Where(p => p is ["Device", _, _]).Select(p => (p[1], p[2])).DistinctBy(d => d.Item1)];
    public async Task<IReadOnlyList<BluetoothDevice>> PairedBluetoothAsync()
    {
        var connected = (await DevicesAsync("Connected")).Select(d => d.Id).ToHashSet();
        return [.. (await DevicesAsync("Paired")).Select(d => new BluetoothDevice(d.Id, d.Name, true, connected.Contains(d.Id))).OrderByDescending(d => d.Connected).ThenBy(d => d.Name)];
    }
    public async Task<string?> ForgetBluetoothAsync(string id) => await Tool.RunAsync("bluetoothctl", ["remove", id], 10) is { Ok: false } a && (await DevicesAsync("Paired")).Any(d => d.Id == id) ? a.Text.Trim() is { Length: > 0 } why ? why : "The device could not be removed." : null;
    public async Task<string?> PairBluetoothAsync(string id)
    {
        await Tool.RunAsync("bluetoothctl", ["trust", id]);
        var pair = await Tool.RunAsync("bluetoothctl", ["--agent", "NoInputNoOutput", "--timeout", "25", "pair", id], 30);
        var on = await Tool.RunAsync("bluetoothctl", ["connect", id], 20);
        if (on.Ok || pair.Ok || pair.Text.Contains("AlreadyExists")) return null;
        log($"Bluetooth: {pair.Text.Trim()} {on.Text.Trim()}");
        return "The device did not answer. Put it in pairing mode and try again.";
    }

    // ---- Power. A small part of the system with more rights does the writing, see launchr-power.

    public static DeviceModel Device { get; } = new(Dmi("sys_vendor"), Dmi("product_name"), Dmi("product_version"));
    const string Platform = "/sys/firmware/acpi/platform_profile";
    /// <summary>The kernel's words for the modes of a Legion, which its own buttons change as well.</summary>
    internal static PerformanceProfile? ProfileOf(string? word) => word switch { "low-power" or "quiet" => PerformanceProfile.BatterySaver, "balanced" => PerformanceProfile.Balanced, "performance" or "balanced-performance" or "max-power" => PerformanceProfile.Performance, _ => null };
    static readonly Lazy<bool> Modes = new(() => (Device.LegionGoS || Device.LegionGo) && (Tool.Read(Platform + "_choices") ?? "").Split(' ') is var all && all.Contains("low-power") && all.Contains("balanced") && all.Contains("performance"));
    public bool HasDeviceModes => Modes.Value || Device.SteamDeck;
    public int? Watts(PerformanceProfile profile) => HasDeviceModes ? DevicePower.Watts(Device, DevicePower.ModeOf(profile)) : null;
    public IReadOnlyList<(string Button, string Name)> ExtraButtons => Device.Buttons;
    public PerformanceProfile? ActiveProfile => Modes.Value ? ProfileOf(Tool.Read(Platform)) : Enum.TryParse<PerformanceProfile>(Tool.Read(Active), out var p) ? HasDeviceModes ? DevicePower.ProfileOf(DevicePower.ModeOf(p)) : p : null;
    const string Active = "/run/launchr/power";
    static bool Unit(string name) => Tool.Run("systemctl", "--no-ask-password", "start", $"launchr-power@{name}.service").Ok;
    public bool ApplyProfile(PerformanceProfile profile) => Unit(profile.ToString());
    public bool RestoreOriginalPower() => Unit("Restore");

    // ---- Measuring

    static readonly (string Name, string Folder)[] Sensors = [.. Folders("/sys/class/hwmon").Select(d => (Tool.Read(d + "/name") ?? "", d))];
    static string? Sensor(params string[] names) => names.Select(n => Sensors.FirstOrDefault(s => s.Name == n).Folder).FirstOrDefault(f => f is not null);
    static readonly string? Gpu = Sensor("amdgpu", "nouveau", "i915", "xe"), Cpu = Sensor("k10temp", "zenpower", "coretemp"), Board = Sensor("acpitz");
    static double? Thousandths(string? folder, string file) => folder is not null && Tool.Number($"{folder}/{file}") is { } n ? n / 1000.0 : null;
    (long Busy, long All) _cpu;

    public PerformanceSample Sample()
    {
        var first = (Tool.Read("/proc/stat") ?? "").Split('\n')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(v => long.TryParse(v, out var n) ? n : 0).ToArray();
        double percent = 0;
        if (first.Length > 7)
        {
            var all = first.Take(8).Sum(); var busy = all - first[3] - first[4];
            if (_cpu.All > 0 && all > _cpu.All) percent = 100.0 * (busy - _cpu.Busy) / (all - _cpu.All);
            _cpu = (busy, all);
        }
        var memory = (Tool.Read("/proc/meminfo") ?? "").Split('\n').Select(l => l.Split(':')).Where(p => p.Length == 2).ToDictionary(p => p[0], p => double.TryParse(p[1].Replace("kB", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n / 1048576 : 0);
        var total = memory.GetValueOrDefault("MemTotal");
        var card = Gpu + "/device";
        var clocks = Folders("/sys/devices/system/cpu/cpufreq").Select(d => Tool.Number(d + "/scaling_cur_freq")).OfType<long>().ToArray();
        var gpuWatts = Gpu is null ? null : Tool.Number(Gpu + "/power1_average") ?? Tool.Number(Gpu + "/power1_input");
        return new(Math.Clamp(percent, 0, 100), Tool.Number(card + "/gpu_busy_percent"), total - memory.GetValueOrDefault("MemAvailable"), total)
        {
            CpuMhz = clocks.Length > 0 ? clocks.Max() / 1000.0 : null, CpuCelsius = Thousandths(Cpu, "temp1_input"), GpuCelsius = Thousandths(Gpu, "temp1_input"), DeviceCelsius = Thousandths(Board, "temp1_input"),
            GpuFanRpm = Gpu is null ? null : Tool.Number(Gpu + "/fan1_input") is { } fan ? fan : Sensors.Select(s => Tool.Number(s.Folder + "/fan1_input")).FirstOrDefault(f => f is not null),
            GpuWatts = gpuWatts / 1e6, VramUsedGb = Tool.Number(card + "/mem_info_vram_used") is { } v ? v / (double)(1L << 30) : null
        };
    }

    // ---- Pictures and facts

    public async Task<string> CaptureScreenAsync()
    {
        Directory.CreateDirectory(paths.Captures);
        var file = Path.Combine(paths.Captures, $"{DateTime.Now:yyyy-MM-dd HH-mm-ss}.png");
        if (Environment.GetEnvironmentVariable("GAMESCOPE_WAYLAND_DISPLAY") is { Length: > 0 }) await Tool.RunAsync("gamescopectl", ["screenshot", file]); else await Tool.RunAsync("spectacle", ["-b", "-n", "-f", "-o", file], 20);
        for (var i = 0; i < 50; i++) { if (new FileInfo(file) is { Exists: true, Length: > 0 }) return file; await Task.Delay(100); }
        throw new IOException("The picture was not saved");
    }

    static string Dmi(string name) => Tool.Read("/sys/class/dmi/id/" + name) ?? "";
    public static string Model
    {
        get
        {
            var (maker, name, version) = (Dmi("sys_vendor"), Dmi("product_name"), Dmi("product_version"));
            return name switch { "Jupiter" => "Steam Deck LCD", "Galileo" => "Steam Deck OLED", _ when maker == "LENOVO" && version.Length > 0 => "Lenovo " + version, _ => $"{maker} {name}".Trim() is { Length: > 0 } both ? both : "?" };
        }
    }
    static string Value(string text, string key) => text.Split('\n').FirstOrDefault(l => l.StartsWith(key, StringComparison.Ordinal)) is { } l && l.IndexOfAny(['=', ':']) is > 0 and var i ? l[(i + 1)..].Trim().Trim('"') : "";
    public DeviceSummary Describe()
    {
        var home = new DriveInfo(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var cards = Tool.Run("lspci").Text.Split('\n').Where(l => l.Contains("VGA compatible") || l.Contains("3D controller") || l.Contains("Display controller")).Select(l => l[(l.IndexOf(": ", StringComparison.Ordinal) + 2)..].Split(" (rev")[0]);
        var system = Value(Tool.Read("/etc/os-release") ?? "", "PRETTY_NAME=");
        return new(Model, Value(Tool.Read("/proc/cpuinfo") ?? "", "model name"), string.Join(", ", cards) is { Length: > 0 } g ? g : "?", $"{Math.Round(Sample().MemoryTotalGb)} GB",
            $"{system}, Linux {Environment.OSVersion.Version}", $"{home.AvailableFreeSpace >> 30} GB / {home.TotalSize >> 30} GB");
    }
    // ---- The screen, other programs, files

    /// <summary>What the window system answers about the screen.</summary>
    public Func<GraphicsSetting?, int, GraphicsState?>? Scope { get; set; }
    string Kept => Path.Combine(Path.GetDirectoryName(paths.Settings)!, "graphics.json");
    readonly Lock _kept = new();
    public Task<GraphicsState?> GraphicsAsync(GraphicsSetting? change = null, int value = 0) => Task.Run(() =>
    {
        try
        {
            var now = Scope?.Invoke(change, value);
            // gamescope forgets its settings when the device restarts.
            if (now is not null && change is { } c) lock (_kept) { var all = JsonStore.Load(Kept, () => new Dictionary<GraphicsSetting, int>()); all[c] = value; JsonStore.Save(Kept, all); }
            return now;
        }
        catch (Exception e) { log("Graphics settings: " + e.Message); return null; }
    });
    /// <summary>Sets the screen as it was before the device was switched off.</summary>
    public void RestoreGraphics()
    {
        try { lock (_kept) foreach (var (what, value) in JsonStore.Load(Kept, () => new Dictionary<GraphicsSetting, int>())) Scope?.Invoke(what, value); }
        catch (Exception e) { log("Graphics settings: " + e.Message); }
    }

    public async Task<MediaNow?> PlayingAsync() => (await Players.NowAsync())?.Now;
    public Task MediaAsync(MediaStep step) => Players.DoAsync(step);
    /// <summary>The trash of the desktop. Memory cards have one of their own.</summary>
    public bool Recycle(string path)
    {
        var a = Tool.RunAsync("gio", ["trash", "--", path], 60).GetAwaiter().GetResult();
        if (!a.Ok) log($"Trash: {a.Errors.Trim()}");
        return a.Ok && !File.Exists(path) && !Directory.Exists(path);
    }

    public async Task<string> SaveReportAsync(string folder)
    {
        var d = await Task.Run(Describe);
        var crashed = await Tool.RunAsync("coredumpctl", ["list", "--no-pager", "--since=-7days"], 30);
        // Only the kernel: it notes a graphics driver that stopped and memory that ran out. Other parts may name networks and accounts.
        var kernel = await Tool.RunAsync("journalctl", ["--no-pager", "--since=-7days", "--priority=err", "--lines=3000", "_TRANSPORT=kernel"], 30);
        static string Told(Tool.Answer a) => a.Text.Length > 0 ? a.Text : a.Errors;
        return await Task.Run(() => SupportReport.Write(folder, [paths.Logs],
            [("device.txt", string.Join('\n', $"{Product.Name} {Product.Version}", d.Model, d.Processor, d.Graphics, d.Memory, d.Windows, d.Storage)), ("crashed programs.txt", Told(crashed)), ("system.txt", Told(kernel))],
            [(Environment.UserName, "(user)"), (Environment.MachineName, "(device)")], DateTime.Now));
    }
    public IReadOnlyList<StartupApp> StartupApps => [];
}
