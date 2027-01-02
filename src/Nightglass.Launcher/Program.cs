using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Nightglass.Contracts;
using Nightglass.Core.Downloads;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Library;
using Nightglass.Core.Modes;
using Nightglass.Core.Music;
using Nightglass.Core.Stores;
using Nightglass.Core.Updates;
using Nightglass.Launcher.UI;
using Nightglass.Launcher.UI.Controls;
using Nightglass.Launcher.UI.Text;
using Nightglass.Platform.Windows;
using Screen = Nightglass.Platform.Windows.Screen;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args is [GraphicsDriver.Argument, ..]) return GraphicsDriver.Run(args[1..]);
        var paths = AppPaths.ForCurrentUser();
        var log = new Log(paths.Logs, "launcher");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Error("Launcher crashed", e.ExceptionObject as Exception);
        try
        {
            var adapters = Screen.Adapters();
            var software = args.Contains("--software") || BlankScreen.NeedsBasicDrawing(adapters);
            log.Info($"Display adapters: {string.Join(", ", adapters)}. Drawing {(software ? "without" : "with")} the GPU");
            return AppBuilder.Configure(() => new LauncherApp(paths, log, software, args.Contains("--behind"))).UseWin32().UseSkia()
                .With(new Win32PlatformOptions { RenderingMode = software ? [Win32RenderingMode.Software] : [Win32RenderingMode.AngleEgl, Win32RenderingMode.Software] })
                .StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
        }
        catch (Exception e) { log.Error("Launcher failed", e); return 1; }
    }
}

/// <param name="behind">A game is running, so nothing is shown and the screen is not judged.</param>
sealed class LauncherApp(AppPaths paths, Log log, bool software, bool behind) : NightglassApp
{
    public override void OnFrameworkInitializationCompleted()
    {
        var settings = AppSettings.Load(paths.Settings);
        var link = new SessionLink(log);
        // Program Files is writable by administrators only, which is what makes loading plugins from it safe.
        var stores = StoreRegistry.Load(Path.Combine(AppContext.BaseDirectory, "plugins"), log.Info).Providers;
        var host = new WindowsStoreHost(log.Info);
        var windows = new StoreWindows(log.Info);
        var programs = new Programs(windows, log.Info);
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        var tools = new ToolRunner(paths.Tools, http, programs.Tie, log.Info);
        var (epic, gog) = (new EpicAccount(host, tools, programs), new GogAccount(host, tools, programs, http, () => L.Current.Culture));
        MainWindow? window = null;
        List<IGameDownloader> downloaders = [epic, gog];
        if (stores.OfType<SteamStore>().FirstOrDefault() is { } steam) downloaders.Add(new SteamDownloads(steam, host, programs, () => window?.State.Busy == true));
        var controls = new SystemControls(paths, log.Info);
        var services = new LauncherServices(new GameLibrary(paths.Library), stores, host, controls, link, new WindowPlatform(), new StoreWindowPlatform(windows), paths, settings, UpdateFiles.ForThisDevice(), new StoreInstaller(log), new GameInfoLoader(Path.Combine(paths.ArtCache, "info"), () => settings.DownloadArtwork, null, log.Info), new DownloadQueue(paths.Downloads, downloaders, log.Info) { Online = () => controls.Online }, [epic, gog], new Nightglass.Core.Themes.ThemeStore(paths.Themes, log.Info), log.Info) { Frames = new FrameFeed(log.Info) };
        Speaker.Connect(log);
        MenuMusic.Output = new MusicPlayer(log.Info).Play;
        window = new MainWindow(services, thrifty: software, behind: behind);
        Ticker.Stage = window;
        async Task BeginAsync()
        {
            // The session host waits for this. Report ready only once something is really on the screen.
            if (!behind && await StaysBlankAsync())
            {
                log.Error("The screen is black although the launcher is running");
                if (!software) { Environment.Exit(BlankScreen.ExitCode); return; }
            }
            await link.ConnectAsync();
            var begun = window.State.BeginAsync(); // a slow answer from a store must not hold up the rest
            await Task.Run(() => { if (settings.Profile is { } profile) controls.ApplyProfile(profile); else controls.LookAtPower(); });
            window.State.Raise();
            await begun;
        }
        if (behind) { log.Info("Started out of sight"); Dispatcher.UIThread.Post(() => _ = BeginAsync()); }
        else
        {
            // Once: a window that is hidden and shown again "opens" again.
            void First(object? sender, EventArgs e) { window.Opened -= First; _ = BeginAsync(); }
            window.Opened += First;
            ((IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!).MainWindow = window;
        }
        StartController(window);
        // One failing control must not take the whole shell down. Crash recovery is for what this cannot catch.
        Dispatcher.UIThread.UnhandledException += (_, e) => { log.Error("Interface error", e.Exception); e.Handled = true; window.State.Tell(L.T("Something went wrong. The details are in the log.")); };
        base.OnFrameworkInitializationCompleted();
    }

    static async Task<bool> StaysBlankAsync()
    {
        for (var i = 0; i < 8; i++) // up to 4 seconds, normally done at the first look
        {
            await Task.Delay(500);
            if (!BlankScreen.IsBlank(Screen.Sample())) return false;
        }
        return true;
    }

    static void StartController(MainWindow window)
    {
        var pads = new XInput();
        var repeat = new NavRepeater(window.Navigate);
        var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var guide = false; // while it is held, the other buttons belong to it: Guide and A is the quick menu, not a press of A
        timer.Tick += (_, _) =>
        {
            var pointing = window.Pointing; // the controller works as a mouse in a store's window
            var active = !pointing && (window.IsActive || window.Quick.IsActive || window.Keyboard.IsVisible);
            timer.Interval = TimeSpan.FromMilliseconds(active || pointing ? 16 : 250); // almost no work while a game is in front
            pads.Poll(b => { if (b == "pad:guide") guide = true; if (guide) return; if (pointing) window.PointerDown(b); else if (active) repeat.Press(b); }, b => { if (b == "pad:guide") guide = false; window.PointerUp(b); repeat.Release(b); }, () => { guide = false; window.PointerUp("pad:a"); window.PointerUp("pad:x"); repeat.Reset(); });
            window.PointerTick(pointing, pads.LeftStick, pads.RightStick, clock.Elapsed.TotalSeconds);
            clock.Restart();
            if (active) repeat.Tick(pads.LeftStick.X, pads.LeftStick.Y, DateTimeOffset.UtcNow); else repeat.Reset();
        };
        timer.Start();
    }
}

sealed class SessionLink(Log log) : ISessionLink
{
    MessageChannel? _channel;
    public event Action<SessionMessage>? Received;
    public Task SendAsync(SessionMessage message) => _channel?.SendAsync(message) ?? throw new InvalidOperationException("Not connected");

    public async Task ConnectAsync()
    {
        if (await SessionPipe.ConnectAsync(TimeSpan.FromSeconds(10)) is not { } channel) { log.Error("No session host to connect to"); return; }
        _channel = channel;
        await channel.SendAsync(new LauncherReady(Environment.ProcessId));
        _ = Task.Run(async () =>
        {
            try { while (await channel.ReceiveAsync() is { } m) Received?.Invoke(m); } catch (IOException) { }
            _channel = null;
            log.Error("The session host closed the connection");
            _ = RetryAsync();
        });
    }
    async Task RetryAsync() { while (_channel is null) { await Task.Delay(3000); await ConnectAsync(); } }
}

/// <summary>Runs the setup program with administrator rights, so Windows asks once however many stores are chosen.</summary>
sealed class StoreInstaller(Log log) : IStoreInstaller
{
    public Task<StoreInstallResult> InstallAsync(IReadOnlyList<string> storeIds) => RunAsync(["install-stores", .. storeIds]);
    public Task<StoreInstallResult> SensorDriverAsync(bool remove) => RunAsync(remove ? [Nightglass.Core.Stores.StorePackages.SensorDriver, "remove"] : [Nightglass.Core.Stores.StorePackages.SensorDriver]);
    public Task<StoreInstallResult> ChangeExtrasAsync(bool restore) => RunAsync(["bloatware", restore ? "restore" : "remove", "--quiet"]);
    public Task<Nightglass.Core.Setup.ExtrasFound> ExtrasAsync() => Task.Run(() =>
    {
        var removed = Nightglass.Core.Infrastructure.JsonStore.Load(Nightglass.Core.Setup.Bloatware.ListFile, () => new List<Nightglass.Core.Setup.WindowsExtra>());
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try { foreach (var p in new Windows.Management.Deployment.PackageManager().FindPackagesForUser("")) names.Add(p.Id.Name); } catch (Exception e) { log.Error("Apps of Windows", e); }
        var tuned = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 0) is 1;
        return new Nightglass.Core.Setup.ExtrasFound([.. Nightglass.Core.Setup.Bloatware.Apps.Where(a => names.Contains(a.Name))], [.. removed.Where(a => !names.Contains(a.Name))], tuned);
    });
    /// <summary>Discord lives in the user's own folder, so it is installed as the user and not as administrator.</summary>
    public async Task<StoreInstallResult> DiscordAsync()
    {
        var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "winget.exe");
        if (!File.Exists(winget)) return StoreInstallResult.NotReady;
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(winget, Nightglass.Core.Stores.StorePackages.Arguments(Nightglass.Core.Stores.StorePackages.Discord)) { UseShellExecute = false, CreateNoWindow = true })!;
        await p.WaitForExitAsync();
        log.Info($"Discord: winget ended with {p.ExitCode}");
        return p.ExitCode == 0 ? StoreInstallResult.Done : StoreInstallResult.SomeFailed;
    }
    async Task<StoreInstallResult> RunAsync(IReadOnlyList<string> arguments)
    {
        try
        {
            var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Nightglass.Setup.exe")) { UseShellExecute = true, Verb = "runas", WindowStyle = System.Diagnostics.ProcessWindowStyle.Minimized };
            foreach (var a in arguments) start.ArgumentList.Add(a);
            using var p = System.Diagnostics.Process.Start(start)!;
            await p.WaitForExitAsync();
            log.Info($"{arguments[0]} ended with {p.ExitCode}");
            return p.ExitCode switch { 0 => StoreInstallResult.Done, 3 => StoreInstallResult.NotReady, _ => StoreInstallResult.SomeFailed };
        }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { return StoreInstallResult.Declined; }
    }
}

/// <summary>Plays the interface sounds from memory. A new sound replaces the one before it.</summary>
static class Speaker
{
    [DllImport("winmm", EntryPoint = "PlaySoundW")] static extern bool PlaySound(nint data, nint module, uint flags);
    static Dictionary<Cue, nint> _own = [], _store = [], _pack = [];
    static (short[] Samples, int Rate, int Channels)? _start;
    static readonly SingleSound Long = new();

    public static void Connect(Log log)
    {
        // Windows reads the data while it plays, so it must stay at one place in memory for as long as the program runs.
        _own = Enum.GetValues<Cue>().Where(c => c != Cue.Start).ToDictionary(c => c, c => Keep(Sounds.Wave(c)));
        _store = Enum.GetValues<Cue>().Where(c => c != Cue.Start).ToDictionary(c => c, c => Keep(Sounds.StoreWave(c)));
        Sounds.PackChanged = p => Load(p, log);
        Sounds.Hush = Long.Stop;
        Sounds.Output = c =>
        {
            if (c != Cue.Start) { PlaySound(_pack.TryGetValue(c, out var mine) ? mine : (Sounds.Store ? _store : _own)[c], 0, 0x1 | 0x2 | 0x4); return; } // asynchronous, no default sound, from memory
            if (_start is not { } s) return;
            // On a stream of its own, or the first press of a button would end it.
            Long.Play(s.Samples, s.Rate, s.Channels);
            MenuMusic.Wait(TimeSpan.FromSeconds((double)s.Samples.Length / s.Rate / s.Channels));
        };
    }
    static nint Keep(byte[] wave) { var p = Marshal.AllocHGlobal(wave.Length); Marshal.Copy(wave, 0, p, wave.Length); return p; }

    /// <summary>Reads a pack at once: these files are short. One that cannot be read leaves LAUNCHR's own sound in place.</summary>
    static void Load(string? pack, Log log)
    {
        PlaySound(0, 0, 0); Long.Stop();
        foreach (var p in _pack.Values) Marshal.FreeHGlobal(p);
        (_pack, _start) = ([], null);
        if (pack is null) return;
        foreach (var cue in Enum.GetValues<Cue>())
        {
            if (SoundPacks.File(pack, cue) is not { } file) continue;
            try
            {
                var (samples, rate, channels) = Task.Run(() => SoundFile.ReadAll(file, cue == Cue.Start ? 20 : 4)).GetAwaiter().GetResult(); // Windows' decoders do not work on the thread of a window
                if (samples.All(s => Math.Abs((int)s) < 8)) { log.Info($"Sound {Path.GetFileName(file)} is silent"); continue; }
                if (cue == Cue.Start) _start = (samples, rate, channels); else _pack[cue] = Keep(Sounds.File(samples, rate, channels));
            }
            catch (IOException e) { log.Error($"Sound {Path.GetFileName(file)}: {e.Message}"); }
        }
        log.Info($"Sound pack: {string.Join(", ", _pack.Keys)}{(_start is null ? "" : ", Start")}");
    }
}

sealed class StoreWindowPlatform(StoreWindows windows) : IStoreWindows
{
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] static extern nint GetWindowLong(nint h, int i);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] static extern nint SetWindowLong(nint h, int i, nint v);
    readonly StoreWindows _windows = windows;
    public void Begin(string? folder) => _windows.Begin(folder);
    public int Arrange(Nightglass.Core.Windows.Box? area, bool mayRaise) => _windows.Arrange(area, mayRaise);
    public void End(bool minimise) => _windows.End(minimise);
    public bool OtherInFront(string? except) => _windows.OtherInFront(except);
    public bool AnyRunning(string folder) => _windows.AnyRunning(folder);
    public void Start(LaunchSpec launch) => _windows.Start(launch);
    public (int X, int Y) Pointer => _windows.Pointer;
    public void MovePointer(int x, int y) => _windows.MovePointer(x, y);
    public void Wheel(int amount) => _windows.Wheel(amount);
    public void Button(bool left, bool down) => _windows.Button(left, down);
    public void Type(string text) => _windows.Type(text);
    public void Press(PadKey key)
    {
        switch (key)
        {
            case PadKey.Enter: _windows.Press(0x0D); break;
            case PadKey.Delete: _windows.Press(0x08); break;
            case PadKey.Tab: _windows.Press(0x09); break;
            case PadKey.BackTab: _windows.Press(0x09, shift: true); break;
            case PadKey.Escape: _windows.Press(0x1B); break;
            case PadKey.Left: _windows.Press(0x25, extended: true); break;
            case PadKey.Up: _windows.Press(0x26, extended: true); break;
            case PadKey.Right: _windows.Press(0x27, extended: true); break;
            case PadKey.Down: _windows.Press(0x28, extended: true); break;
        }
    }
    public void NeverActivate(nint window) => SetWindowLong(window, -20, GetWindowLong(window, -20) | 0x08000000 | 0x80);
}

sealed class WindowPlatform : IWindowPlatform
{
    [DllImport("user32")] static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] static extern nint GetWindowLong(nint h, int i);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] static extern nint SetWindowLong(nint h, int i, nint v);
    public void AllowNextForeground() => AllowSetForegroundWindow(-1);
    public void Activate(nint window) => StartConditions.Activate(window);
    public nint Foreground => GetForegroundWindow();
    [DllImport("user32")] static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int height, uint flags);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint h, out int pid);
    public int ForegroundProcess => GetForegroundWindow() is var h and not 0 && GetWindowThreadProcessId(h, out var pid) != 0 ? Inner(h, pid) : 0;
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowEx(nint parent, nint after, string cls, string? title);
    /// <summary>Windows frames a Store app with a window of its own. The app is the program inside.</summary>
    static int Inner(nint window, int pid) => FindWindowEx(window, 0, "Windows.UI.Core.CoreWindow", null) is var inside and not 0 && GetWindowThreadProcessId(inside, out var app) != 0 ? app : pid;
    public string? GameIn(nint window) => Nightglass.Platform.Windows.StoreWindows.GameIn(window);
    public void Close(nint window, bool force) => Nightglass.Platform.Windows.StoreWindows.Close(window, force);
    public bool ScreenTaken => Nightglass.Platform.Windows.StoreWindows.ScreenTaken();
    [DllImport("kernel32")] static extern bool SetProcessWorkingSetSize(nint process, nint least, nint most);
    public void Rest(bool rest)
    {
        using var me = System.Diagnostics.Process.GetCurrentProcess();
        try { me.PriorityClass = rest ? System.Diagnostics.ProcessPriorityClass.BelowNormal : System.Diagnostics.ProcessPriorityClass.Normal; } catch (System.ComponentModel.Win32Exception) { }
        if (!rest) return;
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        SetProcessWorkingSetSize(me.Handle, -1, -1);
    }
    public void Raise(nint window) => SetWindowPos(window, -1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10); // same size, same place, not activated
    // Transparent to the mouse, never activated, and absent from Alt+Tab.
    public void MakeClickThrough(nint window) => SetWindowLong(window, -20, GetWindowLong(window, -20) | 0x20 | 0x80000 | 0x08000000 | 0x80);
}
