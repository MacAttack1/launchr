using Nightglass.Contracts;
using Nightglass.Core.Modes;
namespace Nightglass.Tests;

sealed class FakeTime : TimeProvider { public DateTimeOffset Now = DateTimeOffset.UnixEpoch; public override DateTimeOffset GetUtcNow() => Now; }

sealed class FakeShell : IShellPlatform
{
    public bool Desktop, Launcher, LauncherBroken, DesktopBroken, StopFails;
    public int LauncherStarts;
    public List<string> Notices = [];
    public bool IsDesktopShellRunning => Desktop;
    public bool Hidden; public bool NeedsDesktopShell { get; set; } public bool TaskbarShows => Desktop && !Hidden; public void HideTaskbar() => Hidden = true;
    public Task<bool> StartDesktopShellAsync(CancellationToken ct) { Desktop = !DesktopBroken; Hidden = false; return Task.FromResult(Desktop); }
    public Task<bool> StopDesktopShellAsync(CancellationToken ct) { if (!StopFails) Desktop = false; return Task.FromResult(!StopFails); }
    public void EnsureLauncher() { LauncherStarts++; if (LauncherBroken) throw new InvalidOperationException("broken"); Launcher = true; }
    public void StopLauncher() => Launcher = false;
    public void NotifyUser(string m) => Notices.Add(m);
}

public class ModeTests
{
    readonly FakeShell _shell = new();
    readonly FakeTime _time = new();
    ModeManager Manager() => new(_shell, new CrashPolicy(_time), _ => { });

    [Fact] public async Task Taskbar_never_stays_over_gaming_mode()
    {
        var m = Manager(); await m.StartAsync(OperatingMode.Desktop); await m.KeepTaskbarAwayAsync(); Assert.True(_shell.TaskbarShows); // it belongs to the desktop
        _shell.StopFails = true; await m.SwitchAsync(OperatingMode.Gaming); Assert.False(_shell.TaskbarShows); // Explorer does not leave
        await m.SwitchAsync(OperatingMode.Desktop); Assert.True(_shell.TaskbarShows); _shell.StopFails = false; await m.SwitchAsync(OperatingMode.Gaming); Assert.False(_shell.Desktop);
        void Back() => (_shell.Desktop, _shell.Hidden) = (true, false);
        Back(); await m.KeepTaskbarAwayAsync(); Assert.False(_shell.Desktop); // it came back by itself
        _shell.NeedsDesktopShell = true; Back(); await m.KeepTaskbarAwayAsync(); Assert.True(_shell.Desktop && !_shell.TaskbarShows); _shell.NeedsDesktopShell = false; // a game needs it
        for (var i = 0; i < 5; i++) { Back(); await m.KeepTaskbarAwayAsync(); Assert.False(_shell.TaskbarShows); }
        Assert.True(_shell.Desktop); // not fought for ever
    }

    [Fact] public async Task Switches_without_losing_the_launcher()
    {
        var m = Manager();
        await m.StartAsync(OperatingMode.Gaming);
        Assert.True(_shell.Launcher); Assert.False(_shell.Desktop);
        await m.ToggleAsync();
        Assert.Equal(OperatingMode.Desktop, m.Mode); Assert.True(_shell.Desktop); Assert.True(_shell.Launcher);
        await m.ToggleAsync();
        Assert.Equal(OperatingMode.Gaming, m.Mode); Assert.False(_shell.Desktop);
    }

    [Fact] public async Task Broken_launcher_leads_to_the_desktop()
    {
        _shell.LauncherBroken = true;
        var m = Manager();
        await m.StartAsync(OperatingMode.Gaming);
        Assert.Equal(OperatingMode.Desktop, m.Mode); Assert.True(_shell.Desktop); Assert.Single(_shell.Notices);
    }

    [Fact] public async Task Broken_launcher_and_desktop_hand_over_to_the_watchdog()
    {
        _shell.LauncherBroken = _shell.DesktopBroken = true;
        var m = Manager(); var handed = false; m.NothingWorks += () => handed = true;
        await m.StartAsync(OperatingMode.Gaming);
        Assert.True(handed);
    }

    [Fact] public async Task Repeated_crashes_lead_to_the_desktop_and_a_retry_works()
    {
        var m = Manager();
        await m.StartAsync(OperatingMode.Gaming);
        for (var i = 0; i < 3; i++) await m.OnLauncherExitedAsync();
        Assert.Equal(OperatingMode.Gaming, m.Mode); Assert.Equal(4, _shell.LauncherStarts);
        await m.OnLauncherExitedAsync();
        Assert.Equal(OperatingMode.Desktop, m.Mode); Assert.True(_shell.Desktop);
        await m.OnLauncherExitedAsync(); // the stop we asked for must not count as a crash
        Assert.Equal(4, _shell.LauncherStarts);
        await m.SwitchAsync(OperatingMode.Gaming);
        Assert.Equal(OperatingMode.Gaming, m.Mode); Assert.False(_shell.Desktop);
    }

    [Fact] public async Task Failed_desktop_start_stays_in_gaming_mode()
    {
        var m = Manager();
        await m.StartAsync(OperatingMode.Gaming);
        _shell.DesktopBroken = true;
        await m.SwitchAsync(OperatingMode.Desktop);
        Assert.Equal(OperatingMode.Gaming, m.Mode); Assert.Single(_shell.Notices);
    }

    [Fact] public async Task Explorer_that_will_not_close_does_not_block_gaming_mode()
    {
        var m = Manager();
        await m.StartAsync(OperatingMode.Desktop);
        _shell.StopFails = true;
        await m.SwitchAsync(OperatingMode.Gaming);
        Assert.Equal(OperatingMode.Gaming, m.Mode);
    }

    [Fact] public void Old_crashes_are_forgotten()
    {
        var p = new CrashPolicy(_time);
        for (var i = 0; i < 10; i++) { Assert.NotNull(p.OnCrash()); _time.Now += TimeSpan.FromMinutes(3); }
    }

    [Fact] public void Boot_guard_uses_the_desktop_after_two_bad_starts_then_retries()
    {
        using var dir = new TempDir();
        BootGuard G() => new(dir.File("boot.json"));
        Assert.True(G().TryBegin()); Assert.True(G().TryBegin()); Assert.False(G().TryBegin());
        Assert.True(G().TryBegin()); G().ConfirmHealthy();
        Assert.True(G().TryBegin()); Assert.True(G().TryBegin());
    }

    [Fact] public void Boot_guard_survives_a_damaged_file_and_detects_windows_updates()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.File("boot.json"), "{ half a fi");
        var g = new BootGuard(dir.File("boot.json"));
        Assert.True(g.TryBegin());
        Assert.False(g.WindowsChanged("26200.1")); Assert.False(g.WindowsChanged("26200.1")); Assert.True(g.WindowsChanged("26300.1"));
    }
}

sealed class TempDir : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("nightglass").FullName;
    public string File(string relative) { var p = System.IO.Path.Combine(Path, relative); Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p)!); return p; }
    public string Folder(string relative) => Directory.CreateDirectory(System.IO.Path.Combine(Path, relative)).FullName;
    public void Write(string relative, string text) => System.IO.File.WriteAllText(File(relative), text);
    public void Dispose() => Directory.Delete(Path, true);
}
