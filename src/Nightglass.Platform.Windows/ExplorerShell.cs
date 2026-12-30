using System.Diagnostics;
using Microsoft.Win32;
namespace Nightglass.Platform.Windows;

/// <summary>Starts and stops Explorer as the desktop shell, and reads or writes the per-user shell setting.</summary>
public sealed class ExplorerShell(Action<string> log)
{
    const string Winlogon = @"Software\Microsoft\Windows NT\CurrentVersion\Winlogon";
    static readonly string Explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    static nint Taskbar => Native.FindWindow("Shell_TrayWnd", null);
    public bool IsRunning => Taskbar != 0;

    public static string? UserShell
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(Winlogon); return k?.GetValue("Shell") as string; }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(Winlogon);
            if (value is null) k.DeleteValue("Shell", throwOnMissingValue: false); else k.SetValue("Shell", value, RegistryValueKind.String);
        }
    }

    public async Task<bool> StartAsync(CancellationToken ct)
    {
        if (IsRunning) { Native.ShowWindow(Taskbar, 5); return true; }
        // Explorer only becomes the desktop when it is the configured shell; otherwise it opens a folder window.
        // The value is put back straight after. If power fails in between, the next start shows the desktop, which is safe.
        var configured = UserShell;
        try
        {
            UserShell = null;
            Process.Start(new ProcessStartInfo(Explorer) { UseShellExecute = false })?.Dispose();
            return await WaitAsync(() => IsRunning, TimeSpan.FromSeconds(15), ct);
        }
        catch (Exception e) when (e is not OperationCanceledException) { log($"Explorer start failed: {e.Message}"); return false; }
        finally { if (configured is not null) UserShell = configured; }
    }

    public async Task<bool> StopAsync(CancellationToken ct)
    {
        var bar = Taskbar;
        if (bar == 0) return true;
        Native.GetWindowThreadProcessId(bar, out var pid);
        // The message behind the taskbar's "Exit Explorer" command: Explorer saves its state and leaves.
        Native.PostMessage(bar, Native.WM_EXPLORER_EXIT, 0, 0);
        if (await WaitAsync(() => !IsRunning, TimeSpan.FromSeconds(4), ct)) return true;
        log("Explorer ignored the exit request; ending the process");
        try { using var p = Process.GetProcessById((int)pid); if (p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase)) p.Kill(); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { log(e.Message); }
        return await WaitAsync(() => !IsRunning, TimeSpan.FromSeconds(3), ct);
    }

    /// <summary>For packaged games that refuse to start without Explorer: run it, but keep the taskbar hidden.</summary>
    public async Task<bool> StartHiddenAsync(CancellationToken ct)
    {
        if (!await StartAsync(ct)) return false;
        Native.ShowWindow(Taskbar, 0);
        return true;
    }

    static async Task<bool> WaitAsync(Func<bool> done, TimeSpan limit, CancellationToken ct)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < limit; await Task.Delay(50, ct)) if (done()) return true;
        return done();
    }
}
