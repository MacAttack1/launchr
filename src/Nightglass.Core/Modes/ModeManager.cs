using Nightglass.Contracts;
namespace Nightglass.Core.Modes;

/// <summary>The operating system calls the mode manager needs.</summary>
public interface IShellPlatform
{
    /// <summary>Starts Explorer as the full desktop shell. True once the taskbar exists.</summary>
    Task<bool> StartDesktopShellAsync(CancellationToken ct);
    /// <summary>Closes Explorer. Other running applications are left alone.</summary>
    Task<bool> StopDesktopShellAsync(CancellationToken ct);
    bool IsDesktopShellRunning { get; }
    bool TaskbarShows => false;
    /// <summary>At once, while Explorer itself may take seconds to leave. Starting the desktop shows it again.</summary>
    void HideTaskbar() { }
    /// <summary>Explorer has to run for a game, but without its taskbar.</summary>
    bool NeedsDesktopShell => false;
    /// <summary>Starts the launcher when it is not running.</summary>
    void EnsureLauncher();
    void StopLauncher();
    void NotifyUser(string message);
}

/// <summary>
/// Owns the current mode. Transitions run one at a time, and every failure ends on a usable desktop.
/// </summary>
public sealed class ModeManager(IShellPlatform platform, CrashPolicy crashes, Action<string> log)
{
    readonly SemaphoreSlim _gate = new(1, 1);
    volatile bool _launcherExpected;

    public OperatingMode Mode { get; private set; } = OperatingMode.Gaming;
    public event Action<OperatingMode>? ModeChanged;
    /// <summary>Neither the launcher nor the desktop works. The host must exit so that the watchdog service takes over.</summary>
    public event Action? NothingWorks;

    public Task StartAsync(OperatingMode initial, CancellationToken ct = default) => ApplyAsync(initial, force: true, ct);
    public Task SwitchAsync(OperatingMode mode, CancellationToken ct = default) => ApplyAsync(mode, force: false, ct);
    public Task ToggleAsync(CancellationToken ct = default) =>
        SwitchAsync(Mode == OperatingMode.Gaming ? OperatingMode.Desktop : OperatingMode.Gaming, ct);

    async Task ApplyAsync(OperatingMode mode, bool force, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (!force && mode == Mode) return;
            log($"Switching to {mode}");
            if (mode == OperatingMode.Desktop) await EnterDesktopAsync(ct); else await EnterGamingAsync(ct);
        }
        finally { _gate.Release(); }
    }

    async Task EnterDesktopAsync(CancellationToken ct)
    {
        if (!await platform.StartDesktopShellAsync(ct))
        {
            log("Explorer did not show a taskbar in time");
            if (Mode == OperatingMode.Gaming && _launcherExpected)
            {
                platform.NotifyUser("Desktop Mode could not start, so you are still in Gaming Mode.");
                return;
            }
        }
        // The launcher keeps running, hidden, so that the quick menu also works on the desktop.
        SetMode(OperatingMode.Desktop);
    }

    async Task EnterGamingAsync(CancellationToken ct)
    {
        // Launcher first: if it cannot start, the desktop is still there.
        try { _launcherExpected = true; platform.EnsureLauncher(); }
        catch (Exception e)
        {
            log($"Launcher could not start: {e.Message}");
            await FallBackAsync("The launcher could not start, so LAUNCHR opened the desktop.", ct);
            return;
        }
        _cleared = 0;
        platform.HideTaskbar();
        if (platform.IsDesktopShellRunning && !await platform.StopDesktopShellAsync(ct))
            log("Explorer did not close; its taskbar is hidden instead");
        SetMode(OperatingMode.Gaming);
    }

    int _cleared;
    /// <summary>
    /// Call about once a second. Explorer can come back by itself after it was closed, or refuse to leave, and then its taskbar lies over Gaming Mode.
    /// </summary>
    public async Task KeepTaskbarAwayAsync(CancellationToken ct = default)
    {
        if (Mode != OperatingMode.Gaming || !platform.TaskbarShows || !_gate.Wait(0, ct)) return; // a change of mode is under way
        try
        {
            if (Mode != OperatingMode.Gaming) return;
            platform.HideTaskbar();
            // A program that starts Explorer again and again wins, but its taskbar stays hidden.
            if (platform.NeedsDesktopShell || _cleared >= 3) return;
            _cleared++;
            log("The taskbar came back in Gaming Mode; closing Explorer");
            await platform.StopDesktopShellAsync(ct);
        }
        finally { _gate.Release(); }
    }

    /// <summary>Call when the launcher process ends without being asked to.</summary>
    public async Task OnLauncherExitedAsync(CancellationToken ct = default)
    {
        if (!_launcherExpected) return;
        if (crashes.OnCrash() is { } delay)
        {
            log($"Launcher exited; restarting in {delay.TotalMilliseconds:0} ms");
            await Task.Delay(delay, ct);
            await _gate.WaitAsync(ct);
            try
            {
                if (!_launcherExpected) return;
                platform.EnsureLauncher();
                return;
            }
            catch (Exception e) { log($"Launcher restart failed: {e.Message}"); }
            finally { _gate.Release(); }
        }
        await _gate.WaitAsync(ct);
        try { await FallBackAsync("The launcher kept closing, so LAUNCHR opened the desktop. Choose Gaming Mode on the desktop to try again.", ct); }
        finally { _gate.Release(); }
    }

    async Task FallBackAsync(string message, CancellationToken ct)
    {
        log("Falling back to the desktop");
        _launcherExpected = false;
        platform.StopLauncher();
        await platform.StartDesktopShellAsync(ct); // also when Explorer runs, because its taskbar may be hidden
        SetMode(OperatingMode.Desktop);
        log(platform.IsDesktopShellRunning ? "The desktop is running" : "The desktop did not appear in time");
        if (!platform.IsDesktopShellRunning) { NothingWorks?.Invoke(); return; }
        platform.NotifyUser(message);
    }

    void SetMode(OperatingMode mode) { Mode = mode; ModeChanged?.Invoke(mode); }
}
