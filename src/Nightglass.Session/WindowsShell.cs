using System.Diagnostics;
using Nightglass.Core.Modes;
using Nightglass.Platform.Windows;
namespace Nightglass.Session;

/// <summary>Connects the mode manager to Explorer and the launcher process.</summary>
sealed class WindowsShell(ExplorerShell explorer, string launcherPath, Action<string> log) : IShellPlatform
{
    readonly Lock _gate = new();
    Process? _launcher;
    bool _stopping;
    int _crashes;
    bool _basicDrawing, _again;
    /// <summary>Whether someone plays, or uses the desktop, so that a launcher that starts again has to stay out of sight.</summary>
    public Func<bool, bool> Behind { get; set; } = _ => false;

    /// <summary>Raised when the launcher ends without being told to.</summary>
    public event Action? LauncherExited;
    public int? LauncherId { get { lock (_gate) return _launcher is { HasExited: false } p ? p.Id : null; } }

    public bool IsDesktopShellRunning => explorer.IsRunning;
    public bool TaskbarShows => explorer.TaskbarShows;
    public void HideTaskbar() => explorer.HideTaskbar();
    public bool NeedsDesktopShell => explorer.Hidden;
    public Task<bool> StartDesktopShellAsync(CancellationToken ct) => explorer.StartAsync(ct);
    public Task<bool> StopDesktopShellAsync(CancellationToken ct) => explorer.StopAsync(ct);
    public Task<bool> StartHiddenExplorerAsync(CancellationToken ct) => explorer.StartHiddenAsync(ct);

    public void EnsureLauncher()
    {
        lock (_gate)
        {
            if (_launcher is { HasExited: false }) return;
            _stopping = false;
            // Two crashes in a row can mean a broken graphics driver, so the next try draws without the GPU.
            if (_basicDrawing || _crashes >= 2) log("Starting the launcher without GPU drawing");
            var behind = Behind(_again); _again = false;
            if (behind) log("The launcher starts out of sight, because something else is in front");
            var began = Stopwatch.GetTimestamp();
            var process = new Process { StartInfo = new(launcherPath, (_basicDrawing || _crashes >= 2 ? "--software " : "") + (behind ? "--behind" : "")) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(launcherPath) }, EnableRaisingEvents = true };
            process.Exited += (_, _) =>
            {
                bool expected;
                lock (_gate) expected = _stopping || process != _launcher;
                var ran = Stopwatch.GetElapsedTime(began);
                log($"Launcher ended with code 0x{process.ExitCode:X} after {ran.TotalMinutes:0.0} min; {Report.Memory()}");
                if (expected) return;
                _again = true;
                // One that worked for a while does not have a broken graphics driver. Drawing without the GPU is slow, so it is only for those that fail at once.
                if (ran > TimeSpan.FromMinutes(2)) _crashes = 0;
                if (process.ExitCode == BlankScreen.ExitCode && !_basicDrawing)
                {
                    _basicDrawing = true;
                    try { EnsureLauncher(); return; } catch (Exception e) { log($"Restart failed: {e.Message}"); }
                }
                Interlocked.Increment(ref _crashes);
                LauncherExited?.Invoke();
            };
            _launcher = process;
            process.Start();
        }
    }

    public void StopLauncher()
    {
        lock (_gate)
        {
            _stopping = true;
            _crashes = 0; _again = false;
            if (_launcher is { HasExited: false } p) try { p.Kill(); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
    }

    public void NotifyUser(string message) => StartConditions.Tell(message);
}
