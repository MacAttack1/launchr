using System.Diagnostics;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using Microsoft.Win32;
using Vela.Core.Infrastructure;
using Vela.Core.Modes;

ServiceBase.Run(new WatchdogService());

/// <summary>
/// Runs as LocalSystem and takes no commands from anyone, so it adds nothing to attack. Its one job is to
/// give the user a desktop if Vela's own recovery has failed.
/// </summary>
sealed class WatchdogService : ServiceBase
{
    readonly Log _log = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Vela", "logs"), "watchdog");
    readonly WatchdogPolicy _policy = new();
    Timer? _timer;
    int _busy;

    public WatchdogService() { ServiceName = "VelaWatchdog"; }
    protected override void OnStart(string[] args) { _log.Info("Watchdog started"); _timer = new(_ => Check(), null, 5000, 3000); }
    protected override void OnStop() { _timer?.Dispose(); _log.Info("Watchdog stopped"); }

    void Check()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            var console = WTSGetActiveConsoleSessionId();
            nint token = 0;
            // No token means nobody is signed in, which is normal at the sign-in screen.
            int? session = console != uint.MaxValue && WTSQueryUserToken(console, out token) ? (int)console : null;
            try
            {
                bool Runs(string name) { var all = Process.GetProcessesByName(name); var any = all.Any(p => p.SessionId == session); foreach (var p in all) p.Dispose(); return any; }
                if (_policy.Observe(session, Runs("Vela.Session"), Runs("explorer"), DateTimeOffset.UtcNow)) Rescue(token);
            }
            finally { if (token != 0) CloseHandle(token); }
        }
        catch (Exception e) { _log.Error("Check", e); }
        finally { Volatile.Write(ref _busy, 0); }
    }

    void Rescue(nint token)
    {
        _log.Error("Nothing is providing a desktop. Turning Gaming Mode off for this user and starting Explorer.");
        using (var id = new System.Security.Principal.WindowsIdentity(token))
        using (var k = Registry.Users.OpenSubKey($@"{id.User}\Software\Microsoft\Windows NT\CurrentVersion\Winlogon", writable: true))
            k?.DeleteValue("Shell", throwOnMissingValue: false);
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), desktop = @"winsta0\default" };
        if (!CreateEnvironmentBlock(out var env, token, false)) env = 0;
        try
        {
            if (!CreateProcessAsUser(token, explorer, null, 0, 0, false, 0x400, env, null, ref si, out var pi)) { _log.Error($"Explorer did not start, error {Marshal.GetLastWin32Error()}"); return; }
            CloseHandle(pi.process); CloseHandle(pi.thread);
        }
        finally { if (env != 0) DestroyEnvironmentBlock(env); }
    }

    [DllImport("kernel32")] static extern uint WTSGetActiveConsoleSessionId();
    [DllImport("wtsapi32", SetLastError = true)] static extern bool WTSQueryUserToken(uint session, out nint token);
    [DllImport("kernel32")] static extern bool CloseHandle(nint h);
    [DllImport("userenv", SetLastError = true)] static extern bool CreateEnvironmentBlock(out nint env, nint token, bool inherit);
    [DllImport("userenv")] static extern bool DestroyEnvironmentBlock(nint env);
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcessAsUser(nint token, string app, string? command, nint pa, nint ta, bool inherit, uint flags, nint env, string? dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO { public int cb; public string? reserved, desktop, title; public int x, y, w, h, cx, cy, fill, flags; public short show, r2; public nint r3, stdin, stdout, stderr; }
    [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public nint process, thread; public int pid, tid; }
}
