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
    bool _basicDrawing;

    /// <summary>Raised when the launcher ends without being told to.</summary>
    public event Action? LauncherExited;
    public int? LauncherId { get { lock (_gate) return _launcher is { HasExited: false } p ? p.Id : null; } }

    public bool IsDesktopShellRunning => explorer.IsRunning;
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
            var process = new Process { StartInfo = new(launcherPath, _basicDrawing || _crashes >= 2 ? "--software" : "") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(launcherPath) }, EnableRaisingEvents = true };
            process.Exited += (_, _) =>
            {
                bool expected;
                lock (_gate) expected = _stopping || process != _launcher;
                log($"Launcher ended with code {process.ExitCode}");
                if (expected) return;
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
            _crashes = 0;
            if (_launcher is { HasExited: false } p) try { p.Kill(); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
    }

    public void NotifyUser(string message) => StartConditions.Tell(message);
}
