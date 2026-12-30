using System.Drawing;
using System.Drawing.Imaging;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Nightglass.Core.Device;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Performance;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Devices.WiFi;
using Windows.Security.Credentials;
namespace Nightglass.Platform.Windows;

public sealed class SystemControls : ISystemControls
{
    readonly AppPaths _paths;
    readonly Action<string> _log;
    readonly PowerPlan _plan;
    readonly GpuCounter _gpu = new();
    (long Idle, long Total) _cpu;
    WiFiAdapter? _wifi;
    bool? _hasBrightness;

    public SystemControls(AppPaths paths, Action<string> log) { (_paths, _log) = (paths, log); _plan = new(paths.PowerBackup, log); Sample(); }

    T? Try<T>(string what, Func<T?> read) { try { return read(); } catch (Exception e) { _log($"{what}: {e.Message}"); return default; } }

    public BatteryInfo? Battery => Native.GetSystemPowerStatus(out var s) && (s.flag & 128) == 0 && s.percent <= 100
        ? new(s.percent, s.ac == 1, s.ac == 1 || s.life == uint.MaxValue ? null : TimeSpan.FromSeconds(s.life)) : null;

    // ---- Audio ----
    static IAudioEndpointVolume? Endpoint()
    {
        var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        if (devices.GetDefaultAudioEndpoint(0, 1, out var device) != 0) return null;
        var id = typeof(IAudioEndpointVolume).GUID;
        return device.Activate(ref id, 23, 0, out var o) == 0 ? (IAudioEndpointVolume)o : null;
    }
    public int? Volume
    {
        get => Try("Volume", () => Endpoint() is { } e && e.GetMasterVolumeLevelScalar(out var v) == 0 ? (int?)Math.Round(v * 100) : null);
        set => Try("Volume", () => Endpoint()?.SetMasterVolumeLevelScalar(Math.Clamp(value ?? 0, 0, 100) / 100f, 0));
    }
    public bool Muted
    {
        get => Try("Mute", () => Endpoint() is { } e && e.GetMute(out var m) == 0 && m);
        set => Try("Mute", () => Endpoint()?.SetMute(value, 0));
    }

    // ---- Brightness: built-in panels only. External monitors report nothing here. ----
    public int? Brightness
    {
        get
        {
            if (_hasBrightness == false) return null;
            try
            {
                using var search = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active = TRUE");
                foreach (var o in search.Get()) using (o) { _hasBrightness = true; return (byte)o["CurrentBrightness"]; }
            }
            catch (Exception e) { _log($"Brightness: {e.Message}"); } // some drivers throw instead of returning nothing
            _hasBrightness = false;
            return null;
        }
        set => Try("Brightness", () =>
        {
            using var search = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active = TRUE");
            foreach (ManagementObject o in search.Get()) using (o) o.InvokeMethod("WmiSetBrightness", [1u, (byte)Math.Clamp(value ?? 50, 0, 100)]);
            return true;
        });
    }

    // ---- Display ----
    static Native.DEVMODE NewMode() => new() { size = (ushort)Marshal.SizeOf<Native.DEVMODE>(), deviceName = "", formName = "" };
    static DisplayModeInfo Info(Native.DEVMODE m) => new((int)m.width, (int)m.height, (int)m.frequency);
    public DisplayModeInfo? CurrentDisplayMode { get { var m = NewMode(); return Native.EnumDisplaySettings(null, -1, ref m) ? Info(m) : null; } }
    public IReadOnlyList<DisplayModeInfo> DisplayModes
    {
        get
        {
            var found = new HashSet<DisplayModeInfo>();
            var m = NewMode();
            for (var i = 0; Native.EnumDisplaySettings(null, i, ref m); i++) if (m.bitsPerPel == 32 && m.width >= 800 && m.height >= 600) found.Add(Info(m));
            return [.. found.OrderByDescending(x => x.Width * x.Height).ThenByDescending(x => x.RefreshRate)];
        }
    }
    public bool SetDisplayMode(DisplayModeInfo mode)
    {
        var m = NewMode();
        m.width = (uint)mode.Width; m.height = (uint)mode.Height; m.frequency = (uint)mode.RefreshRate; m.fields = 0x80000 | 0x100000 | 0x400000;
        return Native.ChangeDisplaySettingsEx(null, ref m, 0, 2 /* test */, 0) == 0 && Native.ChangeDisplaySettingsEx(null, ref m, 0, 1 /* remember */, 0) == 0;
    }

    // ---- Radios, Wi-Fi, Bluetooth ----
    static async Task<Radio?> RadioAsync(Nightglass.Core.Device.RadioKind kind)
    {
        if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed) return null;
        var wanted = kind == Nightglass.Core.Device.RadioKind.WiFi ? global::Windows.Devices.Radios.RadioKind.WiFi : global::Windows.Devices.Radios.RadioKind.Bluetooth;
        return (await Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == wanted);
    }
    public bool Online
    {
        get { try { return global::Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile()?.GetNetworkConnectivityLevel() == global::Windows.Networking.Connectivity.NetworkConnectivityLevel.InternetAccess; } catch (Exception e) { _log($"Network state: {e.Message}"); return false; } }
    }
    public async Task<bool?> GetRadioAsync(Nightglass.Core.Device.RadioKind kind)
    {
        try { return await RadioAsync(kind) is { } r ? r.State == RadioState.On : null; } catch (Exception e) { _log($"{kind}: {e.Message}"); return null; }
    }
    public async Task<bool> SetRadioAsync(Nightglass.Core.Device.RadioKind kind, bool on)
    {
        try { return await RadioAsync(kind) is { } r && await r.SetStateAsync(on ? RadioState.On : RadioState.Off) == RadioAccessStatus.Allowed; }
        catch (Exception e) { _log($"{kind}: {e.Message}"); return false; }
    }

    async Task<WiFiAdapter?> WifiAsync()
    {
        if (_wifi is not null) return _wifi;
        if (await WiFiAdapter.RequestAccessAsync() != WiFiAccessStatus.Allowed)
            throw new InvalidOperationException("Windows is blocking Wi-Fi scanning. In Desktop Mode, open Settings, then Privacy and security, then Location, and turn it on for desktop apps.");
        return _wifi = (await WiFiAdapter.FindAllAdaptersAsync()).FirstOrDefault();
    }
    public async Task<IReadOnlyList<WifiNetwork>> ScanWifiAsync()
    {
        if (await WifiAsync() is not { } wifi) return [];
        await wifi.ScanAsync();
        var profile = await wifi.NetworkAdapter.GetConnectedProfileAsync();
        var current = profile is { IsWlanConnectionProfile: true } ? profile.WlanConnectionProfileDetails.GetConnectedSsid() : null;
        return [.. wifi.NetworkReport.AvailableNetworks.Where(n => n.Ssid.Length > 0).GroupBy(n => n.Ssid).Select(g => g.MaxBy(n => n.SignalBars)!)
            .Select(n => new WifiNetwork(n.Ssid, n.SignalBars, n.SecuritySettings.NetworkAuthenticationType is not (global::Windows.Networking.Connectivity.NetworkAuthenticationType.Open80211 or global::Windows.Networking.Connectivity.NetworkAuthenticationType.Owe), n.Ssid == current))
            .OrderByDescending(n => n.Connected).ThenByDescending(n => n.Bars)];
    }
    public async Task<string?> ConnectWifiAsync(string name, string? password)
    {
        if (await WifiAsync() is not { } wifi) return "This device has no Wi-Fi adapter.";
        var network = wifi.NetworkReport.AvailableNetworks.Where(n => n.Ssid == name).MaxBy(n => n.SignalBars);
        if (network is null) return "That network is no longer in range.";
        var result = string.IsNullOrEmpty(password) ? await wifi.ConnectAsync(network, WiFiReconnectionKind.Automatic)
            : await wifi.ConnectAsync(network, WiFiReconnectionKind.Automatic, new PasswordCredential { Password = password });
        return result.ConnectionStatus switch
        {
            WiFiConnectionStatus.Success => null, WiFiConnectionStatus.InvalidCredential => "The password is not right.",
            WiFiConnectionStatus.Timeout => "The network did not answer in time.", WiFiConnectionStatus.NetworkNotAvailable => "That network is no longer in range.",
            WiFiConnectionStatus.UnsupportedAuthenticationProtocol => "This network needs a sign-in that only Desktop Mode supports.", _ => "Could not connect."
        };
    }

    public async Task<IReadOnlyList<Nightglass.Core.Device.BluetoothDevice>> FindBluetoothAsync()
    {
        string[] filters =
        [
            global::Windows.Devices.Bluetooth.BluetoothDevice.GetDeviceSelectorFromPairingState(false), global::Windows.Devices.Bluetooth.BluetoothDevice.GetDeviceSelectorFromPairingState(true),
            BluetoothLEDevice.GetDeviceSelectorFromPairingState(false), BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)
        ];
        var found = await Task.WhenAll(filters.Select(f => DeviceInformation.FindAllAsync(f).AsTask()));
        return [.. found.SelectMany(d => d).Where(d => d.Name.Length > 0).DistinctBy(d => d.Id).Select(d => new Nightglass.Core.Device.BluetoothDevice(d.Id, d.Name, d.Pairing.IsPaired)).OrderByDescending(d => d.Paired).ThenBy(d => d.Name)];
    }
    public async Task<string?> PairBluetoothAsync(string id)
    {
        var device = await DeviceInformation.CreateFromIdAsync(id);
        var custom = device.Pairing.Custom;
        // Controllers and headsets need only a confirmation. Anything that wants a code is left to Windows.
        custom.PairingRequested += (_, a) => a.Accept();
        var result = await custom.PairAsync(DevicePairingKinds.ConfirmOnly);
        return result.Status is DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired ? null : $"Pairing did not finish ({result.Status}). Check that the device is in pairing mode.";
    }

    // ---- Performance ----
    public PerformanceProfile? ActiveProfile { get; private set; }
    public bool ApplyProfile(PerformanceProfile profile) { var ok = Try("Profile", () => _plan.Apply(profile)); if (ok) ActiveProfile = profile; return ok; }
    public bool RestoreOriginalPower() { var ok = Try("Restore power", () => _plan.Restore()); if (ok) ActiveProfile = null; return ok; }

    public PerformanceSample Sample()
    {
        Native.GetSystemTimes(out var idle, out var kernel, out var user);
        var total = kernel + user; // kernel time includes idle time
        var (di, dt) = (idle - _cpu.Idle, total - _cpu.Total);
        _cpu = (idle, total);
        var m = new Native.MEMORYSTATUSEX { length = (uint)Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        Native.GlobalMemoryStatusEx(ref m);
        const double gb = 1 << 30;
        return new(dt > 0 ? Math.Clamp(100.0 * (dt - di) / dt, 0, 100) : 0, _gpu.Read(), (m.totalPhys - m.availPhys) / gb, m.totalPhys / gb);
    }

    // ---- Capture and information ----
    public Task<string> CaptureScreenAsync() => Task.Run(() =>
    {
        Directory.CreateDirectory(_paths.Captures);
        var file = Path.Combine(_paths.Captures, $"Capture {DateTime.Now:yyyy-MM-dd HH-mm-ss-fff}.png");
        int w = Native.GetSystemMetrics(0), h = Native.GetSystemMetrics(1);
        using var bitmap = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bitmap)) g.CopyFromScreen(0, 0, 0, 0, new Size(w, h));
        bitmap.Save(file, ImageFormat.Png);
        return file;
    });

    public DeviceSummary Describe()
    {
        string Wmi(string cls, string property) => Try(cls, () =>
        {
            using var s = new ManagementObjectSearcher($"SELECT {property} FROM {cls}");
            return string.Join(", ", s.Get().Cast<ManagementObject>().Select(o => o[property]?.ToString()?.Trim()).Where(v => !string.IsNullOrEmpty(v)).Distinct());
        }) is { Length: > 0 } v ? v : "Unknown";
        using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        var system = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
        return new($"{Wmi("Win32_ComputerSystem", "Manufacturer")} {Wmi("Win32_ComputerSystem", "Model")}", Wmi("Win32_Processor", "Name"), Wmi("Win32_VideoController", "Name"),
            $"{Sample().MemoryTotalGb:0.#} GB", $"{Wmi("Win32_OperatingSystem", "Caption")} {k?.GetValue("DisplayVersion")} (build {WindowsBuild})", $"{system.AvailableFreeSpace >> 30} GB free of {system.TotalSize >> 30} GB");
    }
    public static string WindowsBuild { get { using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"); return $"{k?.GetValue("CurrentBuildNumber")}.{k?.GetValue("UBR")}"; } }

    public IReadOnlyList<StartupApp> StartupApps
    {
        get
        {
            var found = new List<StartupApp>();
            foreach (var (root, path) in new[] { (Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run"), (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"), (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run") })
                using (var k = root.OpenSubKey(path))
                    foreach (var name in k?.GetValueNames() ?? [])
                        if (name.Length > 0 && k!.GetValue(name) is string command) found.Add(new(name, command));
            return [.. found.DistinctBy(a => a.Name)];
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator;
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator { int EnumAudioEndpoints(int flow, int mask, out nint devices); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice { [PreserveSig] int Activate(ref Guid id, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(nint n); int UnregisterControlChangeNotify(nint n); int GetChannelCount(out uint n);
        int SetMasterVolumeLevel(float db, nint context); [PreserveSig] int SetMasterVolumeLevelScalar(float level, nint context);
        int GetMasterVolumeLevel(out float db); [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        int SetChannelVolumeLevel(uint c, float db, nint context); int SetChannelVolumeLevelScalar(uint c, float level, nint context);
        int GetChannelVolumeLevel(uint c, out float db); int GetChannelVolumeLevelScalar(uint c, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, nint context); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}

/// <summary>3D engine load from the same Windows counters Task Manager uses.</summary>
sealed class GpuCounter
{
    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern uint PdhOpenQuery(string? source, nint user, out nint query);
    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounter(nint query, string path, nint user, out nint counter);
    [DllImport("pdh")] static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(nint counter, uint format, ref uint size, out uint count, nint buffer);
    readonly nint _query, _counter;
    public GpuCounter()
    {
        if (PdhOpenQuery(null, 0, out _query) != 0) { _query = 0; return; }
        if (PdhAddEnglishCounter(_query, @"\GPU Engine(*engtype_3D)\Utilization Percentage", 0, out _counter) != 0) _counter = 0;
    }
    public double? Read()
    {
        if (_counter == 0 || PdhCollectQueryData(_query) != 0) return null;
        uint size = 0;
        PdhGetFormattedCounterArray(_counter, 0x200, ref size, out _, 0);
        if (size == 0) return null;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(_counter, 0x200, ref size, out var count, buffer) != 0) return null;
            double sum = 0; // items are { name pointer, status, double }: 24 bytes on 64-bit
            for (var i = 0; i < count; i++) if (Marshal.ReadInt32(buffer, i * 24 + 8) is 0 or 1) sum += BitConverter.Int64BitsToDouble(Marshal.ReadInt64(buffer, i * 24 + 16));
            return Math.Clamp(sum, 0, 100);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
}
