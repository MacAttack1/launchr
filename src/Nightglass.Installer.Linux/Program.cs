using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Nightglass.Core.Infrastructure;
using Nightglass.Launcher.UI;
using Nightglass.Launcher.UI.Screens;
using Nightglass.Platform.Linux;

/// <summary>What the ISO shows. The writing is done by a small script with more rights, launchr-install.</summary>
static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        var log = new Log(Begin.Here().Logs, "installer");
        try
        {
            return AppBuilder.Configure(() => new InstallerApp(log)).UseX11().UseSkia()
                .With(new X11PlatformOptions { RenderingMode = args.Contains("--software") ? [X11RenderingMode.Software] : [X11RenderingMode.Egl, X11RenderingMode.Software], WmClass = "launchr", EnableSessionManagement = false })
                .StartWithClassicDesktopLifetime(args);
        }
        catch (Exception e) { log.Error("Installer failed", e); return 1; }
    }
}

sealed class InstallerApp(Log log) : NightglassApp
{
    public override void OnFrameworkInitializationCompleted()
    {
        var window = new InstallerWindow(new DiskInstaller(log));
        var windows = new GameWindows(log.Info);
        windows.UseMain(window.TryGetPlatformHandle()!.Handle);
        window.Opened += (_, _) => windows.Activate(window.TryGetPlatformHandle()!.Handle);
        ((IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!).MainWindow = window;
        var pads = new Evdev(keys: false);
        var repeat = new NavRepeater(window.Navigate);
        var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) => { pads.Poll(repeat.Press, repeat.Release, repeat.Reset); repeat.Tick(pads.LeftStick.X, pads.LeftStick.Y, DateTimeOffset.UtcNow); };
        timer.Start();
        Dispatcher.UIThread.UnhandledException += (_, e) => { log.Error("Interface error", e.Exception); e.Handled = true; };
        base.OnFrameworkInitializationCompleted();
    }
}

sealed class DiskInstaller(Log log) : IDiskInstaller
{
    const string Script = "/usr/libexec/launchr-install";
    const long Least = 38_000_000_000;

    static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString()!.Trim() is { Length: > 0 } s ? s : null;
    static bool Yes(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    static IEnumerable<JsonElement> Inside(JsonElement e) => e.TryGetProperty("children", out var c) ? c.EnumerateArray().SelectMany(p => Inside(p).Prepend(p)) : [];

    public async Task<IReadOnlyList<TargetDisk>> DisksAsync()
    {
        var a = await Tool.RunAsync("lsblk", ["-J", "-b", "-o", "PATH,SIZE,MODEL,RM,HOTPLUG,RO,TYPE,FSTYPE,LABEL,PARTLABEL,MOUNTPOINTS"]);
        if (!a.Ok) { log.Error("lsblk: " + a.Errors); return []; }
        var all = new List<TargetDisk>();
        foreach (var d in JsonDocument.Parse(a.Text).RootElement.GetProperty("blockdevices").EnumerateArray())
        {
            if (Text(d, "type") != "disk" || Yes(d, "ro") || Text(d, "path") is not { } path || path.StartsWith("/dev/zram") || path.StartsWith("/dev/loop") || path.Contains("boot") || path.StartsWith("/dev/fd")) continue;
            var size = d.GetProperty("size").GetInt64();
            if (size < 1_000_000_000) continue;
            var parts = Inside(d).Prepend(d).ToList();
            // The stick that this runs from is no target.
            if (parts.Any(p => Text(p, "fstype") == "iso9660" || p.TryGetProperty("mountpoints", out var m) && m.ValueKind == JsonValueKind.Array && m.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String))) { log.Info($"{path} is in use"); continue; }
            bool Has(params string[] marks) => parts.Any(p => marks.Any(k => $"{Text(p, "label")} {Text(p, "partlabel")}".Contains(k, StringComparison.OrdinalIgnoreCase)));
            var holds = Has("Microsoft reserved", "Windows") ? "Windows" : Has("rootfs-A", "esp-A", "SteamOS") ? "SteamOS" : Has("bazzite") ? "Bazzite" : parts.Any(p => Text(p, "fstype") == "btrfs" || (Text(p, "fstype") ?? "").StartsWith("ext")) ? "Linux" : null;
            all.Add(new(path, Text(d, "model") ?? path, size, Yes(d, "rm") || Yes(d, "hotplug"), holds, size < Least));
        }
        return [.. all.OrderBy(d => d.Removable).ThenBy(d => d.TooSmall).ThenByDescending(d => d.Bytes)];
    }

    public async Task<string?> InstallAsync(TargetDisk disk, IProgress<double> progress)
    {
        log.Info($"Installing on {disk.Path}, {disk.Name}, {disk.Size}");
        var info = new ProcessStartInfo("sudo") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "-n", Script, disk.Path }) info.ArgumentList.Add(a);
        using var p = Process.Start(info)!;
        var last = "";
        async Task Read(StreamReader from)
        {
            while (await from.ReadLineAsync() is { } line)
                if (line.StartsWith("progress ") && double.TryParse(line[9..], System.Globalization.CultureInfo.InvariantCulture, out var v)) progress.Report(v);
                else if (line.Trim().Length > 0) { log.Info(line); last = line; }
        }
        await Task.WhenAll(Read(p.StandardOutput), Read(p.StandardError));
        await p.WaitForExitAsync();
        log.Info($"It ended with {p.ExitCode}");
        return p.ExitCode == 0 ? null : last;
    }
    public void Restart() => Power("reboot");
    public void TurnOff() => Power("poweroff");
    void Power(string what) => _ = Tool.RunAsync("sudo", ["-n", "systemctl", what]);
}
