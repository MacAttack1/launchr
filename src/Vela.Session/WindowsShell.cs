using System.Diagnostics;
using Vela.Core.Modes;
using Vela.Platform.Windows;
namespace Vela.Session;

/// <summary>Connects the mode manager to Explorer and the launcher process.</summary>
sealed class WindowsShell(ExplorerShell explorer, string launcherPath, Action<string> log) : IShellPlatform
{
    readonly Lock _gate = new();
    Process? _launcher;
    bool _stopping;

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
            var process = new Process { StartInfo = new(launcherPath) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(launcherPath) }, EnableRaisingEvents = true };
            process.Exited += (_, _) =>
            {
                bool expected;
                lock (_gate) expected = _stopping || process != _launcher;
                log($"Launcher ended with code {process.ExitCode}");
                if (!expected) LauncherExited?.Invoke();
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
            if (_launcher is { HasExited: false } p) try { p.Kill(); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
    }

    public void NotifyUser(string message) => StartConditions.Tell(message);
}
