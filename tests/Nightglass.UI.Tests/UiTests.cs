using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nightglass.Contracts;
using Nightglass.Core.Device;
using Nightglass.Core.Downloads;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Library;
using Nightglass.Core.Performance;
using Nightglass.Core.Themes;
using Nightglass.Core.Updates;
using Nightglass.Launcher.UI;
using Nightglass.Launcher.UI.Controls;
using Nightglass.Launcher.UI.Screens;
using Nightglass.Launcher.UI.Text;
using Nightglass.UI.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]
namespace Nightglass.UI.Tests;

public static class TestApp { public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<NightglassApp>().UseSkia().UseHeadless(new() { UseHeadlessDrawing = false }); }

sealed class FakeSystem : ISystemControls
{
    public bool Handheld = true;
    public Func<BatteryInfo?>? Given; public BatteryInfo? Battery => Given is { } g ? g() : Handheld ? new(72, false, TimeSpan.FromMinutes(155), 11.2) : null;
    public int? Volume { get; set; } = 40;
    public bool Muted { get; set; }
    int _b = 60; public int? Brightness { get => Handheld ? _b : null; set => _b = value ?? 0; }
    public DisplayModeInfo? CurrentDisplayMode { get; private set; } = new(1920, 1080, 120);
    public IReadOnlyList<DisplayModeInfo> DisplayModes => [new(1920, 1080, 120), new(1920, 1080, 60), new(1280, 720, 60)];
    public bool SetDisplayMode(DisplayModeInfo m) { CurrentDisplayMode = m; return true; }
    public bool Online { get; set; }
    public Task<bool?> GetRadioAsync(RadioKind k) => Task.FromResult<bool?>(Handheld ? true : null);
    public Task<bool> SetRadioAsync(RadioKind k, bool on) => Task.FromResult(true);
    public Task<IReadOnlyList<WifiNetwork>> ScanWifiAsync() => Task.FromResult<IReadOnlyList<WifiNetwork>>([new("Harbour", 4, true, false), new("Cafe", 2, false, false)]);
    public string? Password; public Task<string?> ConnectWifiAsync(string n, string? p) { Password = p; return Task.FromResult<string?>(null); }
    public Task<IReadOnlyList<BluetoothDevice>> FindBluetoothAsync() => Task.FromResult<IReadOnlyList<BluetoothDevice>>([]);
    public Task<string?> PairBluetoothAsync(string id) => Task.FromResult<string?>(null);
    public PerformanceProfile? ActiveProfile { get; private set; }
    public Nightglass.Core.Device.GraphicsState? Graphics; public MediaNow? Media; public List<string> Binned = [];
    public Task<GraphicsState?> GraphicsAsync(GraphicsSetting? change = null, int value = 0) { if (Graphics is { } g && change is { } c) Graphics = c switch { GraphicsSetting.FrameLimit => g with { FrameLimit = value }, GraphicsSetting.Hdr => g with { Hdr = value != 0 }, GraphicsSetting.Vrr => g with { Vrr = value != 0 }, _ => g with { Tearing = (Tearing)value } }; return Task.FromResult(Graphics); }
    public Task<MediaNow?> PlayingAsync() => Task.FromResult(Media); public bool Recycle(string path) { Binned.Add(path); File.Delete(path); return true; }
    public bool Legion; static readonly DeviceModel _go = new("LENOVO", "83L3", "Legion Go S 8APU1");
    public bool HasDeviceModes { get; private set; } public void LookAtPower() { if (Legion && !HasDeviceModes) { HasDeviceModes = true; ActiveProfile = PerformanceProfile.Balanced; } }
    public int? Watts(PerformanceProfile p) => HasDeviceModes ? DevicePower.Watts(_go, DevicePower.ModeOf(p)) : null;
    public IReadOnlyList<(string Button, string Name)> ExtraButtons => Legion ? _go.Buttons : [];
    public List<BluetoothDevice> Paired = [new("1", "Headset", true, true), new("2", "Xbox Wireless Controller", true)];
    public Task<IReadOnlyList<BluetoothDevice>> PairedBluetoothAsync() => Task.FromResult<IReadOnlyList<BluetoothDevice>>([.. Paired]);
    public Task<string?> ForgetBluetoothAsync(string id) { Paired.RemoveAll(d => d.Id == id); return Task.FromResult<string?>(null); }
    public bool ApplyProfile(PerformanceProfile p) { ActiveProfile = p; return true; }
    public bool RestoreOriginalPower() { ActiveProfile = null; return true; }
    public PerformanceSample Sample() => new(23, 81, 7.4, 16) { CpuMhz = 4210, GpuCelsius = 64, GpuFanRpm = 1480, VramUsedGb = 5.2 };
    public Task<string> CaptureScreenAsync() => Task.FromResult("/x/Capture.png"); public string? Report; public Task<string> SaveReportAsync(string folder) { Report = folder; return Task.FromResult(Path.Combine(folder, "LAUNCHR report.zip")); }
    public DeviceSummary Describe() => new("Test device", "CPU", "GPU", "16 GB", "Windows 11", "100 GB free of 500 GB");
    public IReadOnlyList<StartupApp> StartupApps => [new("Device button service", "x.exe")];
}
sealed class FakeLink : ISessionLink
{
    public List<SessionMessage> Sent = [];
    public event Action<SessionMessage>? Received;
    public Task SendAsync(SessionMessage m) { Sent.Add(m); return Task.CompletedTask; }
    public void Push(SessionMessage m) { Received?.Invoke(m); Dispatcher.UIThread.RunJobs(); }
}
sealed class FakeWindows : IWindowPlatform { public void AllowNextForeground() { } public nint Activated, Game; public void Activate(nint w) => Activated = w; public nint Window; public nint Foreground => Window; public string? Title; public string? GameIn(nint w) => w != 0 && (w == Window || w == Game) ? Title : null; public List<(nint, bool)> Closed = []; public void Close(nint w, bool force) => Closed.Add((w, force)); public void MakeClickThrough(nint w) { } public void Raise(nint w) { } public int Front; public int ForegroundProcess => Front; public bool ScreenTaken { get; set; } public bool? Resting; public void Rest(bool rest) => Resting = rest; }
sealed class FakeFeed : Nightglass.Core.Performance.IFrameFeed { public event Action<int, double[]>? Arrived; public event Action<Nightglass.Core.Performance.SensorReading>? Sensed; public Nightglass.Core.Performance.FeedState State { get; set; } = Nightglass.Core.Performance.FeedState.Ready; public void Sense(Nightglass.Core.Performance.SensorReading r) => Sensed?.Invoke(r); public int Watched; public bool Open; public void Watch(int pid) { Watched = pid; Open = true; } public void Stop() => Open = false; public void Send(int pid, params double[] times) => Arrived?.Invoke(pid, times); }
sealed class FakeDesk : IStoreWindows
{
    public int Showing; public List<string> Log = []; public Nightglass.Core.Windows.Box? Area; public bool Other; public string Typed = "";
    public void Begin(string? folder) => Log.Add("begin " + folder);
    public int Arrange(Nightglass.Core.Windows.Box? area, bool mayRaise) { Area = area; return Showing; }
    public void End(bool minimise) => Log.Add("end " + minimise);
    public bool OtherInFront(string? except) => Other;
    public bool AnyRunning(string folder) => false;
    public void Start(LaunchSpec l) => Log.Add("start " + l.Arguments);
    public (int X, int Y) Pointer { get; set; } = (600, 400);
    public void MovePointer(int x, int y) => Pointer = (Pointer.X + x, Pointer.Y + y);
    public void Wheel(int amount) => Log.Add("wheel");
    public void Button(bool left, bool down) => Log.Add($"{(left ? "left" : "right")} {(down ? "down" : "up")}");
    public void Type(string text) => Typed += text;
    public void Press(PadKey key) => Log.Add(key.ToString());
    public void NeverActivate(nint window) { }
}
sealed class FakeStore(params StoreGame[] games) : IStoreProvider
{
    public List<StoreGame> Owned = []; public Action? OnList; public bool ListsOwnedGames => true;
    public IEnumerable<StoreGame> FindOwnedGames(IStoreHost h) => Owned.ToList();
    public (LaunchSpec Quit, LaunchSpec Restart)? WriteList(IStoreHost h) { if (OnList is not { } f) return null; f(); return (new(LaunchKind.Executable, "s", "-shutdown"), new(LaunchKind.Executable, "s", "-silent")); }
    public string Id => "steam"; public string DisplayName => "Steam"; public bool IsPresent(IStoreHost h) => true;
    public IEnumerable<StoreGame> FindInstalledGames(IStoreHost h) => games; public LaunchSpec? OpenClient(IStoreHost h) => new(LaunchKind.Uri, "steam://open", ProcessRoot: "/steam");
}
sealed class OtherStore(string id, string name, bool present) : IStoreProvider
{
    public bool Present = present;
    public string Id => id; public string DisplayName => name; public bool IsPresent(IStoreHost h) => Present;
    public List<StoreGame> Games = [], Owned = [];
    public IEnumerable<StoreGame> FindInstalledGames(IStoreHost h) => Games.ToList(); public IEnumerable<StoreGame> FindOwnedGames(IStoreHost h) => Owned.ToList(); public LaunchSpec? OpenClient(IStoreHost h) => new(LaunchKind.Uri, id + "://");
}
sealed class FakeInstaller : IStoreInstaller
{
    public Nightglass.Core.Setup.ExtrasFound Extras = new([new("MSTeams", "Microsoft Teams"), new("Microsoft.BingNews", "News"), new("Microsoft.Copilot", "Copilot")], [], false);
    public Task<Nightglass.Core.Setup.ExtrasFound> ExtrasAsync() => Task.FromResult(Extras);
    public Task<StoreInstallResult> ChangeExtrasAsync(bool restore) { Extras = restore ? Extras with { Tuned = false } : new([], [.. Extras.Installed.Select(a => a with { Family = a.Name + "_8wekyb3d8bbwe" })], true); return Task.FromResult(Result); }
    public string? Driver; public Task<StoreInstallResult> SensorDriverAsync(bool remove) { Driver = remove ? "removed" : "installed"; return Task.FromResult(Result); }
    public bool Discord; public Task<StoreInstallResult> DiscordAsync() { Discord = true; return Task.FromResult(Result); }
    public List<string> Asked = []; public StoreInstallResult Result = StoreInstallResult.Done;
    public Action? Then; public Task<StoreInstallResult> InstallAsync(IReadOnlyList<string> ids) { Asked.AddRange(ids); Then?.Invoke(); return Task.FromResult(Result); }
}
/// <summary>Answers like Steam's public pages, with invented content and painted pictures.</summary>
sealed class FakeSteam : HttpMessageHandler
{
    public bool Offline; public List<string> Asked = [];
    static string Shots(string id) => string.Join(',', Enumerable.Range(0, 6).Select(i => $$"""{"path_thumbnail":"https://pictures.example/{{id}}-{{i}}","path_full":"https://pictures.example/{{id}}-{{i}}-large"}"""));
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
    {
        var url = r.RequestUri!; Asked.Add(url.AbsoluteUri);
        if (Offline) throw new HttpRequestException("offline");
        var id = System.Text.RegularExpressions.Regex.Match(url.Query, "app(?:id|ids)=(\\d+)").Groups[1].Value;
        if (url.Host == "pictures.example")
        {
            var stream = new MemoryStream(); Dispatcher.UIThread.Invoke(() => NightScene.Get(url.AbsolutePath, 480, 270).Save(stream));
            return Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(stream.ToArray()) });
        }
        var json = url.AbsolutePath switch
        {
            "/api/appdetails" => $$$"""{"{{{id}}}":{"success":true,"data":{"short_description":"Trade what you salvage &amp; keep the lighthouse lit through the winter. Every island remembers what you took from it.","genres":[{"description":"Adventure"},{"description":"Strategy"}],"release_date":{"date":"14 Mar, 2025"},"metacritic":{"score":84},"screenshots":[{{{Shots(id)}}}]} } }""",
            "/ISteamNews/GetNewsForApp/v2/" => $$$"""{"appnews":{"newsitems":[{"title":"Winter update {{{id}}}: storms, ice and a new harbour","contents":"[h1]Storms[/h1][p]The sea is [b]rougher[/b].[/p][list][*]New harbour[*]Ice on the northern route[/list]","feedlabel":"Community Announcements","date":{{{DateTimeOffset.Now.AddDays(-int.Parse(id)).ToUnixTimeSeconds()}}}},{"title":"Small fixes for the lighthouse","contents":"<p>Lamps stay lit.</p>","feedlabel":"","date":{{{DateTimeOffset.Now.AddDays(-20 - int.Parse(id)).ToUnixTimeSeconds()}}}}]}}""",
            _ => """{"response":{"player_count":12840,"result":1}}"""
        };
        return Task.FromResult(new HttpResponseMessage { Content = new StringContent(json) });
    }
}
sealed class NoHost : IStoreHost
{
    public string ProgramData => ""; public string LocalAppData { get; set; } = ""; public string RoamingAppData => ""; public IReadOnlyList<string> DriveRoots => [];
    public IReadOnlyList<string> RegistrySubKeys(string k) => []; public string? RegistryValue(string k, string n) => null; public void Log(string m) { }
}

/// <summary>A store that downloads as fast as the test says.</summary>
sealed class FakeDownloads(string id) : IGameDownloader
{
    public TaskCompletionSource Done = new(); public Action<DownloadProgress>? Report; public List<string> Log = [];
    public string StoreId => id;
    public async Task RunAsync(DownloadItem item, Action<DownloadProgress> report, CancellationToken stop) { Log.Add("run " + item.Title + " to " + item.Drive); Report = report; Done = new(TaskCreationOptions.RunContinuationsAsynchronously); await Done.Task.WaitAsync(stop); }
    public Task DiscardAsync(DownloadItem item) { Log.Add("discard " + item.Title); return Task.CompletedTask; }
    public Func<Task>? Remover(StoreGame game) => id == "epic" ? () => { Log.Add("remove " + game.Title); return Task.CompletedTask; } : null;
}
sealed class FakeAccount(string id) : IStoreAccount
{
    public List<string> Log = []; public bool SignedIn { get; set; }
    public string StoreId => id; public string SignInPage => ""; public string? CodeFrom(string a, string? t) => null;
    public Task SignInAsync(string code, CancellationToken stop) => Task.CompletedTask; public Task SignOutAsync() { SignedIn = false; return Task.CompletedTask; }
    public Task UpdateListAsync(bool force, CancellationToken stop) { Log.Add("list"); return Task.CompletedTask; }
    public Task BeforePlayAsync(StoreGame g, CancellationToken stop) { Log.Add("before " + g.Title); return Task.CompletedTask; }
    public Task AfterPlayAsync(StoreGame g) { Log.Add("after " + g.Title); return Task.CompletedTask; }
}

public class UiTests
{
    readonly FakeDownloads _steamGet = new("steam"), _epicGet = new("epic");
    readonly FakeAccount _account = new("epic"); bool _accounts = true;
    DownloadQueue Queue() { var q = new DownloadQueue(Path.Combine(_dir, "downloads.json"), [_steamGet, _epicGet], _ => { }); q.Start(); return q; }
    readonly FakeLink _link = new();
    readonly FakeSystem _system = new();
    readonly string _dir = Directory.CreateTempSubdirectory("nightglassui").FullName;

    readonly FakeInstaller _installer = new();
    readonly FakeDesk _desk = new();
    FakeStore _store = null!;
    readonly FakeSteam _steam = new();
    readonly OtherStore _epic = new("epic", "Epic Games", false);
    UpdateFiles Updates => new(Path.Combine(_dir, "shared"), Path.Combine(_dir, "protected"));

    readonly FakeWindows _windows = new(); readonly FakeFeed _feed = new();
    async Task<MainWindow> OpenAsync(int w = 1280, int h = 800, bool empty = false, bool setupDone = true, string? language = "en", string sky = "Midwatch", bool moving = false, bool greet = false, bool behind = false)
    {
        // Invented titles: these are layout samples, not a claim about any real game.
        string[] titles = ["Lanterns of Brine", "Kiln", "The Long Meridian: Definitive Edition", "Saltmarsh Rally", "Paper Leviathan", "Outpost Nine", "Tidewrack", "Gearhollow", "Moth & Marrow", "Quiet Orbit", "Umber Court", "Foxglove Station"];
        var games = titles.Select((t, i) => new StoreGame("steam", i.ToString(), t, new(LaunchKind.Uri, "steam://rungameid/" + i, ProcessRoot: "/g"))
        {
            Playtime = TimeSpan.FromHours(i * 7), LastPlayed = i is > 0 and < 5 ? DateTimeOffset.Now.AddDays(-i) : null, Description = "Sail a sinking archipelago, trade what you salvage and keep the lighthouse lit through the winter.",
            State = i == 3 ? InstallState.Downloading : InstallState.Installed, DownloadProgress = i == 3 ? .42 : null, Achievements = i % 3 == 2 ? null : new(3 + i, 24)
        }).ToArray();
        _store = new FakeStore(empty ? [] : games);
        var lib = new GameLibrary(Path.Combine(_dir, "lib.json"));
        var window = new MainWindow(new(lib, [_store, _epic, new OtherStore("gog", "GOG Galaxy", false), new OtherStore("xbox", "Xbox", false), new OtherStore("ubisoft", "Ubisoft Connect", false), new OtherStore("ea", "EA app", false), new OtherStore("battlenet", "Battle.net", false), new OtherStore("amazon", "Amazon Games", false), new OtherStore("itch", "itch.io", false), new OtherStore("rockstar", "Rockstar Games", false)], new NoHost(), _system, _link, _windows, _desk, new AppPaths(_dir), new AppSettings { ReduceMotion = !moving, SetupDone = setupDone, Language = language, Sky = sky }, Updates, _installer, new(Path.Combine(_dir, "info"), () => true, _steam, _ => { }), Queue(), _accounts ? [_account] : [], new(Path.Combine(_dir, "themes"), _ => { }), _ => { }) { Frames = _feed }, greet: greet || behind, behind: behind);
        window.State.ShareFolders = () => [("Downloads", Path.Combine(_dir, "down")), ("USB stick (E:)", Path.Combine(_dir, "usb"))];
        window.State.Drives = () => [new("C:\\", "Windows (C:)", 212L << 30, 931L << 30), new("D:\\", "SD card (D:)", 340L << 30, 477L << 30)];
        window.Width = w; window.Height = h;
        window.WindowState = WindowState.Normal;
        if (!behind) window.Show();
        await window.State.RefreshAsync();
        Settle();
        return window;
    }
    /// <summary>For pages that load something in the background.</summary>
    static async Task Until(Func<bool> done) { for (var i = 0; i < 100 && !done(); i++) { await Task.Delay(20); Settle(); } Assert.True(done()); }
    static bool Shows(Visual w, string text) => w.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text?.Contains(text) == true);
    static void Settle() { for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); } }
    const Nightglass.Launcher.UI.Nav NUp = Nightglass.Launcher.UI.Nav.Up, NDown = Nightglass.Launcher.UI.Nav.Down, NLeft = Nightglass.Launcher.UI.Nav.Left, NRight = Nightglass.Launcher.UI.Nav.Right, NAccept = Nightglass.Launcher.UI.Nav.Accept, NBack = Nightglass.Launcher.UI.Nav.Back, NPrev = Nightglass.Launcher.UI.Nav.PreviousTab, NNext = Nightglass.Launcher.UI.Nav.NextTab, NDetails = Nightglass.Launcher.UI.Nav.Details, NFavorite = Nightglass.Launcher.UI.Nav.Favorite;
    static void Nav(MainWindow w, params Nav[] keys) { foreach (var k in keys) { w.Navigate(k); Settle(); } }
    static void Shot(Window w, string name)
    {
        if (Environment.GetEnvironmentVariable("NIGHTGLASS_SHOTS") is not { } dir) return;
        Settle(); Directory.CreateDirectory(dir); w.CaptureRenderedFrame()!.Save(Path.Combine(dir, name + ".png"));
    }
    static string? Focused(Visual w) => SpatialFocus.Targets(w).FirstOrDefault(b => b.IsFocused) is { } b ? Avalonia.Automation.AutomationProperties.GetName(b) ?? b.Content as string ?? b.GetVisualDescendants().OfType<TextBlock>().First().Text : null;

    [AvaloniaFact] public async Task Controller_can_browse_and_launch()
    {
        var w = await OpenAsync();
        Assert.Equal("Kiln", Focused(w)); // most recently played comes first
        Shot(w, "home");
        Nav(w, Nightglass.Launcher.UI.Nav.Right, Nightglass.Launcher.UI.Nav.Accept);
        var sent = Assert.IsType<LaunchGameRequest>(_link.Sent.Last());
        Assert.Equal("The Long Meridian: Definitive Edition", sent.Title);
        Assert.IsType<LaunchScreen>(w.Host.Top); Shot(w, "launch");
        _link.Push(new GameStarted(sent.GameKey, sent.Title)); Settle(); Assert.IsType<Frame>(w.Host.Top);
        Nav(w, Nightglass.Launcher.UI.Nav.Right, Nightglass.Launcher.UI.Nav.Accept);
        Assert.Single(_link.Sent); // a second game is refused while one runs
        _link.Push(new GameEnded(sent.GameKey, 7200));
        Assert.Null(w.State.Running);
        Assert.Equal(7200, w.State.S.Library.Games.Single(g => g.Title == sent.Title).Record.TrackedSeconds);
    }

    [AvaloniaFact] public async Task Every_page_is_reachable_and_back_returns_home()
    {
        var w = await OpenAsync();
        Nav(w, Nightglass.Launcher.UI.Nav.NextTab); Shot(w, "library"); Assert.Equal("All games", Focused(w));
        Nav(w, Nightglass.Launcher.UI.Nav.Right); Assert.Contains(Focused(w), new[] { "Surprise me", "Search", "Foxglove Station", "Gearhollow", "Lanterns of Brine", "Kiln" });
        Nav(w, Nightglass.Launcher.UI.Nav.NextTab); Assert.True(Shows(w, "Nothing is downloading")); Assert.Equal("Choose a game", Focused(w)); Shot(w, "downloads-empty");
        Nav(w, Nightglass.Launcher.UI.Nav.NextTab); await Until(() => Shows(w, "Winter update 1")); Shot(w, "news");
        Assert.Contains("Winter update", Focused(w)!); Nav(w, Nightglass.Launcher.UI.Nav.Accept); Assert.True(Shows(w, "• New harbour")); Shot(w, "article"); Nav(w, Nightglass.Launcher.UI.Nav.Back);
        Nav(w, Nightglass.Launcher.UI.Nav.NextTab); Shot(w, "stores"); Assert.NotNull(Focused(w));
        Nav(w, Nightglass.Launcher.UI.Nav.NextTab); Shot(w, "settings"); Assert.Equal("Appearance", Focused(w));
        Nav(w, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Accept); Assert.Equal("Volume", Focused(w));
        Nav(w, Nightglass.Launcher.UI.Nav.Right); Assert.Equal(45, _system.Volume);
        Nav(w, Nightglass.Launcher.UI.Nav.Back); Assert.Equal("Sound and screen", Focused(w)); // first back to the groups, then home
        Nav(w, Nightglass.Launcher.UI.Nav.Back); Assert.Equal("Kiln", Focused(w));
        Nav(w, Nightglass.Launcher.UI.Nav.Down); await Until(() => Shows(w, "12,840") && Shows(w, "Metacritic 84") && Shows(w, "Small fixes")); Shot(w, "game"); Assert.Equal("Play", Focused(w));
        Nav(w, Nightglass.Launcher.UI.Nav.Right, Nightglass.Launcher.UI.Nav.Accept);
        Assert.True(w.State.S.Library.Games.Single(g => g.Title == "Kiln").Record.Favorite);
        Assert.Equal("Remove favourite", Focused(w));
        Nav(w, Nightglass.Launcher.UI.Nav.Right, Nightglass.Launcher.UI.Nav.Accept); Shot(w, "manage"); Assert.Equal("Performance", Focused(w));
        Nav(w, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Accept); Assert.True(w.State.S.Library.Games.Single(g => g.Title == "Kiln").Record.Hidden);
        Nav(w, Nightglass.Launcher.UI.Nav.Accept); Assert.False(w.State.S.Library.Games.Single(g => g.Title == "Kiln").Record.Hidden);
        Nav(w, Nightglass.Launcher.UI.Nav.Back); Assert.Equal("Manage", Focused(w));
        Nav(w, Nightglass.Launcher.UI.Nav.Down); await Task.Delay(100); Shot(w, "game-pictures"); Assert.StartsWith("Picture", Focused(w)); Nav(w, Nightglass.Launcher.UI.Nav.Accept); await Task.Delay(100); Shot(w, "picture"); Nav(w, Nightglass.Launcher.UI.Nav.Right, Nightglass.Launcher.UI.Nav.Back);
        Nav(w, Nightglass.Launcher.UI.Nav.Down); Assert.Contains("Winter update", Focused(w)!); Shot(w, "game-news");
        Nav(w, Nightglass.Launcher.UI.Nav.Back); Assert.Equal("Kiln", Focused(w));
        Nav(w, Nightglass.Launcher.UI.Nav.Right, Nightglass.Launcher.UI.Nav.Right, Nightglass.Launcher.UI.Nav.Right); Shot(w, "home-right"); Nav(w, Nightglass.Launcher.UI.Nav.Back); Assert.Equal("Kiln", Focused(w));
    }

    [AvaloniaFact] public async Task Areas_open_by_holding_a_shoulder_button()
    {
        var w = await OpenAsync();
        Nav(w, Nightglass.Launcher.UI.Nav.Areas); Assert.IsType<AreasScreen>(w.Host.Top); Assert.Equal("Home", Focused(w)); Shot(w, "areas");
        Nav(w, Nightglass.Launcher.UI.Nav.NextTab, Nightglass.Launcher.UI.Nav.Right, Nightglass.Launcher.UI.Nav.Right, Nightglass.Launcher.UI.Nav.Right, Nightglass.Launcher.UI.Nav.Accept); Assert.Equal(Frame.Stores, Assert.IsType<Frame>(w.Host.Top).Page);
    }

    [AvaloniaFact] public async Task Offline_leaves_no_gaps_and_no_errors()
    {
        _steam.Offline = true;
        var w = await OpenAsync();
        Nav(w, Nightglass.Launcher.UI.Nav.Down); await Task.Delay(60); Settle(); Assert.False(Shows(w, "Pictures")); Assert.False(Shows(w, "Playing now")); Shot(w, "game-offline");
        Nav(w, Nightglass.Launcher.UI.Nav.Back, Nightglass.Launcher.UI.Nav.NextTab, Nightglass.Launcher.UI.Nav.NextTab, Nightglass.Launcher.UI.Nav.NextTab); await Until(() => Shows(w, "Connect to the internet first."));
    }

    [AvaloniaFact] public async Task Every_setting_can_be_reached_with_a_stick()
    {
        var w = await OpenAsync();
        Nav(w, Nightglass.Launcher.UI.Nav.PreviousTab);
        for (var group = 0; group < 5; group++)
        {
            while (FocusIndex(w) is var at && at != group) Nav(w, at < group ? Nightglass.Launcher.UI.Nav.Down : Nightglass.Launcher.UI.Nav.Up);
            var name = Focused(w)!;
            Nav(w, Nightglass.Launcher.UI.Nav.Accept); Shot(w, "settings-" + group);
            var all = SpatialFocus.Targets(w).Where(b => !b.Classes.Contains("tab") && !b.Classes.Contains("chosen") && b.TranslatePoint(default, w)!.Value.X > 340 * w.Width / 1280).ToHashSet();
            for (var i = 0; i < 10; i++) Nav(w, Nightglass.Launcher.UI.Nav.Up);
            var seen = new HashSet<Button>();
            for (var i = 0; i < 10; i++) { if (SpatialFocus.Targets(w).FirstOrDefault(b => b.IsFocused) is { } f) seen.Add(f); Nav(w, Nightglass.Launcher.UI.Nav.Down); }
            Assert.NotEmpty(all);
            Assert.True(!all.Except(seen).Any(), $"{name}: not reached " + string.Join(", ", all.Except(seen).Select(b => b.GetVisualDescendants().OfType<TextBlock>().First().Text)));
            Nav(w, Nightglass.Launcher.UI.Nav.Back); Assert.Equal(name, Focused(w));
        }
    }
    static int FocusIndex(MainWindow w) { var f = SpatialFocus.Targets(w).First(b => b.IsFocused); return f.Parent is StackPanel p ? p.Children.IndexOf(f) : -1; }

    [AvaloniaFact] public async Task Setup_walks_through_language_stores_and_ends_on_home()
    {
        _accounts = false;
        var w = await OpenAsync(setupDone: false);
        Assert.IsType<SetupScreen>(w.Host.Top); Shot(w, "setup-1-language"); Assert.Equal("English", Focused(w));
        Nav(w, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Accept); Assert.Equal("es", w.State.S.Settings.Language); Assert.Equal("Español", Focused(w)); Shot(w, "setup-1-spanish");
        Nav(w, Nightglass.Launcher.UI.Nav.Up, Nightglass.Launcher.UI.Nav.Accept, Nightglass.Launcher.UI.Nav.Accept); // English again, and once more to continue
        Shot(w, "setup-2-internet"); Assert.Equal("Continue", Focused(w));
        Nav(w, Nightglass.Launcher.UI.Nav.Up, Nightglass.Launcher.UI.Nav.Up, Nightglass.Launcher.UI.Nav.Up); Nav(w, Nightglass.Launcher.UI.Nav.Down); Nav(w, Nightglass.Launcher.UI.Nav.Accept); Assert.IsType<TextDialog>(w.Host.Top);
        Nav(w, Nightglass.Launcher.UI.Nav.Accept, Nightglass.Launcher.UI.Nav.Menu); Assert.Equal("1", _system.Password); Assert.IsType<SetupScreen>(w.Host.Top);
        _system.Online = true;
        ToContinue(w); Shot(w, "setup-3-look"); Assert.Equal("Midwatch", Focused(w));
        Nav(w, Nightglass.Launcher.UI.Nav.Right, Nightglass.Launcher.UI.Nav.Right, Nightglass.Launcher.UI.Nav.Accept); Assert.Equal("Ember", w.State.S.Settings.Sky); Assert.Equal("Ember", Focused(w)); Shot(w, "setup-3-ember");
        ToContinue(w);
        FocusOn(w, "epic"); Nav(w, Nightglass.Launcher.UI.Nav.Accept); Shot(w, "setup-4-stores");
        _installer.Then = () => _epic.Present = true;
        FocusText(w, "Install 1 store"); Nav(w, Nightglass.Launcher.UI.Nav.Accept);
        await Until(() => Shows(w, "Done. Open each store once")); // the library is read again in the background first
        Assert.Equal(["epic"], _installer.Asked); Shot(w, "setup-4-installed");
        FocusOn(w, "epic"); Nav(w, Nightglass.Launcher.UI.Nav.Accept); // now it opens, to sign in
        Assert.Equal("Epic Games", Assert.IsType<OpenStoreRequest>(_link.Sent.Last()).Name); Assert.IsType<StoreScreen>(w.Host.Top);
        Nav(w, Nightglass.Launcher.UI.Nav.Back); await Until(() => w.Host.Top is SetupScreen); await Until(() => Focused(w)?.Contains("Epic") == true || SpatialFocus.Targets(w).Any(b => b.IsFocused));
        ToContinue(w); Shot(w, "setup-5-button"); Nav(w, Nightglass.Launcher.UI.Nav.Accept); Assert.IsType<LearnButtonRequest>(_link.Sent.Last());
        _link.Push(new ButtonLearned("pad:a", "A")); Assert.False(File.Exists(Path.Combine(_dir, "bindings.json"))); // a game button is refused
        Nav(w, Nightglass.Launcher.UI.Nav.Accept); _link.Push(new ButtonLearned("hid:0B05:1ABE", "Device button")); Settle();
        Assert.Contains("1ABE", File.ReadAllText(Path.Combine(_dir, "bindings.json")));
        ToContinue(w); Shot(w, "setup-6-power"); Nav(w, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Accept); Assert.NotNull(w.State.S.Settings.Profile);
        ToContinue(w); Shot(w, "setup-7-done"); Assert.False(w.State.S.Settings.SetupDone);
        Nav(w, Nightglass.Launcher.UI.Nav.Accept); Assert.True(w.State.S.Settings.SetupDone); Assert.IsType<Frame>(w.Host.Top); Assert.Equal("Kiln", Focused(w));
    }
    [AvaloniaFact] public async Task Signing_in_to_a_store_happens_inside_the_launcher()
    {
        var w = await OpenAsync(empty: true);
        _store.OnList = () => _store.Owned = [.. Enumerable.Range(0, 9).Select(i => new StoreGame("steam", "9" + i, ((string[])["Copper Tide", "Nightjar", "Snowline", "Harrow", "Lark & Lantern", "Deep Orchard", "Velvet Static", "Marrowgate", "Halcyon Rail"])[i], new(LaunchKind.Executable, "steam.exe", "steam://install/9" + i)) { State = InstallState.NotInstalled })];
        Nav(w, Nightglass.Launcher.UI.Nav.PreviousTab, Nightglass.Launcher.UI.Nav.PreviousTab); FocusOn(w, "steam"); Nav(w, Nightglass.Launcher.UI.Nav.Accept);
        var page = Assert.IsType<StoreScreen>(w.Host.Top); Assert.Equal("Steam", Assert.IsType<OpenStoreRequest>(_link.Sent.Last()).Name); Assert.Contains("begin /steam", _desk.Log); Shot(w, "store-opening");
        Assert.True(w.Pointing);
        _desk.Showing = 1; await Until(() => _desk.Area is not null && !Shows(w, "Opening Steam"));
        var area = _desk.Area!.Value; Assert.InRange(area.Y, 50, 90); Assert.InRange(area.Bottom, 700, 780); Assert.InRange(area.Width, 1200, 1280); Shot(w, "store-frame");
        w.PointerTick(true, (1, 0), (0, 0), .05); Assert.True(_desk.Pointer.X > 600);
        w.PointerDown("pad:a"); w.PointerUp("pad:a"); Assert.Equal(["left down", "left up"], _desk.Log.TakeLast(2));
        w.PointerDown("pad:y"); Settle(); Assert.True(w.Keyboard.IsVisible); Assert.False(w.Pointing); Shot(w.Keyboard, "store-keyboard");
        await Until(() => _desk.Area!.Value.Bottom < area.Bottom); // the store makes room for the keys
        Assert.Equal("q", w.Keyboard.Chosen);
        Nav(w, Nightglass.Launcher.UI.Nav.Accept, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Accept, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Left); Assert.Equal("Shift", w.Keyboard.Chosen);
        Nav(w, Nightglass.Launcher.UI.Nav.Accept, Nightglass.Launcher.UI.Nav.Right, Nightglass.Launcher.UI.Nav.Right, Nightglass.Launcher.UI.Nav.Accept, Nightglass.Launcher.UI.Nav.Up, Nightglass.Launcher.UI.Nav.Accept, Nightglass.Launcher.UI.Nav.Accept);
        Assert.Matches("^qa@[A-Z][a-z]$", _desk.Typed); // Shift counts for one letter
        Nav(w, Nightglass.Launcher.UI.Nav.NextTab, Nightglass.Launcher.UI.Nav.Menu); Assert.Equal(["Tab", "Enter"], _desk.Log.TakeLast(2));
        Nav(w, Nightglass.Launcher.UI.Nav.Back); Assert.False(w.Keyboard.IsVisible); Assert.Same(page, w.Host.Top);
        w.PointerDown("pad:b"); await Until(() => w.Host.Top is Frame);
        Assert.Equal(["end True", "start -shutdown", "start -silent"], _desk.Log.TakeLast(3)); // Steam writes its list when it closes
        Assert.Equal(9, w.State.S.Library.Games.Count); Assert.True(Shows(w, "9 games"));
        Nav(w, Nightglass.Launcher.UI.Nav.Back); await Until(() => Focused(w) == "Open the library"); Shot(w, "home-owned"); // Home only shows what can be started
        Nav(w, Nightglass.Launcher.UI.Nav.Accept); Assert.Equal(Frame.Library, ((Frame)w.Host.Top!).Page); SpatialFocus.Targets(w).First(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Copper Tide, Not installed").Focus(); Settle();
        var sent = _link.Sent.Count; Nav(w, Nightglass.Launcher.UI.Nav.Accept); Assert.IsType<GameScreen>(w.Host.Top); Assert.Equal("Install", Focused(w)); Shot(w, "game-install"); Assert.Equal(sent, _link.Sent.Count);
        // Install stays in the launcher: the game goes into the queue and no store opens.
        Nav(w, Nightglass.Launcher.UI.Nav.Accept); Assert.IsType<GameScreen>(w.Host.Top); Assert.Equal(sent, _link.Sent.Count); await Until(() => _steamGet.Log.Contains("run Copper Tide to C:\\"));
    }

    static StoreGame Mine(string store, string id, string title) => new(store, id, title, new(LaunchKind.Uri, store + "://install/" + id)) { State = InstallState.NotInstalled };

    [AvaloniaFact] public async Task Games_download_one_after_another_without_leaving_the_launcher()
    {
        var w = await OpenAsync();
        _store.Owned = [Mine("steam", "91", "Copper Tide"), Mine("steam", "92", "Nightjar"), Mine("steam", "93", "Snowline"), Mine("steam", "94", "Harrow")];
        await w.State.RefreshAsync(); Settle();
        Game G(string t) => w.State.S.Library.Games.Single(g => g.Title == t);
        foreach (var t in new[] { "Copper Tide", "Nightjar", "Snowline", "Harrow" }) w.State.Install(G(t));
        await Until(() => _steamGet.Report is not null);
        _steamGet.Report!(new(.374, 24L << 30, 41.5 * 1048576, TimeSpan.FromMinutes(6.2)));
        Nav(w, Nightglass.Launcher.UI.Nav.NextTab, Nightglass.Launcher.UI.Nav.NextTab); await Until(() => Shows(w, "37%") && Shows(w, "9.0 GB of 24.0 GB, 42 MB each second, 7 min left"));
        Assert.StartsWith("Copper Tide", Focused(w)); Shot(w, "downloads");
        // Y puts another one in front, X pauses.
        Nav(w, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Down); Assert.StartsWith("Snowline", Focused(w));
        Nav(w, Nightglass.Launcher.UI.Nav.Favorite); await Until(() => w.State.S.Downloads.Active?.Title == "Snowline"); Assert.StartsWith("Snowline", Focused(w));
        Assert.Equal(["Snowline", "Copper Tide", "Nightjar", "Harrow"], w.State.S.Downloads.Items.Select(i => i.Title));
        Nav(w, Nightglass.Launcher.UI.Nav.Details); await Until(() => w.State.S.Downloads.Active?.Title == "Copper Tide" && Shows(w, "Paused"));
        // The options of the paused one: resume, order, cancel.
        await Until(() => Focused(w)?.StartsWith("Snowline") == true); Nav(w, Nightglass.Launcher.UI.Nav.Accept); Assert.IsType<DownloadDialog>(w.Host.Top); Assert.Equal("Resume", Focused(w)); Shot(w, "download-options");
        Nav(w, Nightglass.Launcher.UI.Nav.Down); Assert.Equal("Move down", Focused(w)); Nav(w, Nightglass.Launcher.UI.Nav.Accept);
        Assert.Equal(["Nightjar", "Snowline", "Harrow"], w.State.S.Downloads.Items.Where(i => i.State != DownloadState.Running).Select(i => i.Title));
        // The game's page and its cover show the same download.
        w.Host.Push(new GameScreen(w.State, G("Copper Tide"))); _steamGet.Report!(new(.5)); await Until(() => Focused(w)?.StartsWith("Downloading, 50") == true); Shot(w, "game-downloading");
        Nav(w, Nightglass.Launcher.UI.Nav.Back, Nightglass.Launcher.UI.Nav.PreviousTab); Shot(w, "library-downloading");
        Nav(w, Nightglass.Launcher.UI.Nav.Back); Shot(w, "home-downloading");
        // Finished: the next one starts by itself.
        _store.Owned.RemoveAt(0); _steamGet.Done.SetResult(); await Until(() => Shows(w, "Copper Tide is ready to play") && w.State.S.Downloads.Active?.Title == "Nightjar");
        // A failure says what to do about it.
        _steamGet.Done.SetException(new DownloadException(DownloadProblem.NotStarted, "x")); await Until(() => w.State.S.Downloads.Active?.Title == "Harrow");
        w.Host.Push(new DownloadDialog(w.State, w.State.S.Downloads.Items.Single(i => i.Title == "Nightjar"))); Settle();
        Assert.True(Shows(w, "Steam did not take the download")); Assert.True(Shows(w, "Install it with the Steam window")); Shot(w, "download-failed");
    }

    [AvaloniaFact] public async Task A_store_without_its_program_signs_in_once_and_starts_games_itself()
    {
        _system.Online = true;
        var w = await OpenAsync(empty: true);
        _epic.Owned = [Mine("epic", "Ivy", "Ivy Station")];
        await w.State.RefreshAsync(); Settle();
        var game = w.State.S.Library.Games.Single();
        w.State.Install(game); Settle();
        Assert.IsType<StoreScreen>(w.Host.Top); var open = Assert.IsType<OpenStoreRequest>(_link.Sent.Last());
        Assert.EndsWith("Nightglass.SignIn.exe", open.Launch.Target); Assert.Equal("epic", open.Launch.Arguments);
        _account.SignedIn = true; await Until(() => w.Host.Top is Frame && _epicGet.Report is not null); // closes by itself and goes on
        Assert.Contains("list", _account.Log);
        _epic.Owned = []; _epic.Games = [new("epic", "Ivy", "Ivy Station", new(LaunchKind.Executable, "legendary.exe", "launch Ivy", ProcessRoot: "/ivy")) { StoreLaunch = new(LaunchKind.Uri, "com.epicgames.launcher://ivy") }];
        _epicGet.Done.SetResult(); await Until(() => w.State.S.Library.Games.Single().Installed);
        // While a game runs the queue waits, and saves are synchronised around it.
        w.State.S.Downloads.Add(Mine("epic", "Oak", "Oak"), "oak", "C:\\"); await Until(() => w.State.S.Downloads.Active is not null);
        w.State.Play(w.State.S.Library.Games.Single()); await Until(() => _link.Sent.Last() is LaunchGameRequest);
        var play = (LaunchGameRequest)_link.Sent.Last(); Assert.Equal("legendary.exe", play.Launch.Target); Assert.Contains("before Ivy Station", _account.Log);
        await Until(() => w.State.S.Downloads.Active is null); Assert.True(w.State.S.Downloads.Held);
        _link.Push(new GameStarted(play.GameKey, play.Title)); _link.Push(new GameEnded(play.GameKey, 60));
        await Until(() => _account.Log.Contains("after Ivy Station") && w.State.S.Downloads.Active is not null);
        // The user can choose the store's own program, and remove the game.
        w.Host.Push(new ManageDialog(w.State, play.GameKey)); Settle(); Assert.True(Shows(w, "How it starts")); Shot(w, "manage");
        w.State.S.Library.Update(play.GameKey, r => r.ThroughStore = true); w.State.Play(w.State.S.Library.Games.Single()); Settle();
        Assert.Equal("com.epicgames.launcher://ivy", ((LaunchGameRequest)_link.Sent.Last()).Launch.Target);
        _link.Push(new RequestFailed("no")); Settle(); await Until(() => !w.State.S.Downloads.Held);
        Assert.True(Click(w, "Uninstall")); Settle(); Assert.True(Shows(w, "Uninstall Ivy Station?")); Assert.True(Click(w, "Uninstall")); await Until(() => _epicGet.Log.Contains("remove Ivy Station"));
    }
    static bool Click(MainWindow w, string text) { if (SpatialFocus.Targets(w.Host.Top!).FirstOrDefault(b => b.Content as string == text || b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text)) is not { } b) return false; b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle(); return true; }

    [AvaloniaFact] public async Task A_store_page_ends_when_the_store_does_or_the_desktop_opens()
    {
        StoreScreen.Grace = TimeSpan.FromMilliseconds(600);
        var w = await OpenAsync();
        void Open() { w.State.OpenStore(_store); Settle(); Assert.IsType<StoreScreen>(w.Host.Top); }
        Open(); _desk.Showing = 1; await Until(() => _desk.Area is not null); await Task.Delay(350); Settle(); _desk.Showing = 0; await Until(() => w.Host.Top is Frame);
        Open(); _link.Push(new RequestFailed("No such program")); await Until(() => w.Host.Top is Frame);
        Open(); _link.Push(new ModeChanged(OperatingMode.Desktop)); await Until(() => w.Host.Top is Frame); Assert.Equal("end False", _desk.Log.Last()); Assert.False(w.Pointing);
        _link.Push(new ModeChanged(OperatingMode.Gaming));
        // A question that a store asks before a game starts can be answered with the pointer.
        w.State.Play(w.State.S.Library.Games.First(g => g.Title == "Kiln")); Settle(); Assert.False(w.Pointing); _desk.Other = true; Assert.True(w.Pointing);
        _link.Push(new GameEnded(w.State.S.Library.Games.First(g => g.Title == "Kiln").Key, 5)); Assert.False(w.Pointing);
    }

    static void FocusOn(MainWindow w, string tag) { SpatialFocus.Targets(w).First(b => b.Tag as string == tag).Focus(); Settle(); }
    static void FocusText(MainWindow w, string text) { SpatialFocus.Targets(w).First(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text || text.Length > 5 && t.Text?.StartsWith(text) == true)).Focus(); Settle(); }
    /// <summary>Goes down with the stick until Continue has the focus, which proves that it can be reached, and presses it.</summary>
    static void ToContinue(MainWindow w)
    {
        for (var i = 0; i < 14 && Focused(w) != "Continue"; i++) Nav(w, Nightglass.Launcher.UI.Nav.Down);
        for (var i = 0; i < 3 && Focused(w) != "Continue"; i++) Nav(w, Nightglass.Launcher.UI.Nav.Right);
        Assert.Equal("Continue", Focused(w)); Nav(w, Nightglass.Launcher.UI.Nav.Accept);
    }

    [AvaloniaFact] public async Task Setup_continues_where_it_stopped_and_leaves_out_power_on_a_desktop_pc()
    {
        _system.Handheld = false; _system.Online = true;
        var w = await OpenAsync(setupDone: false);
        Nav(w, Nightglass.Launcher.UI.Nav.Accept); Assert.Equal(1, w.State.S.Settings.SetupStep); Shot(w, "setup-2-online");
        var again = new SetupScreen(w.State, 5); w.Host.Push(again); Settle();
        Assert.Contains("Everything is ready", again.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
    }

    [AvaloniaFact] public async Task Updates_page_shows_what_the_service_reports()
    {
        Updates.Status = new(UpdateState.Ready, "0.9.0", "- Better sails", DateTimeOffset.Now);
        var w = await OpenAsync();
        var shown = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("Update ready", shown);
        SpatialFocus.Targets(w).First(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Update ready")).Focus(); Nav(w, Nightglass.Launcher.UI.Nav.Accept); Shot(w, "updates");
        FocusText(w, "Restart and update"); Nav(w, Nightglass.Launcher.UI.Nav.Accept); Assert.Equal(new PowerRequest(PowerAction.Restart), _link.Sent.Last());
        FocusText(w, "Update automatically"); Nav(w, Nightglass.Launcher.UI.Nav.Accept); Assert.False(Updates.Automatic); Nav(w, Nightglass.Launcher.UI.Nav.Accept); Assert.True(Updates.Automatic);
        FocusText(w, "Check now"); Nav(w, Nightglass.Launcher.UI.Nav.Accept); Assert.True(Updates.CheckRequested);
    }

    [AvaloniaTheory, InlineData("es"), InlineData("fr"), InlineData("de"), InlineData("pt")] public async Task Other_languages_fit(string code)
    {
        var w = await OpenAsync(language: code); Shot(w, "home-" + code);
        Nav(w, Nightglass.Launcher.UI.Nav.PreviousTab); Shot(w, "settings-" + code);
        L.Use("en");
    }
    public static TheoryData<string> AllThemes => [.. BuiltInThemes.All.Select(t => t.Id)];
    [AvaloniaTheory, MemberData(nameof(AllThemes))] public async Task Every_theme_draws_every_page(string id)
    {
        var w = await OpenAsync(sky: id); await Begin(w); _steamGet.Report!(new(.42, 7_900_000_000, 31_000_000, TimeSpan.FromMinutes(3))); Settle();
        Shot(w, "theme-" + id); Assert.Equal(id, Sky.Current.Theme.Id);
        w.Host.Push(new ThemesScreen(w.State)); Settle(); Assert.Equal(ThemesScreen.NameOf(Sky.Current.Theme), Focused(w)); Shot(w, "themes-" + id);
        Sky.Use(BuiltInThemes.Colours[0]);
    }
    public static TheoryData<string> ConsoleThemes => [.. BuiltInThemes.Worlds.Concat(BuiltInThemes.Stores).Concat(BuiltInThemes.Consoles).Select(t => t.Id)];
    /// <summary>However a theme arranges the pages: every page, the first game and every setting can be reached with the stick, and B leads back.</summary>
    [AvaloniaTheory, MemberData(nameof(ConsoleThemes))] public async Task Every_arrangement_can_be_used(string id)
    {
        var w = await OpenAsync(sky: id);
        const Nav A = Nightglass.Launcher.UI.Nav.Accept, B = Nightglass.Launcher.UI.Nav.Back, U = Nightglass.Launcher.UI.Nav.Up, D = Nightglass.Launcher.UI.Nav.Down, L = Nightglass.Launcher.UI.Nav.Left, R = Nightglass.Launcher.UI.Nav.Right, Next = Nightglass.Launcher.UI.Nav.NextTab;
        var layout = Sky.Current.Theme.Layout; var frame = (Frame)w.Host.Top!;
        bool Has() => SpatialFocus.Targets(w).Any(b => b.IsFocused);
        Assert.True(Has()); Shot(w, $"console-{id}-1");
        if (layout is Arrangement.Blocks or Arrangement.Orb) { Nav(w, D, D, U, U, A); Shot(w, $"console-{id}-2"); }
        else if (layout == Arrangement.Cross) { Nav(w, D); Shot(w, $"console-{id}-2"); Nav(w, L); Shot(w, $"console-{id}-3"); Nav(w, L, D); Shot(w, $"console-{id}-4"); Nav(w, R, R, R); Shot(w, $"console-{id}-5"); Nav(w, B, U, U, U, U); }
        else { Nav(w, R); Shot(w, $"console-{id}-2"); Nav(w, layout == Arrangement.Blades ? D : L, D); Shot(w, $"console-{id}-3"); if (w.Host.Depth > 1) Nav(w, B); Nav(w, B, U, U); Shot(w, $"console-{id}-4"); Nav(w, B, B); }
        Assert.True(Has());
        w.Navigate(Nightglass.Launcher.UI.Nav.Details); Settle();
        if (w.Host.Top is GameScreen) { Nav(w, B); Assert.IsType<Frame>(w.Host.Top); Assert.True(Has()); }
        Nav(w, B, B);
        var seen = new HashSet<int>();
        for (var i = 0; i < 6; i++) { Nav(w, Next); seen.Add(frame.Page); Assert.True(Has(), $"no focus on page {frame.Page}"); if (frame.Page == Frame.Library) Shot(w, $"console-{id}-library"); if (frame.Page == Frame.Downloads) Shot(w, $"console-{id}-downloads"); }
        Assert.Equal(6, seen.Count); Assert.Equal(Frame.Home, frame.Page);
        frame.Show(Frame.Settings); Settle(); Shot(w, $"console-{id}-settings"); Assert.Equal("Appearance", Focused(w));
        if (layout == Arrangement.Blocks)
        {
            string[] groups = ["Sound and screen", "Connections", "Games", "System", "Appearance"]; foreach (var g in groups) { Nav(w, D); Assert.Equal(g, Focused(w)); } // the ring has no end
            Nav(w, U, U); Assert.Equal("Games", Focused(w)); Nav(w, D, D, D, A); Assert.Equal("Volume", Focused(w)); Shot(w, $"console-{id}-setting"); Nav(w, U); Assert.Equal("Sounds for this theme", Focused(w)); Nav(w, U, U, U); Assert.Equal("Interface sounds", Focused(w)); Nav(w, A); Assert.Equal("Interface sounds", Focused(w)); Assert.False(w.State.S.Settings.Sounds); Nav(w, A, B); Assert.Equal("Sound and screen", Focused(w));
        }
        Nav(w, B, B); Assert.Equal(Frame.Home, frame.Page); Assert.True(Has());
        w.State.Raise(); Settle(); Assert.True(Has()); // a change in the library keeps the focus
        Sky.Use(BuiltInThemes.Colours[0]);
    }
    /// <summary>The same on a wide screen with moving pictures, in a language with long words, and before there is any game.</summary>
    [AvaloniaTheory, MemberData(nameof(ConsoleThemes))] public async Task Every_arrangement_fits_and_moves(string id)
    {
        const Nav A = Nightglass.Launcher.UI.Nav.Accept, D = Nightglass.Launcher.UI.Nav.Down, R = Nightglass.Launcher.UI.Nav.Right;
        var w = await OpenAsync(1920, 1080, language: "de", sky: id, moving: true);
        Nav(w, R, D); for (var i = 0; i < 30; i++) { await Task.Delay(20); Settle(); }
        Shot(w, $"wide-{id}-1"); if (w.Host.Top is not Frame) Nav(w, Nightglass.Launcher.UI.Nav.Back); ((Frame)w.Host.Top!).Show(Frame.Settings); Settle(); Nav(w, D, A, D); for (var i = 0; i < 40; i++) { await Task.Delay(20); Settle(); }
        Shot(w, $"wide-{id}-2"); Assert.Contains(SpatialFocus.Targets(w), b => b.IsFocused);
        w.Hide(); Motion.Still = true;
        w = await OpenAsync(empty: true, sky: id); Shot(w, $"empty-{id}"); Assert.Contains(SpatialFocus.Targets(w), b => b.IsFocused); Nav(w, D, A); Assert.Contains(SpatialFocus.Targets(w), b => b.IsFocused);
        Sky.Use(BuiltInThemes.Colours[0]);
    }
    [AvaloniaFact] public async Task The_logo_takes_off_and_a_button_ends_it()
    {
        var w = await OpenAsync(greet: true, moving: true); Assert.True(w.Greeting);
        await Task.Delay(400); Nav(w, Nightglass.Launcher.UI.Nav.Right); Assert.Equal("Kiln", Focused(w)); // the press does nothing else
        await Until(() => !w.Greeting); Nav(w, Nightglass.Launcher.UI.Nav.Right); Assert.NotEqual("Kiln", Focused(w));
        Assert.InRange(LaunchCurtain.Length, 3, 6);
        foreach (var at in new[] { .4, 1.0, 1.5, 1.8, 2.1, 2.5, 2.9, 4.0 }) { var p = new Window { Width = 1280, Height = 800, Content = new LaunchCurtain { At = at } }; p.Show(); Shot(p, $"greet-{at * 10:00}"); p.Close(); }
        w.Hide(); Motion.Still = true;
        w = await OpenAsync(greet: true); Assert.True(w.Greeting); await Until(() => !w.Greeting); // the finished name, without movement
    }
    public static TheoryData<string> OnlyConsoles => [.. BuiltInThemes.Consoles.Select(t => t.Id)];
    /// <summary>Each console theme starts in its own manner, and LAUNCHR's own themes keep the logo that takes off.</summary>
    [AvaloniaTheory, MemberData(nameof(OnlyConsoles))] public async Task A_console_theme_has_a_start_of_its_own(string id)
    {
        var hushed = 0; Sounds.Hush = () => hushed++;
        var w = await OpenAsync(sky: id, greet: true, moving: true); Assert.True(w.Greeting);
        var curtain = w.GetVisualDescendants().OfType<Curtain>().Single(); Assert.IsNotType<LaunchCurtain>(curtain); Assert.InRange(curtain.Seconds, 2, 10);
        await Task.Delay(400); Nav(w, Nightglass.Launcher.UI.Nav.Right); await Until(() => !w.Greeting); Assert.Equal(1, hushed); Assert.Empty(w.GetVisualDescendants().OfType<Curtain>()); Sounds.Hush = null;
        for (var i = 1; i <= 8; i++) { var part = Curtain.For(Sky.Current.Theme); part.At = curtain.Seconds * i / 8; var p = new Window { Width = 1280, Height = 800, Content = part }; p.Show(); Shot(p, $"start-{id}-{i}"); p.Close(); }
        Assert.All(BuiltInThemes.All.Except(BuiltInThemes.Consoles), t => Assert.IsType<LaunchCurtain>(Curtain.For(t)));
        Sky.Use(BuiltInThemes.Colours[0]);
    }
    public static TheoryData<string> StoreThemes => [.. BuiltInThemes.Stores.Select(t => t.Id)];
    /// <summary>The video store from its door to the film: neon signs, the counter with its receipt, and the recorder.</summary>
    [AvaloniaTheory, MemberData(nameof(StoreThemes))] public async Task The_video_store_works_from_the_door_to_the_film(string id)
    {
        const Nav A = Nightglass.Launcher.UI.Nav.Accept, B = Nightglass.Launcher.UI.Nav.Back;
        var w = await OpenAsync(sky: id, greet: true); await Until(() => w.AtTheDoor); Shot(w, "store-door-" + id);
        Nav(w, Nightglass.Launcher.UI.Nav.Right); await Until(() => !w.AtTheDoor); Assert.Equal("Kiln", Focused(w)); // the press only opened the door
        Shot(w, "store-floor-" + id);
        w.State.Raise(); Settle(); Assert.Equal("Kiln", Focused(w)); Assert.False(w.AtTheDoor);
        Nav(w, Nightglass.Launcher.UI.Nav.Favorite); Assert.True(w.State.S.Library.Games.Single(g => g.Title == "Kiln").Record.Favorite); Shot(w, "store-pick-" + id);
        Nav(w, Nightglass.Launcher.UI.Nav.Details); Assert.IsType<GameScreen>(w.Host.Top); Settle(); Shot(w, "store-counter-" + id);
        Assert.Contains(w.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "RENT IT" || t.Text == "Rent it");
        Nav(w, A); Assert.IsType<LaunchScreen>(w.Host.Top); Shot(w, "store-film-" + id);
        Nav(w, B); Assert.IsType<GameScreen>(w.Host.Top); Nav(w, B); Assert.IsType<Frame>(w.Host.Top);
        Sky.Use(BuiltInThemes.Colours[0]);
    }
    [AvaloniaFact] public async Task The_video_store_moves()
    {
        var w = await OpenAsync(sky: "NoLateFees", greet: true, moving: true); Nav(w, Nightglass.Launcher.UI.Nav.Accept); // after a moment this skips the logo
        for (var i = 0; i < 12 && w.Greeting; i++) { await Task.Delay(200); Settle(); w.Navigate(Nightglass.Launcher.UI.Nav.Right); }
        await Until(() => w.AtTheDoor || !w.Greeting); if (w.AtTheDoor) Nav(w, Nightglass.Launcher.UI.Nav.Accept); await Until(() => !w.AtTheDoor);
        async Task Pass(int ms) { for (var i = 0; i < ms / 20; i++) { await Task.Delay(20); Settle(); } }
        Nav(w, Nightglass.Launcher.UI.Nav.NextTab); await Pass(160); Shot(w, "store-moving-slip"); await Pass(700); Nav(w, Nightglass.Launcher.UI.Nav.Back); await Pass(700);
        Nav(w, Nightglass.Launcher.UI.Nav.Details); await Pass(140); Shot(w, "store-moving-counter"); await Pass(900); Shot(w, "store-moving-counter-2");
        Nav(w, Nightglass.Launcher.UI.Nav.Accept); await Pass(1500); Shot(w, "store-moving-film"); Assert.IsType<LaunchScreen>(w.Host.Top);
        w.Hide(); Motion.Still = true; Sky.Use(BuiltInThemes.Colours[0]);
    }
    [AvaloniaFact] public async Task Choosing_the_video_store_leads_to_its_door_once()
    {
        var w = await OpenAsync(greet: true); await Until(() => !w.Greeting); Assert.False(w.AtTheDoor);
        w.Host.Push(new ThemesScreen(w.State)); Settle(); w.State.UseTheme(BuiltInThemes.Stores[0]); Settle(); Assert.False(w.AtTheDoor); // still among the themes
        Nav(w, Nightglass.Launcher.UI.Nav.Back); await Until(() => w.AtTheDoor); Nav(w, Nightglass.Launcher.UI.Nav.Accept); await Until(() => !w.AtTheDoor); Assert.IsType<Frame>(w.Host.Top);
        w.Host.Push(new ThemesScreen(w.State)); Settle(); Nav(w, Nightglass.Launcher.UI.Nav.Back); Settle(); Assert.False(w.AtTheDoor);
        Sky.Use(BuiltInThemes.Colours[0]);
    }
    [AvaloniaTheory, MemberData(nameof(ConsoleThemes)), InlineData("Midwatch")] public async Task The_battery_is_in_every_theme_and_the_quick_menu(string id)
    {
        foreach (var b in id is "Midwatch" or "Overworld" ? new BatteryInfo?[] { null, new(72, false, TimeSpan.FromMinutes(134)), new(9, false, null), new(55, true, null) } : [null, new(55, true, null)])
        {
            _system.Given = () => b; var w = await OpenAsync(sky: id); var frame = (Frame)w.Host.Top!;
            for (var page = 0; page < 6; page++)
            {
                frame.Show(page); Settle();
                var sign = Assert.Single(w.GetVisualDescendants().OfType<BatterySign>()); Assert.True(sign.IsEffectivelyVisible);
                var at = sign.TranslatePoint(new(sign.Bounds.Width, sign.Bounds.Height), w)!.Value; Assert.InRange(at.X, 100, w.Bounds.Width); Assert.InRange(at.Y, 20, 120);
            }
            if (b is not null) Assert.True(Shows(w, b.Percent + "%"));
            w.Quick.Open(); Settle(); Assert.Single(w.Quick.GetVisualDescendants().OfType<BatterySign>()); Assert.True(Shows(w.Quick, b is null ? "Plugged in" : $"{b.Percent}%"));
            if (id is "Midwatch" or "Overworld") { frame.Show(0); Shot(w, $"battery-{id}-{b?.Percent}"); Shot(w.Quick, $"battery-quick-{id}-{b?.Percent}"); }
            w.Quick.HideOnly(); w.Hide();
        }
        Sky.Use(BuiltInThemes.Colours[0]);
    }
    async Task Begin(MainWindow w)
    {
        _store.Owned = [Mine("steam", "91", "Copper Tide"), Mine("steam", "92", "Nightjar")]; await w.State.RefreshAsync(); Settle();
        w.State.Install(G2(w, "Copper Tide")); await Until(() => _steamGet.Report is not null);
    }
    static long Memory()
    {
        foreach (var l in File.ReadLines("/proc/self/status")) if (l.StartsWith("VmRSS", StringComparison.Ordinal)) return long.Parse(l.Where(char.IsAsciiDigit).ToArray(), System.Globalization.CultureInfo.InvariantCulture) >> 10;
        return 0;
    }
    /// <summary>A device with little memory shares it with Steam and a game: a large library with artwork must not fill it, however often the list changes.</summary>
    [AvaloniaFact] public async Task A_large_library_needs_little_memory()
    {
        if (!OperatingSystem.IsLinux()) return; // the numbers come from Linux
        var w = await OpenAsync(empty: true);
        var art = Path.Combine(_dir, "art"); Directory.CreateDirectory(art); const int games = 500;
        NightScene.Get("a", 600, 900).Save(Path.Combine(art, "c.png")); NightScene.Get("a", 1920, 620).Save(Path.Combine(art, "h.png"));
        for (var i = 0; i < games; i++) { File.Copy(Path.Combine(art, "c.png"), Path.Combine(art, $"c{i}.png")); File.Copy(Path.Combine(art, "h.png"), Path.Combine(art, $"h{i}.png")); }
        var before = Memory(); var seen = new List<string>();
        void Note(string what) => seen.Add($"{what}: {Memory() - before} MB ({GC.GetTotalMemory(false) >> 20} by .NET)");
        _store.Owned = [.. Enumerable.Range(0, games).Select(i => Mine("steam", (1000 + i).ToString(), "Game " + i) with { State = i < 30 ? InstallState.Installed : InstallState.NotInstalled, CoverPath = Path.Combine(art, $"c{i}.png"), BackgroundPath = Path.Combine(art, $"h{i}.png") })];
        await w.State.RefreshAsync(); for (var i = 0; i < 40; i++) { await Task.Delay(50); Settle(); } Note("read");
        var frame = (Frame)w.Host.Top!;
        for (var i = 0; i < 20; i++) { w.State.Raise(); Settle(); await Task.Delay(100); } Note("20 changes on Home");
        for (var i = 0; i < 25; i++) { Nav(w, Nightglass.Launcher.UI.Nav.Right); await Task.Delay(60); } Note("through Home");
        frame.Show(Frame.Library); Settle(); for (var i = 0; i < 10; i++) { w.State.Raise(); Settle(); await Task.Delay(150); } Note("10 changes in the Library");
        Nav(w, Nightglass.Launcher.UI.Nav.Right); for (var i = 0; i < 60; i++) { Nav(w, Nightglass.Launcher.UI.Nav.Down); await Task.Delay(30); } Shot(w, "library-large"); Note("through the Library"); 
        for (var i = 0; i < 30; i++) { w.State.Raise(); Settle(); await Task.Delay(100); } Nav(w, Nightglass.Launcher.UI.Nav.Right); for (var i = 0; i < 60; i++) { Nav(w, Nightglass.Launcher.UI.Nav.Up); await Task.Delay(30); } Note("again");
        var told = string.Join(", ", seen); if (Environment.GetEnvironmentVariable("NIGHTGLASS_SHOTS") is { } dir) File.WriteAllText(Path.Combine(dir, "memory.txt"), told);
        Assert.True(Memory() - before < 800, told);
    }
    /// <summary>Every arrangement: what is not installed stays in the Library, and Home leads there while nothing is.</summary>
    [AvaloniaTheory, MemberData(nameof(AllThemes))] public async Task Home_shows_installed_games_only(string id)
    {
        var w = await OpenAsync(sky: id); await Begin(w); var frame = (Frame)w.Host.Top!; var home = w.GetVisualDescendants().OfType<HomePage>().Single();
        IEnumerable<Game> Shown() => home.GetLogicalDescendants().OfType<Button>().Select(b => b.Tag).OfType<Game>();
        void Inside() { if (home is BlocksHome or OrbHome) Nav(w, Nightglass.Launcher.UI.Nav.Accept); }
        Inside(); Assert.NotEmpty(Shown()); Assert.All(Shown(), g => Assert.True(g.Installed, g.Title)); Assert.DoesNotContain(Shown(), g => g.Title is "Nightjar" or "Copper Tide" or "Saltmarsh Rally");
        frame.Show(Frame.Library); Settle(); Assert.True(Shows(w, "14 games"));
        w.Hide(); w = await OpenAsync(empty: true, sky: id); _store.Owned = [Mine("steam", "92", "Nightjar")]; await w.State.RefreshAsync(); Settle();
        frame = (Frame)w.Host.Top!; home = w.GetVisualDescendants().OfType<HomePage>().Single(); Inside(); Assert.Empty(Shown());
        Assert.True(Shows(home, "Open the library")); Shot(w, "nothing-" + id); Assert.True(Click(w, "Open the library")); Assert.Equal(Frame.Library, frame.Page);
        Sky.Use(BuiltInThemes.Colours[0]);
    }
    static Game G2(MainWindow w, string title) => w.State.S.Library.Games.First(g => g.Title == title);

    [AvaloniaFact] public async Task A_theme_is_made_shared_and_imported()
    {
        var w = await OpenAsync(); void Go(params Nav[] k) => Nav(w, k); const Nav A = Nightglass.Launcher.UI.Nav.Accept, B = Nightglass.Launcher.UI.Nav.Back, X = Nightglass.Launcher.UI.Nav.Details, R = Nightglass.Launcher.UI.Nav.Right;
        w.Host.Push(new ThemesScreen(w.State)); Settle();
        FocusText(w, "Make your own"); Go(A); Assert.IsType<ThemeEditor>(w.Host.Top); Shot(w, "editor");
        FocusText(w, "Chosen things"); Go(A); Assert.IsType<ColourDialog>(w.Host.Top); Go(R, R, R); Shot(w, "colour"); Assert.NotEqual("#8FEBD2", Sky.Current.Theme.Accent); Go(B);
        var accent = Sky.Current.Theme.Accent;
        FocusText(w, "Background drawing"); Go(A); FocusText(w, "Great arcs"); Go(A); Assert.Equal(Scene.Blades, Sky.Current.Theme.Scene); Assert.Contains("Background drawing", SpatialFocus.Targets(w).First(b => b.IsFocused).GetVisualDescendants().OfType<TextBlock>().First().Text);
        FocusText(w, "Round corners"); Go(R, R); Assert.True(Sky.Current.Theme.Corners > 1);
        Directory.CreateDirectory(Path.Combine(_dir, "down")); NightScene.Get("x", 320, 200).Save(Path.Combine(_dir, "down", "Hill.png"));
        FocusText(w, "Own picture"); Go(A); FocusText(w, "Hill.png"); Go(A); Assert.NotNull(Sky.Current.Picture); Shot(w, "editor-picture");
        FocusText(w, "Layout"); Go(A); Shot(w, "editor-layout"); FocusText(w, "Cross of categories"); Go(A); Assert.Equal(Arrangement.Cross, Sky.Current.Theme.Layout);
        Go(B); FocusText(w, "Go on with it"); Go(A); // nothing is lost by accident
        FocusText(w, "Save"); Go(A); var name = Assert.IsType<TextDialog>(w.Host.Top); foreach (var c in "Low Sun") name.OnPhysicalKey(Avalonia.Input.Key.None, c.ToString()); name.OnPhysicalKey(Avalonia.Input.Key.Enter, null); Settle(); Settle();
        Assert.IsType<ThemesScreen>(w.Host.Top); var mine = Assert.Single(w.State.S.Themes.List()); Assert.Equal((mine.Id, "Low Sun", accent), (w.State.S.Settings.Sky, mine.Name, mine.Accent)); Assert.Equal("Low Sun", Focused(w)); Shot(w, "themes-own");
        Go(X); FocusText(w, "Share as a file"); Go(A); FocusText(w, "USB stick"); Go(A); Assert.True(File.Exists(Path.Combine(_dir, "usb", "Low Sun.launchrtheme")));
        Go(X); FocusText(w, "Delete"); Go(A); FocusText(w, "Delete"); Go(A); Assert.Empty(w.State.S.Themes.List()); Assert.Equal("Midwatch", Sky.Current.Theme.Id);
        FocusText(w, "Import a theme"); Go(A); Shot(w, "import"); FocusText(w, "Low Sun"); Go(A); Assert.Equal(("Low Sun", Arrangement.Cross), (Sky.Current.Theme.Name, Sky.Current.Theme.Layout)); Assert.Equal("Low Sun", Focused(w));
        File.WriteAllText(Path.Combine(_dir, "usb", "Bad.launchrtheme"), "x"); FocusText(w, "Import a theme"); Go(A); FocusText(w, "Bad, USB"); Go(A); Assert.Single(w.State.S.Themes.List());
        FocusText(w, "Make your own"); Go(A); FocusText(w, "Games on Home"); Go(A); Assert.Equal(TileShape.Square, Sky.Current.Theme.Tiles); Go(B); FocusText(w, "Do not save"); Go(A); Assert.Equal(TileShape.Tall, Sky.Current.Theme.Tiles); // the one from before
        Go(B); Assert.IsType<Frame>(w.Host.Top); Assert.Single(w.GetVisualDescendants().OfType<CrossHome>()); Shot(w, "own-layout"); Sky.Use(BuiltInThemes.Colours[0]);
    }

    [AvaloniaFact] public async Task A_download_shows_a_bar_with_what_it_does()
    {
        var w = await OpenAsync(); await Begin(w); await Until(() => Shows(w, "…")); Shot(w, "home-preparing"); // beside the clock, as Home has no cover for it yet
        w.Host.Push(new GameScreen(w.State, G2(w, "Copper Tide"))); Settle(); Assert.True(Shows(w, "Preparing the download"));
        _steamGet.Report!(new(.42, 7_900_000_000, 31_000_000, TimeSpan.FromMinutes(3))); Settle();
        var panel = w.GetVisualDescendants().OfType<ProgressPanel>().Single(p => p.IsEffectivelyVisible); Assert.True(Shows(panel, "Downloading")); Assert.True(Shows(panel, "42%")); Assert.True(Shows(panel, "3.1 GB of 7.4 GB, 30 MB each second, 3 min left"));
        Assert.Equal(.42, panel.GetVisualDescendants().OfType<LoadingBar>().Single().Share); Shot(w, "home-downloading");
        Shot(w, "game-progress");
        _steamGet.Report!(new(1, 7_900_000_000, Phase: DownloadPhase.Installing, Installed: .6)); Settle(); Assert.True(Shows(w, "Installing, 60%")); w.Host.Pop(); Settle(); Assert.True(Shows(w, "60%")); Shot(w, "home-installing");
        _steamGet.Done.SetResult(); await Until(() => !w.GetVisualDescendants().OfType<ProgressPanel>().Any(p => p.IsEffectivelyVisible));
    }

    [AvaloniaFact] public async Task The_overlay_measures_the_game_in_front()
    {
        Overlay.File = Path.Combine(_dir, "MangoHud.conf");
        var w = await OpenAsync(); void Go(params Nav[] k) => Nav(w, k); const Nav A = Nightglass.Launcher.UI.Nav.Accept;
        const Nav D = Nightglass.Launcher.UI.Nav.Down;
        Go(Nightglass.Launcher.UI.Nav.PreviousTab, D, D, D, A); Shot(w, "settings-games");
        FocusText(w, "Performance overlay"); Go(A); Assert.IsType<OverlayScreen>(w.Host.Top); Shot(w, "overlay-off"); Assert.False(Shows(w, "My MangoHud.conf"));
        FocusText(w, "Show the overlay"); Go(A); var hud = w.Performance!; await Until(() => Shows(hud, "VRAM")); Assert.True(Shows(hud, "–")); // nothing has been counted yet
        FocusText(w, "Set of items"); Go(A); FocusText(w, "Everything"); Go(A); await Until(() => Shows(hud, "4210")); Assert.Equal("Set of items", Focused(w));
        _feed.Sense(new() { CpuCelsius = 71, CpuWatts = 48.2, GpuCelsius = 66, GpuWatts = 131, GpuFanRpm = 1510, Driver = true }); Settle(); hud.Draw(); await Until(() => Shows(hud, "71") && Shows(hud, "131"));
        FocusText(w, "Layout"); Go(A); Assert.True(w.State.S.Settings.OverlayHorizontal); hud.Draw(); Shot(hud, "hud-wide"); Assert.True(Shows(hud, "4210")); Go(A); Assert.False(w.State.S.Settings.OverlayHorizontal);
        FocusText(w, "Processor clock"); Go(A); hud.Draw(); Settle(); Assert.False(Shows(hud, "4210")); Assert.Equal("Processor clock", Focused(w)); Shot(w, "overlay-items"); Go(A);
        FocusText(w, "Place"); Go(A); FocusText(w, "Bottom right"); Go(A); Assert.Equal(HudPlace.BottomRight, w.State.S.Settings.OverlayPlace); Shot(w, "overlay-on");
        _feed.Sense(new() { GpuCelsius = 66 }); Settle(); hud.Draw(); FocusText(w, "Processor temperature"); Go(A); Shot(w, "overlay-driver"); Assert.Null(_installer.Driver); FocusText(w, "Install"); Go(A); Assert.Equal("installed", _installer.Driver);
        _windows.Front = 4120; await Until(() => _feed.Watched == 4120);
        _feed.Send(99, 50, 50); Settle(); Assert.True(Shows(hud, "–")); // another program's frames
        _feed.Send(4120, [.. Enumerable.Range(0, 400).Select(i => i % 90 == 0 ? 21 : 8.33 + Math.Sin(i / 7.0) * .8)]); Settle(); Assert.False(Shows(hud, "–")); Assert.True(Shows(hud, "0.1%"));
        _windows.Front = Environment.ProcessId; hud.Draw(); Settle(); Assert.False(Shows(hud, "–")); // the quick menu over a game
        for (var level = 1; level <= 4; level++) { w.State.S.Settings.OverlayItems = [.. HudConfig.Preset(level).Items]; w.State.S.Settings.OverlayHorizontal = level == 2; hud.Draw(); Shot(hud, "hud-" + level); }
        File.WriteAllText(Overlay.File, "gpu_text=RTX\ncpu_stats=0\ngpu_color=ff8800\nfont_size=30"); w.State.S.Settings.OverlayLevel = 5; hud.Draw(); Settle(); Assert.True(Shows(hud, "RTX")); Assert.False(Shows(hud, "CPU")); Shot(hud, "hud-5");
        w.State.S.Settings.ShowPerformanceOverlay = false; w.State.Raise(); Settle(); Assert.Null(w.Performance); Assert.False(_feed.Open);
    }

    [AvaloniaFact] public async Task Console_themes_have_music_and_take_own_sounds()
    {
        const Nav A = Nightglass.Launcher.UI.Nav.Accept;
        var w = await OpenAsync(sky: "PS4"); w.Activate(); Tune? Heard() => MenuMusic.Wish?.Tune; await Until(() => Heard() == Tune.Tide);
        w.State.UseTheme(BuiltInThemes.Colours[0]); await Until(() => Heard() is null); w.State.UseTheme(BuiltInThemes.Consoles.First(t => t.Id == "XboxFirst")); await Until(() => Heard() == Tune.Reactor); w.State.UseTheme(BuiltInThemes.Consoles.First(t => t.Id == "XboxSeries")); await Until(() => Heard() is null);
        var frame = (Frame)w.Host.Top!; w.State.SettingsGroup = 1; w.State.UseTheme(BuiltInThemes.Consoles.First(t => t.Id == "PS4")); Settle(); ((Frame)w.Host.Top!).Show(Frame.Settings); Settle();
        FocusText(w, "Menu music"); Nav(w, Nightglass.Launcher.UI.Nav.Left); await Until(() => MenuMusic.Wish is { Loud: .65 }); Nav(w, A); await Until(() => MenuMusic.Wish is null); Assert.True(Shows(w, "Off")); Nav(w, A); await Until(() => Heard() == Tune.Tide); Shot(w, "settings-sound");
        FocusText(w, "Music for this theme"); Nav(w, A); Shot(w, "music-choice"); FocusText(w, "Depths (PS2)"); Nav(w, A); await Until(() => Heard() == Tune.Depths); Assert.True(Shows(w, "Depths (PS2)"));
        var down = Directory.CreateDirectory(Path.Combine(_dir, "down", "My pack")).FullName; foreach (var f in new[] { "cursor.wav", "music.mp3" }) File.WriteAllText(Path.Combine(down, f), "x");
        FocusText(w, "Sounds for this theme"); Nav(w, A); FocusText(w, "Import My pack"); Nav(w, A); await Until(() => MenuMusic.Wish?.File is not null && Sounds.Pack is not null); Assert.True(Shows(w, "My pack")); Shot(w, "settings-sound-own");
        FocusText(w, "Sounds for this theme"); Nav(w, A); FocusText(w, "LAUNCHR"); Nav(w, A); await Until(() => Sounds.Pack is null);
        w.State.OnMessage(new GameStarted("x", "X")); await Until(() => MenuMusic.Wish is null); // never over a game
        Sky.Use(BuiltInThemes.Colours[0]);
    }

    [Fact] public void Every_text_is_translated()
    {
        var root = AppContext.BaseDirectory; while (!Directory.Exists(Path.Combine(root, "src"))) root = Path.GetDirectoryName(root)!;
        var used = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("obj") && (f.Contains("Launcher") || f.Contains("SignIn")))
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), "(?<![A-Za-z])T\\(\"((?:[^\"\\\\]|\\\\.)*)\"")).Select(m => m.Groups[1].Value.Replace("\\\"", "\"")).Concat(BuiltInThemes.All.Select(s => s.Name)).Distinct().ToList();
        Assert.True(used.Count > 150);
        if (Environment.GetEnvironmentVariable("NIGHTGLASS_TEXTS") is { } list) File.WriteAllLines(list, used);
        Assert.Empty(used.Except(L.Translations.Keys));
        Assert.Empty(L.Translations.Keys.Except(used)); // nothing left over
        foreach (var (english, row) in L.Translations)
            foreach (var other in row)
            {
                Assert.False(string.IsNullOrWhiteSpace(other), english);
                static IEnumerable<string> Marks(string s) => System.Text.RegularExpressions.Regex.Matches(s, @"\{\d(:[^}]*)?\}").Select(m => m.Value).Order();
                Assert.True(Marks(english).SequenceEqual(Marks(other)), $"{english} / {other}");
            }
    }

    static void Click(Window from, string text) { from.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && (b.Content as string == text || b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text))).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle(); }
    [AvaloniaFact] public async Task Quick_menu_sets_the_device()
    {
        _system.Legion = true; var w = await OpenAsync(); var s = w.State.S.Settings;
        _link.Push(new ActionTriggered(SystemAction.QuickMenu)); Settle(); await Task.Delay(50); Settle();
        Assert.True(w.Quick is { IsVisible: true, Main: false }); Assert.True(Shows(w.Quick, "Frame limit")); Shot(w.Quick, "quick");
        Nav(w, NRight, NRight); Assert.Equal((true, 2), (s.ShowPerformanceOverlay, s.OverlayLevel)); Nav(w, NLeft, NLeft, NLeft); Assert.False(s.ShowPerformanceOverlay);
        var modes = w.Quick.GetVisualDescendants().OfType<Button>().Select(b => Avalonia.Automation.AutomationProperties.GetName(b)).Where(n => n?.Contains(" W") == true); Assert.Equal(["Quiet, 8 W", "Balanced, 16 W, Chosen", "Performance, 25 W"], modes);
        var full = w.Quick.GetVisualDescendants().OfType<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Performance, 25 W");
        full.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); await Task.Delay(50); Settle();
        Assert.Equal((PerformanceProfile.Performance, PerformanceProfile.Performance), (_system.ActiveProfile, s.Profile)); Assert.Equal("Performance, 25 W, Chosen", Avalonia.Automation.AutomationProperties.GetName(full));
        Nav(w, NPrev); Assert.True(Shows(w.Quick, "Volume")); Shot(w.Quick, "quick-settings");
        Nav(w, NRight); Assert.Equal(45, _system.Volume); Nav(w, NDown, NLeft); Assert.Equal(55, _system.Brightness);
        Click(w.Quick, "Bluetooth"); Shot(w.Quick, "quick-bluetooth"); Click(w.Quick, "Headset"); Shot(w.Quick, "quick-device");
        Nav(w, NDown, NAccept); Assert.Single(_system.Paired);
        _link.Push(new ActionTriggered(SystemAction.MainMenu)); Settle(); Assert.True(w.Quick is { IsVisible: true, Main: true }); // from one straight to the other
        _link.Push(new ActionTriggered(SystemAction.MainMenu)); Settle(); Assert.False(w.Quick.IsVisible);
    }

    [AvaloniaFact] public async Task Quick_menu_has_a_page_behind_every_sign()
    {
        _system.Online = true; var w = await OpenAsync(); w.State.Tell("Kiln is ready to play"); _system.Media = new("Long Way Home", "The Harbours", "Spotify", true);
        w.Quick.Toggle(); Settle();
        string[] pages = ["Notifications", "Friends", "Quick settings", "Performance", "Music", "Help", "Extras"]; string[] has = ["Kiln is ready to play", "Connect Discord", "Brightness", "Enable HDR", "Long Way Home", "Change buttons", "Updates"];
        Nav(w, NNext, NNext, NNext, NNext); // round to the first one
        for (var i = 0; i < pages.Length; i++, Nav(w, NNext)) { Assert.True(Shows(w.Quick, pages[i])); Assert.True(Shows(w.Quick, has[i]), has[i]); Shot(w.Quick, "quick-page-" + i); }
        Nav(w, NNext); Click(w.Quick, "Connect Discord"); Assert.True(Shows(w.Quick, "Connect Discord?")); Shot(w.Quick, "quick-discord"); Nav(w, NDown, NAccept); Assert.False(_installer.Discord);
        Click(w.Quick, "Connect Discord"); Nav(w, NAccept); Settle(); Assert.True(_installer.Discord);
        // From the rail: down shows the next page, right goes into it, left comes back.
        Nav(w, NLeft, NDown); Assert.True(Shows(w.Quick, "Volume")); Nav(w, NRight, NRight); Assert.Equal(45, _system.Volume);
    }

    [AvaloniaFact] public async Task Graphics_settings_reach_the_driver_and_say_what_is_missing()
    {
        var w = await OpenAsync(); w.Quick.Toggle(); Settle(); Assert.True(Shows(w.Quick, "did not answer"));
        Assert.DoesNotContain(SpatialFocus.Targets(w.Quick), b => b is SwitchRow); w.Quick.CloseMenu(); Settle(); // nothing to press where nothing would happen
        _system.Graphics = new() { Driver = true, FrameLimit = 0, LeastLimit = 15, MostLimit = 1000, Tearing = Nightglass.Core.Device.Tearing.GameDecides, Hdr = false };
        w.Quick.Toggle(); Settle(); Assert.True(Shows(w.Quick, "The screen cannot do this")); Shot(w.Quick, "quick-driver");
        Click(w.Quick, "Disable frame limit"); Assert.Equal(60, _system.Graphics!.FrameLimit); Assert.True(Shows(w.Quick, "60 FPS"));
        Click(w.Quick, "Enable HDR"); Assert.True(_system.Graphics.Hdr); Click(w.Quick, "Allow tearing"); Shot(w.Quick, "quick-tearing"); Nav(w, NDown, NDown, NAccept); Assert.Equal(Nightglass.Core.Device.Tearing.Never, _system.Graphics.Tearing);
        var slider = w.Quick.GetVisualDescendants().OfType<ValueRow>().First(r => r.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Frame limit")); slider.Focus(); Nav(w, NLeft); await Until(() => _system.Graphics.FrameLimit == 55); // 15 to 120, the most this screen shows
        Click(w.Quick, "Basic view"); Assert.False(Shows(w.Quick, "Frame limit")); Click(w.Quick, "Advanced view"); Assert.True(Shows(w.Quick, "Frame limit"));
    }

    [AvaloniaFact] public async Task A_running_game_can_have_its_own_power_profile()
    {
        _system.Legion = true; var w = await OpenAsync(); _system.LookAtPower(); var g = w.State.S.Library.Games.First(x => x.Title == "Kiln"); _link.Push(new GameStarted(g.Key, g.Title)); Settle();
        w.Quick.Toggle(); Settle(); await Task.Delay(50); Settle(); Click(w.Quick, "Own power profile for this game"); Assert.Equal("Balanced", g.Record.PerformanceProfile);
        w.Quick.GetVisualDescendants().OfType<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Performance, 25 W").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); await Until(() => g.Record.PerformanceProfile == "Performance");
        Assert.Null(w.State.S.Settings.Profile); _link.Push(new GameEnded(g.Key, 60)); Settle(); Assert.Equal(PerformanceProfile.Balanced, _system.ActiveProfile); // back to what was before
    }

    [AvaloniaFact] public async Task Main_menu_leads_out_of_any_game()
    {
        _system.Legion = true; var w = await OpenAsync(); var win = (FakeWindows)w.State.S.Windows;
        void Open() { _link.Push(new ActionTriggered(SystemAction.MainMenu)); Settle(); }
        var g = w.State.S.Library.Games.First(x => x.Title == "Kiln"); _link.Push(new GameStarted(g.Key, g.Title)); Open(); Assert.Equal("Resume game", Focused(w.Quick)); Shot(w.Quick, "menu-game");
        Nav(w, NDown, NDown, NDown, NDown, NDown, NAccept); Shot(w.Quick, "menu-exit"); Nav(w, NAccept); Assert.Equal(new StopGameRequest(false), _link.Sent.Last()); Assert.False(w.Quick.IsVisible);
        _link.Push(new GameEnded(g.Key, 1)); Open(); Assert.Equal("Home", Focused(w.Quick)); Open();
        (win.Window, win.Title) = (77, "Started elsewhere"); Open(); Assert.Equal("Resume game", Focused(w.Quick)); Assert.False(Shows(w.Quick, "View game details")); // not from LAUNCHR
        Nav(w, NDown, NDown, NDown, NDown, NAccept, NDown, NAccept); Assert.Equal([((nint)77, true)], win.Closed);
        // What is looked up during the game ends in the game again.
        Open(); Nav(w, NDown, NAccept); Assert.IsType<ButtonsScreen>(w.Host.Top); (win.Window, win.Game, win.Activated) = (0, 77, 0); Nav(w, NBack); Assert.Equal(77, win.Activated);
    }

    [AvaloniaFact] public async Task A_slider_follows_the_finger_and_does_not_mute()
    {
        var w = await OpenAsync(); _link.Push(new ActionTriggered(SystemAction.QuickMenu)); Settle(); await Task.Delay(50); Nav(w, NPrev);
        var row = w.Quick.GetVisualDescendants().OfType<ValueRow>().First(r => r.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Volume"));
        var slide = row.GetVisualDescendants().OfType<Panel>().First(p => p.Height == 24); Point At(double x) => slide.TranslatePoint(new(12 + (slide.Bounds.Width - 24) * x, 12), w.Quick)!.Value;
        w.Quick.MouseDown(At(.2), Avalonia.Input.MouseButton.Left); Assert.Equal(20, _system.Volume); w.Quick.MouseMove(At(.8), Avalonia.Input.RawInputModifiers.LeftMouseButton); Assert.Equal(80, _system.Volume);
        w.Quick.MouseUp(At(.8), Avalonia.Input.MouseButton.Left); Settle(); Assert.Equal((80, false), (_system.Volume, _system.Muted)); Shot(w.Quick, "quick-slider");
        w.Quick.MouseMove(At(.1)); Assert.Equal(80, _system.Volume);
    }

    [AvaloniaFact] public async Task Media_shows_the_pictures_folder()
    {
        var root = Path.Combine(_dir, "pictures"); Directory.CreateDirectory(Path.Combine(root, "Trip")); MediaScreen.Root = root;
        for (var i = 0; i < 5; i++) NightScene.Get("p" + i, 640, 400).Save(Path.Combine(root, $"Picture {i}.png")); File.WriteAllText(Path.Combine(root, "broken.jpg"), "x"); File.WriteAllText(Path.Combine(root, "notes.txt"), "x"); File.WriteAllText(Path.Combine(root, "clip.mp4"), "x");
        var w = await OpenAsync(); w.Quick.Toggle(main: true); Settle(); Click(w.Quick, "Media"); var m = Assert.IsType<MediaScreen>(w.Host.Top);
        await Until(() => m.GetVisualDescendants().OfType<Image>().Count() >= 5); Shot(w, "media"); Assert.False(Shows(w, "notes.txt")); Assert.True(Shows(w, "broken.jpg"));
        Click(w, "Picture 2.png"); await Until(() => w.Host.Top is ViewerScreen v && v.GetVisualDescendants().OfType<Image>().Any()); Shot(w, "viewer"); Nav(w, NRight, NBack); Assert.Same(m, w.Host.Top);
        Click(w, "clip.mp4"); Assert.IsType<StoreScreen>(w.Host.Top); Assert.Equal(Path.Combine(root, "clip.mp4"), _link.Sent.OfType<OpenStoreRequest>().Last().Launch.Target);
    }

    [AvaloniaFact] public async Task Storage_browses_copies_renames_and_deletes()
    {
        var c = Path.Combine(_dir, "c"); foreach (var f in new[] { "Games", "Users", "Windows" }) Directory.CreateDirectory(Path.Combine(c, f)); File.WriteAllText(Path.Combine(c, "save.dat"), "1234"); File.WriteAllText(Path.Combine(c, "Games", "save.dat"), "old");
        StorageScreen.Places = () => [new("Documents", Path.Combine(c, "Users"), "file"), new("Windows (C:)", c, "hard-drive", 212L << 30, 931L << 30), new("USB stick (E:)", Path.Combine(_dir, "usb"), "hard-drive", 20L << 30, 32L << 30, false)];
        var w = await OpenAsync(); w.Quick.Toggle(main: true); Settle(); Click(w.Quick, "Storage"); var s = Assert.IsType<StorageScreen>(w.Host.Top); await Until(() => Shows(w, "USB stick")); Shot(w, "storage");
        Click(w, "Windows (C:)"); await Until(() => Shows(w, "save.dat")); Assert.Equal("Games", Focused(w)); Shot(w, "storage-drive");
        void To(string name) { s.GetVisualDescendants().OfType<Button>().First(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == name)).Focus(Avalonia.Input.NavigationMethod.Directional); Settle(); }
        To("save.dat"); Nav(w, NDetails); Shot(w, "storage-options"); Click(w, "Copy"); Assert.True(Shows(w, "ready to be copied"));
        To("Games"); Nav(w, NAccept); await Until(() => File.Exists(Path.Combine(c, "Games", "save.dat")) && !Shows(w, "Users")); Nav(w, NFavorite); Click(w, "Paste save.dat"); await Until(() => Shows(w, "save (2).dat")); Assert.Equal(("old", "1234"), (File.ReadAllText(Path.Combine(c, "Games", "save.dat")), File.ReadAllText(Path.Combine(c, "Games", "save (2).dat"))));
        await Until(() => Focused(w) == "save (2).dat"); Nav(w, NDetails); Click(w, "Delete"); Assert.True(Shows(w, "Recycle Bin")); Shot(w, "storage-delete"); Nav(w, NAccept); await Until(() => _system.Binned.Count == 1); Assert.EndsWith("save (2).dat", _system.Binned[0]);
        Nav(w, NBack); await Until(() => Shows(w, "Users")); await Until(() => Focused(w) == "Games"); Nav(w, NBack); await Until(() => Shows(w, "USB stick")); Nav(w, NBack); Assert.IsType<Frame>(w.Host.Top);
    }

    [AvaloniaFact] public async Task Storage_opens_straight_from_media()
    {
        var root = Path.Combine(_dir, "pictures"); Directory.CreateDirectory(root); MediaScreen.Root = root; StorageScreen.Places = () => [new("USB stick", root, "hard-drive", 20L << 30, 32L << 30)];
        for (var i = 0; i < 13; i++) NightScene.Get("p" + i, 48 + i * 30, 48).Save(Path.Combine(root, $"Picture {i}.png"));
        var w = await OpenAsync(); w.Quick.Toggle(main: true); Settle(); Click(w.Quick, "Media"); var m = Assert.IsType<MediaScreen>(w.Host.Top); await Until(() => m.GetVisualDescendants().OfType<Image>().Count() >= 5);
        w.Quick.Toggle(main: true); Settle(); Click(w.Quick, "Storage"); Assert.IsType<StorageScreen>(w.Host.Top); await Until(() => Shows(w, "USB stick")); Shot(w, "storage-from-media"); Assert.Equal("USB stick", Focused(w));
        w.Quick.Toggle(main: true); Settle(); Click(w.Quick, "Home"); Assert.IsType<Frame>(w.Host.Top); Shot(w, "home-from-storage");
    }

    [AvaloniaFact] public async Task Discord_opens_inside_the_launcher_when_it_is_there()
    {
        var w = await OpenAsync(); ((NoHost)w.State.S.StoreHost).LocalAppData = _dir; var folder = Path.Combine(_dir, "Discord"); Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "Update.exe"), "");
        w.Quick.Toggle(main: true); Settle(); Click(w.Quick, "Friends & Chat"); Assert.IsType<StoreScreen>(w.Host.Top); var l = _link.Sent.OfType<OpenStoreRequest>().Last(); Assert.Equal(("Discord", "--processStart Discord.exe", folder), (l.Name, l.Launch.Arguments, l.Launch.ProcessRoot)); Shot(w, "discord");
        Nav(w, NBack); await Until(() => w.Host.Top is Frame);
    }

    [AvaloniaFact] public async Task Achievements_and_guides_open_inside_the_launcher()
    {
        _system.Online = true; var w = await OpenAsync(); var g = w.State.S.Library.Games.First(x => x.Title == "Kiln"); _link.Push(new GameStarted(g.Key, g.Title)); w.Quick.Toggle(main: true); Settle(); Click(w.Quick, "Guides");
        Assert.Equal("page https://steamcommunity.com/app/1/guides/", _link.Sent.OfType<OpenStoreRequest>().Last().Launch.Arguments); Nav(w, NBack); await Until(() => w.Host.Top is Frame);
        w.Host.Push(new AchievementsScreen(w.State, "Kiln", [new("First Firing", "Finish a pot", null, DateTimeOffset.FromUnixTimeSeconds(1700000000), true), new("Glaze", "Mix all colours", null, null, false)])); Settle(); Shot(w, "achievements"); Assert.True(Shows(w, "1 of 2"));
    }

    [AvaloniaFact] public async Task The_buttons_of_the_device_can_be_given_a_task()
    {
        _system.Legion = true; var w = await OpenAsync(); w.Host.Push(new ButtonsScreen(w.State)); Settle(); Shot(w, "buttons");
        string[] Rows() => [.. w.Host.Top!.GetVisualDescendants().OfType<ValueRow>().Take(6).Select(r => string.Join(": ", r.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)))];
        Assert.Equal(["Legion L: Open main menu", "Legion L, hold: Switch between Gaming and Desktop Mode", "Legion R: Open quick menu", "Legion R, hold: Nothing", "Y1: Key F13", "Y2: Key F14"], Rows());
        Nav(w, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Accept); Settle(); Shot(w, "buttons-y1");
        w.Host.Top!.GetVisualDescendants().OfType<Button>().First(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Take a screenshot")).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        Assert.Equal("Y1: Take a screenshot", Rows()[4]); Assert.Contains(Nightglass.Core.Input.BindingSet.Load(w.State.S.Paths.Bindings).Bindings, b => b is { Action: SystemAction.Screenshot, Buttons: ["pad:y1"] }); Assert.IsType<ReloadBindingsRequest>(_link.Sent.Last());
    }

    [AvaloniaFact] public async Task Main_menu_leads_to_pages_switches_mode_and_closes_games()
    {
        var w = await OpenAsync();
        _link.Push(new GameStarted("kiln", "Kiln"));
        _link.Push(new ActionTriggered(SystemAction.MainMenu)); Settle();
        Assert.True(w.Quick is { IsVisible: true, Main: true }); Assert.Equal("Resume game", Focused(w.Quick));
        Nav(w, NDown, NDown, NDown, NDown, NDown, NAccept, NAccept);
        Assert.Equal(new StopGameRequest(false), _link.Sent.Last()); Assert.False(w.Quick.IsVisible);
        _link.Push(new ModeChanged(OperatingMode.Desktop)); Assert.False(w.IsVisible);
        _link.Push(new ActionTriggered(SystemAction.QuickMenu)); Settle(); Assert.True(w.Quick.IsVisible); // also on the desktop
        _link.Push(new ActionTriggered(SystemAction.QuickMenu));
        _link.Push(new ActionTriggered(SystemAction.MainMenu)); Settle(); Click(w.Quick, "Downloads"); Assert.Equal(new SwitchModeRequest(OperatingMode.Gaming), _link.Sent.Last());
        _link.Push(new ModeChanged(OperatingMode.Gaming)); Assert.True(w.IsVisible); Assert.Equal(Frame.Downloads, ((Frame)w.Host.Top!).Page); // from the desktop too
        _link.Push(new GameEnded("kiln", 1)); _link.Push(new ActionTriggered(SystemAction.MainMenu)); Settle(); Shot(w.Quick, "menu"); Click(w.Quick, "Power"); Click(w.Quick, "Switch to Desktop Mode"); Assert.Equal(new SwitchModeRequest(OperatingMode.Desktop), _link.Sent.Last());
        _link.Push(new ActionTriggered(SystemAction.MainMenu)); Settle(); Click(w.Quick, "Power"); Click(w.Quick, "Shut down"); Assert.Equal(new PowerRequest(PowerAction.ShutDown), _link.Sent.Last()); Assert.False(w.Quick.IsVisible);
        _link.Push(new GameStarted("kiln", "Kiln"));
        _link.Push(new ActionTriggered(SystemAction.PowerMenu)); Settle(); Shot(w.Quick, "power");
        Nav(w, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Accept, Nightglass.Launcher.UI.Nav.Accept);
        Assert.Equal(new PowerRequest(PowerAction.Restart), _link.Sent.Last());
    }

    [AvaloniaFact] public async Task Wifi_password_can_be_typed_with_a_controller()
    {
        var w = await OpenAsync(empty: true); Shot(w, "empty");
        w.Host.Push(new WifiScreen(w.State)); Settle(); Shot(w, "wifi");
        Nav(w, Nightglass.Launcher.UI.Nav.Down, Nightglass.Launcher.UI.Nav.Accept); Shot(w, "keyboard");
        Nav(w, Nightglass.Launcher.UI.Nav.Accept, Nightglass.Launcher.UI.Nav.Right, Nightglass.Launcher.UI.Nav.Accept, Nightglass.Launcher.UI.Nav.Menu);
        Assert.Equal("12", _system.Password);
    }

    /// <summary>LAUNCHR starts again while a game runs: no animation, no sound and no window until the game has ended.</summary>
    [AvaloniaFact] public async Task Starting_again_behind_a_game_shows_nothing()
    {
        var played = new List<Nightglass.Core.Music.Cue>(); Sounds.Output = played.Add;
        var w = await OpenAsync(behind: true); w.KeepsWatch = false; _desk.Other = true;
        _link.Push(new GameStarted("steam:1", "Kiln")); _link.Push(new ModeChanged(OperatingMode.Gaming)); Settle();
        for (var i = 0; i < 5; i++) { w.StepBack(); Settle(); }
        Assert.False(w.IsVisible); Assert.Empty(played); Assert.False(w.Greeting);
        w.Quick.Toggle(main: true); Settle(); Assert.True(Shows(w.Quick, "Kiln")); w.Quick.HideOnly(); // the menus work all the same
        _desk.Other = false; _link.Push(new GameEnded("steam:1", 60)); Settle();
        Assert.True(w.IsVisible); Assert.False(w.Greeting); Assert.DoesNotContain(Nightglass.Core.Music.Cue.Start, played); Assert.Equal(false, _windows.Resting);
        Sounds.Output = null;
    }
    [AvaloniaFact] public async Task Launcher_steps_back_for_a_game_and_returns_without_a_greeting()
    {
        var w = await OpenAsync(greet: true); w.KeepsWatch = false; await Task.Delay(1500); await Until(() => !w.Greeting); var played = new List<Nightglass.Core.Music.Cue>(); Sounds.Output = played.Add;
        _desk.Other = true; for (var i = 0; i < 4; i++) w.StepBack(); Assert.True(w.IsVisible); // a store's window is no reason
        _link.Push(new GameStarted("steam:1", "Kiln")); Settle(); w.StepBack(); Assert.True(w.IsVisible); w.StepBack(); Assert.False(w.IsVisible); Assert.Equal(true, _windows.Resting);
        // The first program of the game ends and the real one is on the screen: LAUNCHR keeps away.
        _windows.ScreenTaken = true; _link.Push(new GameEnded("steam:1", 8)); Settle(); for (var i = 0; i < 5; i++) w.StepBack(); Assert.False(w.IsVisible);
        _windows.ScreenTaken = _desk.Other = false; for (var i = 0; i < 3; i++) w.StepBack(); Settle();
        Assert.True(w.IsVisible); Assert.False(w.Greeting); Assert.DoesNotContain(Nightglass.Core.Music.Cue.Start, played); Assert.Equal(false, _windows.Resting);
        _link.Push(new ModeChanged(OperatingMode.Desktop)); Settle(); Assert.False(w.IsVisible); for (var i = 0; i < 5; i++) w.StepBack(); Assert.False(w.IsVisible);
        _link.Push(new ModeChanged(OperatingMode.Gaming)); Settle(); Assert.True(w.IsVisible); Assert.False(w.Greeting);
        Sounds.Output = null;
    }
    [AvaloniaFact] public async Task Extra_apps_of_Windows_go_and_come_back()
    {
        var w = await OpenAsync(); w.Host.Push(new ExtrasScreen(w.State)); Settle(); Shot(w, "extras"); Assert.True(Shows(w, "Microsoft Teams, News, Copilot"));
        Nav(w, Nightglass.Launcher.UI.Nav.Accept); Shot(w, "extras-ask"); Assert.NotEmpty(_installer.Extras.Installed); Assert.IsType<ConfirmDialog>(w.Host.Top); Nav(w, Nightglass.Launcher.UI.Nav.Accept); Settle();
        Assert.Empty(_installer.Extras.Installed); Shot(w, "extras-gone"); Assert.True(Shows(w, "Open the Store"));
        w.GetVisualDescendants().OfType<ValueRow>().First(r => r.IsEffectivelyVisible && r.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "News")).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle(); Assert.IsType<StoreScreen>(w.Host.Top);
    }
    [AvaloniaFact] public async Task A_report_is_saved_to_Downloads()
    {
        var w = await OpenAsync(); w.Host.Push(new SystemInfoScreen(w.State)); await Until(() => Shows(w, "Test device")); Shot(w, "system-info");
        w.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Save a report")).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle();
        Assert.Equal(Path.Combine(_dir, "down"), _system.Report); Assert.True(Shows(w, "LAUNCHR report.zip"));
    }
    /// <summary>Movement goes in step with the window's pictures, and a timer takes over while that window is hidden.</summary>
    [AvaloniaFact] public async Task Movement_follows_the_screen()
    {
        var w = new Window { Width = 200, Height = 100 }; w.Show(); Ticker.Stage = w; var n = 0; var t = new Ticker(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(5) }; t.Tick += (_, _) => n++;
        try
        {
            t.Start(); for (var i = 0; i < 10; i++) { await Task.Delay(6); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); } Assert.InRange(n, 4, 24);
            w.Hide(); n = 0; await Task.Delay(300); Assert.InRange(n, 5, 80);
            t.Stop(); n = 0; w.Show(); await Task.Delay(40); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Assert.Equal(0, n);
        }
        finally { Ticker.Stage = null; t.Stop(); w.Close(); }
    }

    [AvaloniaFact] public async Task Desktop_pc_shows_no_dead_controls_and_fits_4k()
    {
        _system.Handheld = false;
        var w = await OpenAsync(3840, 2160); Shot(w, "home-4k");
        w.Quick.Toggle(); Settle(); Nav(w, NPrev); Shot(w.Quick, "quick-pc");
        var text = w.Quick.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.DoesNotContain("Brightness", text); Assert.DoesNotContain("Bluetooth", text); Assert.Contains("Volume", text);
    }

    [AvaloniaFact] public async Task Learned_button_is_saved()
    {
        var w = await OpenAsync();
        w.Host.Push(new ButtonsScreen(w.State)); Settle(); Shot(w, "buttons");
        Nav(w, Nightglass.Launcher.UI.Nav.Accept, Nightglass.Launcher.UI.Nav.Accept);
        Assert.IsType<LearnButtonRequest>(_link.Sent.Last());
        _link.Push(new ButtonLearned("hid:0B05:1ABE:FF31:0076:5AA6", "Device button")); Settle();
        Assert.Contains("5AA6", File.ReadAllText(Path.Combine(_dir, "bindings.json"))); Assert.IsType<ReloadBindingsRequest>(_link.Sent.Last());
    }

    [Fact] public void Held_direction_repeats_after_a_pause()
    {
        var seen = new List<Nav>(); var r = new NavRepeater(seen.Add); var t = DateTimeOffset.UnixEpoch;
        for (var ms = 0; ms <= 600; ms += 10) r.Tick(0.9, 0, t.AddMilliseconds(ms));
        Assert.Equal(4, seen.Count); // at 0, 380, 480 and 580 ms with 10 ms ticks
        r.Reset(); seen.Clear();
        r.Press("pad:rb"); r.Tick(0, 0, t); Assert.Empty(seen); r.Release("pad:rb"); Assert.Equal([Nightglass.Launcher.UI.Nav.NextTab], seen);
        r.Press("pad:rb"); r.Tick(0, 0, t); r.Tick(0, 0, t.AddMilliseconds(450)); r.Release("pad:rb"); Assert.Equal([Nightglass.Launcher.UI.Nav.NextTab, Nightglass.Launcher.UI.Nav.Areas], seen);
        r.Tick(0.5, 0, t.AddMilliseconds(610)); r.Tick(0, 0, t.AddMilliseconds(620)); r.Press("pad:a");
        Assert.Equal(Nightglass.Launcher.UI.Nav.Accept, seen.Last());
    }
}
