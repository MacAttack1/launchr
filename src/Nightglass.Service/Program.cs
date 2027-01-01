using System.Diagnostics;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using Microsoft.Win32;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Modes;
using Nightglass.Core.Updates;

ServiceBase.Run(new WatchdogService());

/// <summary>
/// Runs as LocalSystem with four jobs: give the user a desktop if LAUNCHR's own recovery has failed, fetch updates,
/// report frame times to the performance overlay, see <see cref="FrameServer"/>, and switch the device's own power modes, see <see cref="PowerServer"/>.
/// It decides the first two by itself. Other programs can only switch updates off or ask for an early check, see <see cref="UpdateFiles"/>.
/// </summary>
sealed class WatchdogService : ServiceBase
{
    readonly Log _log = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Nightglass", "logs"), "watchdog");
    readonly WatchdogPolicy _policy = new();
    readonly CancellationTokenSource _stop = new();
    Timer? _timer, _updates;
    int _busy, _updating;
    Updater? _updater;

    public WatchdogService() { ServiceName = "NightglassWatchdog"; }
    /// <summary>An update replaces files only, so the name that people see in the list of services is put right here.</summary>
    void NameItself()
    {
        try
        {
            using var me = new ServiceController(ServiceName); var name = Product.Name + " recovery watchdog";
            if (me.DisplayName == name) return;
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe")) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in new[] { "config", ServiceName, "DisplayName=", name }) start.ArgumentList.Add(a);
            using var p = Process.Start(start); p?.WaitForExit(10000); _log.Info($"Service is now called {name}: {p?.ExitCode}");
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { _log.Error("Name of the service", e); }
    }
    protected override void OnStart(string[] args) { _log.Info("Watchdog started"); if (ServiceName == "NightglassWatchdog") _ = Task.Run(NameItself); _timer = new(_ => Check(), null, 5000, 3000); _updates = new(_ => Update(), null, 10000, 5000); _ = Task.Run(() => new FrameServer(_log).RunAsync(_stop.Token)); _ = Task.Run(() => new PowerServer(_log).RunAsync(_stop.Token)); }
    protected override void OnStop() { _stop.Cancel(); _timer?.Dispose(); _updates?.Dispose(); _log.Info("Watchdog stopped"); }

    async void Update()
    {
        if (Interlocked.Exchange(ref _updating, 1) == 1) return;
        try
        {
            if (_updater is null)
            {
                _updater = new(UpdateFiles.ForThisDevice(), AppContext.BaseDirectory, Product.Version, new UpdatePlatform(), TimeProvider.System, _log.Info);
                _updater.Settle(DateTimeOffset.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64));
            }
            await _updater.TickAsync(_stop.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log.Error("Update", e); }
        finally { Volatile.Write(ref _updating, 0); }
    }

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
                if (_policy.Observe(session, Runs("Nightglass.Session"), Runs("explorer"), DateTimeOffset.UtcNow)) Rescue(token);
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

sealed class UpdatePlatform : IUpdatePlatform
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30), DefaultRequestHeaders = { { "User-Agent", Product.Name }, { "Accept", "application/vnd.github+json" } } };
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool MoveFileEx(string from, string? to, int flags);

    public async Task<string?> GetLatestReleaseAsync(CancellationToken ct)
    {
        foreach (var repository in Product.Repositories)
        {
            using var answer = await Http.GetAsync(Product.UpdateFeed(repository), ct);
            if (answer.StatusCode == System.Net.HttpStatusCode.NotFound) continue; // not renamed yet, private or empty
            answer.EnsureSuccessStatusCode();
            return await answer.Content.ReadAsStringAsync(ct);
        }
        return null;
    }

    public async Task DownloadAsync(Uri from, string to, long size, Action<double> progress, CancellationToken ct)
    {
        using var answer = await Http.GetAsync(from, HttpCompletionOption.ResponseHeadersRead, ct);
        answer.EnsureSuccessStatusCode();
        await using var source = await answer.Content.ReadAsStreamAsync(ct);
        await using var target = File.Create(to);
        var buffer = new byte[1 << 17];
        long done = 0;
        for (int n; (n = await source.ReadAsync(buffer, ct)) > 0;)
        {
            if ((done += n) > size) throw new InvalidDataException("The download is larger than announced.");
            await target.WriteAsync(buffer.AsMemory(0, n), ct);
            progress((double)done / size);
        }
    }

    public void ReplaceAtRestart(string from, string to)
    {
        if (!MoveFileEx(from, to, 1 | 4)) throw new System.ComponentModel.Win32Exception(); // replace, at the next start
    }
}
