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
    /// <summary>The taskbar of every screen.</summary>
    static List<nint> Bars()
    {
        var all = new List<nint>();
        if (Taskbar is not 0 and var first) all.Add(first);
        for (nint h = 0; (h = Native.FindWindowEx(0, h, "Shell_SecondaryTrayWnd", null)) != 0;) all.Add(h);
        return all;
    }
    public bool TaskbarShows => Bars().Any(Native.IsWindowVisible);
    public void HideTaskbar() { foreach (var b in Bars()) Native.ShowWindowAsync(b, 0); }
    /// <summary>Explorer runs without its taskbar, because a game needs it.</summary>
    public bool Hidden { get; private set; }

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
        Hidden = false;
        return await BeginAsync(ct);
    }

    async Task<bool> BeginAsync(CancellationToken ct)
    {
        if (IsRunning) { if (!Hidden) foreach (var b in Bars()) Native.ShowWindow(b, 5); return true; }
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
        Hidden = false;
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
        Hidden = true; // first, so that the taskbar goes as soon as it appears
        if (!await BeginAsync(ct)) { Hidden = false; return false; }
        HideTaskbar();
        return true;
    }

    static async Task<bool> WaitAsync(Func<bool> done, TimeSpan limit, CancellationToken ct)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < limit; await Task.Delay(50, ct)) if (done()) return true;
        return done();
    }
}
