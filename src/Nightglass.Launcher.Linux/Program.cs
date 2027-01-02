using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Nightglass.Contracts;
using Nightglass.Core.Downloads;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Library;
using Nightglass.Core.Music;
using Nightglass.Core.Stores;
using Nightglass.Core.Updates;
using Nightglass.Core.Windows;
using Nightglass.Launcher.UI;
using Nightglass.Launcher.UI.Controls;
using Nightglass.Launcher.UI.Screens;
using Nightglass.Launcher.UI.Text;
using Nightglass.Platform.Linux;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        var paths = Begin.Here();
        var log = new Log(paths.Logs, "launcher");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Error("Launcher crashed", e.ExceptionObject as Exception);
        try
        {
            var software = args.Contains("--software");
            log.Info($"{SystemControls.Model}. Drawing {(software ? "without" : "with")} the GPU");
            return AppBuilder.Configure(() => new LauncherApp(paths, log, software, args.Contains("--behind"))).UseX11().UseSkia()
                .With(new X11PlatformOptions { RenderingMode = software ? [X11RenderingMode.Software] : [X11RenderingMode.Egl, X11RenderingMode.Glx, X11RenderingMode.Software], WmClass = "launchr", EnableSessionManagement = false })
                .StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
        }
        catch (Exception e) { log.Error("Launcher failed", e); return 1; }
    }
}

/// <param name="behind">A game is running, so nothing is shown until it ends.</param>
sealed class LauncherApp(AppPaths paths, Log log, bool software, bool behind) : NightglassApp
{
    public override void OnFrameworkInitializationCompleted()
    {
        var settings = AppSettings.Load(paths.Settings);
        var link = new SessionLink(log);
        // The other stores have no way to run their games on Linux without their own Windows program.
        IReadOnlyList<IStoreProvider> stores = [.. StoreRegistry.Load(Path.Combine(AppContext.BaseDirectory, "plugins"), log.Info).Providers.Where(s => s.Id is "steam" or "epic" or "gog")];
        var host = new LinuxStoreHost(log.Info);
        var windows = new GameWindows(log.Info, behind: behind);
        var programs = new Programs(log.Info);
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        var tools = new ToolRunner(paths.Tools, http, programs.Tie, log.Info);
        var (epic, gog) = (new EpicAccount(host, tools, programs), new GogAccount(host, tools, programs, http, () => L.Current.Culture));
        MainWindow? window = null;
        List<IGameDownloader> downloaders = [epic, gog];
        if (stores.OfType<SteamStore>().FirstOrDefault() is { } steam) downloaders.Add(new SteamDownloads(steam, host, programs, () => window?.State.Busy == true) { Patience = (TimeSpan.FromSeconds(12), TimeSpan.FromMinutes(5)) }); // Steam for Linux also brings its own libraries up to date when it starts
        var controls = new SystemControls(paths, log.Info);
        Nightglass.Core.Input.KnownPads.QuickName = controls.ExtraButtons.FirstOrDefault(b => b.Button == Nightglass.Core.Input.KnownPads.LegionR).Name ?? "Guide + A";
        controls.Scope = windows.Graphics;
        controls.RestoreGraphics();
        StorageScreen.Places = Places;
        FileWork.Opener = path => new(LaunchKind.Executable, "/usr/bin/xdg-open", "\"" + path.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"", Path.GetDirectoryName(path));
        Friends.Elsewhere = (Discord.Installed, Discord.Start);
        var services = new LauncherServices(new GameLibrary(paths.Library), stores, host, controls, link, new WindowPlatform(windows), new StoreWindowPlatform(windows), paths, settings,
            new UpdateFiles("/var/lib/launchr/requests", "/var/lib/launchr/updates"), new Installer(log), new GameInfoLoader(Path.Combine(paths.ArtCache, "info"), () => settings.DownloadArtwork, null, log.Info),
            new DownloadQueue(paths.Downloads, downloaders, log.Info) { Online = () => controls.Online }, [epic, gog], new Nightglass.Core.Themes.ThemeStore(paths.Themes, log.Info), log.Info) { Frames = new FrameFeed(log.Info) };
        Speaker.Connect(log);
        MenuMusic.Output = new MusicPlayer(log.Info).Play;
        _ = Drives.MountAsync(log.Info);
        window = new MainWindow(services, thrifty: software, behind: behind);
        Ticker.Stage = window;
        window.State.Drives = () => [.. Drives.Games().Where(d => d.Total > 16L << 30).Select(d => new DriveSpace(d.Root, d.Label ?? L.T("Device"), d.Free, d.Total))];
        window.State.ShareFolders = () => ShareFolders();
        windows.UseMain(window.TryGetPlatformHandle()!.Handle);
        windows.UseOverlay(window.Quick.TryGetPlatformHandle()!.Handle, keys: true);
        windows.UseOverlay(window.Keyboard.TryGetPlatformHandle()!.Handle, keys: false);
        foreach (var over in new Window[] { window.Quick, window.Keyboard })
            over.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Visual.IsVisibleProperty && over.TryGetPlatformHandle() is { } h) windows.ShowOverlay(h.Handle, over.IsVisible); };
        async Task BeginAsync()
        {
            await Task.Delay(300); // the first picture
            await link.ConnectAsync();
            var begun = window.State.BeginAsync(); // a slow answer from a store must not hold up the rest
            if (settings.Profile is { } profile) await Task.Run(() => services.System.ApplyProfile(profile));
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
        // One failing control must not take the whole interface down. Crash recovery is for what this cannot catch.
        Dispatcher.UIThread.UnhandledException += (_, e) => { log.Error("Interface error", e.Exception); e.Handled = true; window.State.Tell(L.T("Something went wrong. The details are in the log.")); };
        base.OnFrameworkInitializationCompleted();
    }

    static List<(string, string)> ShareFolders()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return [(L.T("Downloads"), Path.Combine(home, "Downloads")), .. Drives.Games().Where(d => d.Removable).Select(d => (d.Label ?? d.Root, d.Root))];
    }

    /// <summary>The user's folders, this device, and what is plugged in. All of them have a trash.</summary>
    static IReadOnlyList<FilePlace> Places() =>
        [.. FilePlace.Folders(), .. Drives.Games().Select(d => new FilePlace(d.Removable ? d.Label ?? d.Root : L.T("Device"), d.Root, "hard-drive", d.Free, d.Total))];

    static void StartController(MainWindow window)
    {
        var pads = new Evdev(keys: false);
        var repeat = new NavRepeater(window.Navigate);
        var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var guide = false; // while it is held, the other buttons are part of a combination
        timer.Tick += (_, _) =>
        {
            var pointing = window.Pointing; // the controller works as a mouse in a store's window
            var active = !pointing && (window.IsActive || window.Quick.IsActive || window.Keyboard.IsVisible);
            timer.Interval = TimeSpan.FromMilliseconds(active || pointing ? 16 : 250); // almost no work while a game is in front
            pads.Poll(b => { guide |= b == "pad:guide"; if (guide) return; if (pointing) window.PointerDown(b); else if (active) repeat.Press(b); }, b => { if (b == "pad:guide") guide = false; window.PointerUp(b); repeat.Release(b); }, () => { guide = false; window.PointerUp("pad:a"); window.PointerUp("pad:x"); repeat.Reset(); });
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
        if (await SessionSocket.ConnectAsync(TimeSpan.FromSeconds(10)) is not { } channel) { log.Error("No session host to connect to"); return; }
        _channel = channel;
        await channel.SendAsync(new LauncherReady(Environment.ProcessId));
        _ = Task.Run(async () =>
        {
            try { while (await channel.ReceiveAsync() is { } m) Received?.Invoke(m); } catch (IOException) { }
            _channel = null;
            log.Error("The session host closed the connection");
            while (_channel is null) { await Task.Delay(3000); await ConnectAsync(); }
        });
    }
}

/// <summary>Discord comes from Flathub, into the user's own folder, so nobody is asked for a password.</summary>
static class Discord
{
    public const string Id = "com.discordapp.Discord";
    public static LaunchSpec Start { get; } = new(LaunchKind.Executable, "/usr/bin/flatpak", "run " + Id, ProcessRoot: "/app/discord");
    public static bool Installed() => Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "flatpak", "app", Id)) || Directory.Exists("/var/lib/flatpak/app/" + Id);
}

/// <summary>Linux brings Steam along, and the other stores need no program of their own.</summary>
sealed class Installer(Log log) : IStoreInstaller
{
    public async Task<StoreInstallResult> DiscordAsync()
    {
        foreach (var step in new string[][] { ["remote-add", "--user", "--if-not-exists", "flathub", "https://dl.flathub.org/repo/flathub.flatpakrepo"], ["install", "--user", "--noninteractive", "-y", "flathub", Discord.Id] })
        {
            var a = await Tool.RunAsync("flatpak", step, 1800);
            log.Info($"Discord: flatpak {step[0]} ended with {a.Code} {a.Errors.Trim()}");
            if (!a.Ok) return StoreInstallResult.SomeFailed;
        }
        return Discord.Installed() ? StoreInstallResult.Done : StoreInstallResult.SomeFailed;
    }
    public Task<StoreInstallResult> InstallAsync(IReadOnlyList<string> storeIds) => Task.FromResult(StoreInstallResult.SomeFailed);
    public Task<StoreInstallResult> SensorDriverAsync(bool remove) => Task.FromResult(StoreInstallResult.SomeFailed);
}

/// <summary>Plays the interface sounds. A new one replaces the one before it.</summary>
static class Speaker
{
    static Dictionary<Cue, short[]> _own = [], _store = [], _pack = [];
    static short[]? _start;

    /// <summary>The samples of a sound file that LAUNCHR made itself: its speed and channels are at fixed places.</summary>
    static (short[] Samples, int Rate, int Channels) Open(byte[] wave) => (System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(wave.AsSpan(44)).ToArray(), BitConverter.ToInt32(wave, 24), BitConverter.ToInt16(wave, 22));

    public static void Connect(Log log)
    {
        var (brief, longer) = (new SingleSound(log.Info), new SingleSound(log.Info));
        var (rate, channels) = (0, 0);
        Dictionary<Cue, short[]> Make(Func<Cue, byte[]> wave) => Enum.GetValues<Cue>().Where(c => c != Cue.Start).ToDictionary(c => c, c => { (var s, rate, channels) = Open(wave(c)); return s; });
        (_own, _store) = (Make(Sounds.Wave), Make(Sounds.StoreWave));
        Sounds.Hush = longer.Stop;
        Sounds.PackChanged = p => { brief.Stop(); longer.Stop(); Load(p, log); };
        Sounds.Output = c =>
        {
            if (c != Cue.Start) { if (_pack.TryGetValue(c, out var mine)) brief.Play(mine, SoundFile.Rate, 2); else brief.Play((Sounds.Store ? _store : _own)[c], rate, channels); return; }
            if (_start is not { } s) return;
            longer.Play(s, SoundFile.Rate, 2);
            MenuMusic.Wait(TimeSpan.FromSeconds(s.Length / 2.0 / SoundFile.Rate));
        };
    }

    /// <summary>Reads a pack at once: these files are short. One that cannot be read leaves LAUNCHR's own sound in place.</summary>
    static void Load(string? pack, Log log)
    {
        (_pack, _start) = ([], null);
        if (pack is null) return;
        foreach (var cue in Enum.GetValues<Cue>())
        {
            if (SoundPacks.File(pack, cue) is not { } file) continue;
            try
            {
                var (samples, _, _) = SoundFile.ReadAll(file, cue == Cue.Start ? 20 : 4);
                if (samples.All(s => Math.Abs((int)s) < 8)) { log.Info($"Sound {Path.GetFileName(file)} is silent"); continue; }
                if (cue == Cue.Start) _start = samples; else _pack[cue] = samples;
            }
            catch (IOException e) { log.Error($"Sound {Path.GetFileName(file)}: {e.Message}"); }
        }
        log.Info($"Sound pack: {string.Join(", ", _pack.Keys)}{(_start is null ? "" : ", Start")}");
    }
}

sealed class StoreWindowPlatform(GameWindows windows) : IStoreWindows
{
    public void Begin(string? folder) => windows.Begin(folder);
    public int Arrange(Box? area, bool mayRaise) => windows.Arrange(area, mayRaise);
    public void End(bool minimise) => windows.End(minimise);
    public bool OtherInFront(string? except) => windows.OtherInFront(except);
    public bool AnyRunning(string folder) => Processes.Under(folder, withoutGames: true).Count > 0;
    public void Start(LaunchSpec launch) => Processes.Start(launch);
    public (int X, int Y) Pointer => windows.Pointer;
    public void MovePointer(int x, int y) => windows.MovePointer(x, y);
    public void Wheel(int amount) => windows.Wheel(amount);
    public void Button(bool left, bool down) => windows.Button(left, down);
    public void Type(string text) => windows.Type(text);
    public void Press(PadKey key) => windows.Press(key switch { PadKey.Enter => 28, PadKey.Delete => 14, PadKey.Escape => 1, PadKey.Up => 103, PadKey.Left => 105, PadKey.Right => 106, PadKey.Down => 108, _ => 15 }, shift: key == PadKey.BackTab);
    public void NeverActivate(nint window) { } // told to the window system when the launcher starts
}

sealed class WindowPlatform(GameWindows windows) : IWindowPlatform
{
    public void AllowNextForeground() => windows.FollowNew();
    public void Activate(nint window) => windows.Activate(window);
    public nint Foreground => windows.Foreground;
    public void MakeClickThrough(nint window) => windows.UseOverlay(window, keys: null);
    public void Raise(nint window) => windows.Raise(window);
    public int ForegroundProcess => windows.ForegroundProcess;
    public void ShowGame() => windows.ShowGame();
    public bool OneAtATime => windows.OneAtATime;
    public bool ScreenTaken => windows.ScreenTaken;
    public string? GameIn(nint window) => windows.GameIn(window);
    public void Close(nint window, bool force) => windows.Close(window, force);
    [System.Runtime.InteropServices.DllImport("libc")] static extern int malloc_trim(nint keep);
    /// <summary>Only memory is given back. Linux would not let LAUNCHR take its place at the processor back after it had stepped down.</summary>
    public void Rest(bool rest)
    {
        if (!rest) return;
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        malloc_trim(0);
    }
}
