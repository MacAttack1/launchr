using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vela.Contracts;
using Vela.Core.Device;
using Vela.Core.Infrastructure;
using Vela.Core.Library;
using Vela.Core.Performance;
using Vela.Launcher.UI;
using Vela.Launcher.UI.Controls;
using Vela.Launcher.UI.Screens;
using Vela.UI.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]
namespace Vela.UI.Tests;

public static class TestApp { public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<VelaApp>().UseSkia().UseHeadless(new() { UseHeadlessDrawing = false }); }

sealed class FakeSystem : ISystemControls
{
    public bool Handheld = true;
    public BatteryInfo? Battery => Handheld ? new(72, false, TimeSpan.FromMinutes(155)) : null;
    public int? Volume { get; set; } = 40;
    public bool Muted { get; set; }
    int _b = 60; public int? Brightness { get => Handheld ? _b : null; set => _b = value ?? 0; }
    public DisplayModeInfo? CurrentDisplayMode { get; private set; } = new(1920, 1080, 120);
    public IReadOnlyList<DisplayModeInfo> DisplayModes => [new(1920, 1080, 120), new(1920, 1080, 60), new(1280, 720, 60)];
    public bool SetDisplayMode(DisplayModeInfo m) { CurrentDisplayMode = m; return true; }
    public Task<bool?> GetRadioAsync(RadioKind k) => Task.FromResult<bool?>(Handheld ? true : null);
    public Task<bool> SetRadioAsync(RadioKind k, bool on) => Task.FromResult(true);
    public Task<IReadOnlyList<WifiNetwork>> ScanWifiAsync() => Task.FromResult<IReadOnlyList<WifiNetwork>>([new("Harbour", 4, true, false), new("Cafe", 2, false, false)]);
    public string? Password; public Task<string?> ConnectWifiAsync(string n, string? p) { Password = p; return Task.FromResult<string?>(null); }
    public Task<IReadOnlyList<BluetoothDevice>> FindBluetoothAsync() => Task.FromResult<IReadOnlyList<BluetoothDevice>>([]);
    public Task<string?> PairBluetoothAsync(string id) => Task.FromResult<string?>(null);
    public PerformanceProfile? ActiveProfile { get; private set; }
    public bool ApplyProfile(PerformanceProfile p) { ActiveProfile = p; return true; }
    public bool RestoreOriginalPower() { ActiveProfile = null; return true; }
    public PerformanceSample Sample() => new(23, 81, 7.4, 16);
    public Task<string> CaptureScreenAsync() => Task.FromResult("/x/Capture.png");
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
sealed class FakeWindows : IWindowPlatform { public void AllowNextForeground() { } public void Activate(nint w) { } public nint Foreground => 0; public void MakeClickThrough(nint w) { } }
sealed class FakeStore(params StoreGame[] games) : IStoreProvider
{
    public string Id => "steam"; public string DisplayName => "Steam"; public bool IsPresent(IStoreHost h) => true;
    public IEnumerable<StoreGame> FindInstalledGames(IStoreHost h) => games; public LaunchSpec? OpenClient(IStoreHost h) => new(LaunchKind.Uri, "steam://open");
}
sealed class NoHost : IStoreHost
{
    public string ProgramData => ""; public string LocalAppData => ""; public string RoamingAppData => ""; public IReadOnlyList<string> DriveRoots => [];
    public IReadOnlyList<string> RegistrySubKeys(string k) => []; public string? RegistryValue(string k, string n) => null; public void Log(string m) { }
}

public class UiTests
{
    readonly FakeLink _link = new();
    readonly FakeSystem _system = new();
    readonly string _dir = Directory.CreateTempSubdirectory("velaui").FullName;

    async Task<MainWindow> OpenAsync(int w = 1280, int h = 800, bool empty = false)
    {
        // Invented titles: these are layout samples, not a claim about any real game.
        string[] titles = ["Lanterns of Brine", "Kiln", "The Long Meridian: Definitive Edition", "Saltmarsh Rally", "Paper Leviathan", "Outpost Nine", "Tidewrack", "Gearhollow", "Moth & Marrow", "Quiet Orbit", "Umber Court", "Foxglove Station"];
        var games = titles.Select((t, i) => new StoreGame("steam", i.ToString(), t, new(LaunchKind.Uri, "steam://rungameid/" + i, ProcessRoot: "/g"))
        {
            Playtime = TimeSpan.FromHours(i * 7), LastPlayed = i is > 0 and < 5 ? DateTimeOffset.Now.AddDays(-i) : null, Description = "Sail a sinking archipelago, trade what you salvage and keep the lighthouse lit through the winter.",
            State = i == 3 ? InstallState.Downloading : InstallState.Installed, DownloadProgress = i == 3 ? .42 : null
        }).ToArray();
        var lib = new GameLibrary(Path.Combine(_dir, "lib.json"));
        var window = new MainWindow(new(lib, [new FakeStore(empty ? [] : games)], new NoHost(), _system, _link, new FakeWindows(), new VelaPaths(_dir), new VelaSettings { ReduceMotion = true }, _ => { }));
        window.Width = w; window.Height = h;
        window.WindowState = WindowState.Normal;
        window.Show();
        await window.State.RefreshAsync();
        Settle();
        return window;
    }
    static void Settle() { for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); } }
    static void Nav(MainWindow w, params Nav[] keys) { foreach (var k in keys) { w.Navigate(k); Settle(); } }
    static void Shot(Window w, string name)
    {
        if (Environment.GetEnvironmentVariable("VELA_SHOTS") is not { } dir) return;
        Settle(); Directory.CreateDirectory(dir); w.CaptureRenderedFrame()!.Save(Path.Combine(dir, name + ".png"));
    }
    static string? Focused(Visual w) => SpatialFocus.Targets(w).FirstOrDefault(b => b.IsFocused) is { } b ? Avalonia.Automation.AutomationProperties.GetName(b) ?? b.Content as string ?? b.GetVisualDescendants().OfType<TextBlock>().First().Text : null;

    [AvaloniaFact] public async Task Controller_can_browse_and_launch()
    {
        var w = await OpenAsync();
        Assert.Equal("Kiln", Focused(w)); // most recently played comes first
        Shot(w, "home");
        Nav(w, Vela.Launcher.UI.Nav.Right, Vela.Launcher.UI.Nav.Accept);
        var sent = Assert.IsType<LaunchGameRequest>(_link.Sent.Last());
        Assert.Equal("The Long Meridian: Definitive Edition", sent.Title);
        _link.Push(new GameStarted(sent.GameKey, sent.Title));
        Nav(w, Vela.Launcher.UI.Nav.Right, Vela.Launcher.UI.Nav.Accept);
        Assert.Single(_link.Sent); // a second game is refused while one runs
        _link.Push(new GameEnded(sent.GameKey, 7200));
        Assert.Null(w.State.Running);
        Assert.Equal(7200, w.State.S.Library.Games.Single(g => g.Title == sent.Title).Record.TrackedSeconds);
    }

    [AvaloniaFact] public async Task Every_page_is_reachable_and_back_returns_home()
    {
        var w = await OpenAsync();
        Nav(w, Vela.Launcher.UI.Nav.NextTab); Shot(w, "library"); Assert.NotNull(Focused(w));
        Nav(w, Vela.Launcher.UI.Nav.NextTab); Shot(w, "settings"); Assert.Equal("Volume", Focused(w));
        Nav(w, Vela.Launcher.UI.Nav.Right); Assert.Equal(45, _system.Volume);
        Nav(w, Vela.Launcher.UI.Nav.Back); Assert.Equal("Kiln", Focused(w));
        Nav(w, Vela.Launcher.UI.Nav.Details); Shot(w, "game"); Assert.Equal("Play", Focused(w));
        Nav(w, Vela.Launcher.UI.Nav.Down, Vela.Launcher.UI.Nav.Accept);
        Assert.True(w.State.S.Library.Games.Single(g => g.Title == "Kiln").Record.Favorite);
        Assert.Equal("Favourite", Focused(w));
        Nav(w, Vela.Launcher.UI.Nav.Back); Assert.Equal("Kiln", Focused(w));
    }

    [AvaloniaFact] public async Task Settings_rows_can_all_be_reached_with_a_stick()
    {
        var w = await OpenAsync();
        Nav(w, Vela.Launcher.UI.Nav.PreviousTab);
        var all = SpatialFocus.Targets(w).Where(b => !b.Classes.Contains("tab")).ToHashSet();
        var seen = new HashSet<Button>();
        void Sweep(Nav way = Vela.Launcher.UI.Nav.Down) { for (var i = 0; i < 12; i++) { if (SpatialFocus.Targets(w).FirstOrDefault(b => b.IsFocused) is { } f) seen.Add(f); Nav(w, way); } }
        Sweep();
        for (var i = 0; i < 20 && Focused(w) != "Reduce motion"; i++) Nav(w, Vela.Launcher.UI.Nav.Up);
        Nav(w, Vela.Launcher.UI.Nav.Right); // a toggle row lets Right move across
        Sweep(); // down to the end of the right column, then back up through all of it
        Sweep(Vela.Launcher.UI.Nav.Up);
        Assert.Empty(all.Except(seen).Select(b => b.GetVisualDescendants().OfType<TextBlock>().First().Text));
    }

    [AvaloniaFact] public async Task Quick_menu_switches_mode_and_closes_games()
    {
        var w = await OpenAsync();
        _link.Push(new GameStarted("kiln", "Kiln"));
        _link.Push(new ActionTriggered(SystemAction.QuickMenu)); Settle();
        Assert.True(w.Quick.IsVisible); Assert.Equal("Return to game", Focused(w.Quick)); Shot(w.Quick, "quick");
        Nav(w, Vela.Launcher.UI.Nav.Down, Vela.Launcher.UI.Nav.Accept, Vela.Launcher.UI.Nav.Accept);
        Assert.Equal(new StopGameRequest(false), _link.Sent.Last()); Assert.False(w.Quick.IsVisible);
        _link.Push(new ModeChanged(OperatingMode.Desktop)); Assert.False(w.IsVisible);
        _link.Push(new ActionTriggered(SystemAction.QuickMenu)); Settle(); Assert.True(w.Quick.IsVisible); // also on the desktop
        _link.Push(new ActionTriggered(SystemAction.QuickMenu));
        _link.Push(new ModeChanged(OperatingMode.Gaming)); Assert.True(w.IsVisible);
        _link.Push(new ActionTriggered(SystemAction.PowerMenu)); Settle(); Shot(w.Quick, "power");
        Nav(w, Vela.Launcher.UI.Nav.Down, Vela.Launcher.UI.Nav.Accept, Vela.Launcher.UI.Nav.Accept);
        Assert.Equal(new PowerRequest(PowerAction.Restart), _link.Sent.Last());
    }

    [AvaloniaFact] public async Task Wifi_password_can_be_typed_with_a_controller()
    {
        var w = await OpenAsync(empty: true); Shot(w, "empty");
        w.Host.Push(new WifiScreen(w.State)); Settle();
        Nav(w, Vela.Launcher.UI.Nav.Down, Vela.Launcher.UI.Nav.Accept); Shot(w, "keyboard");
        Nav(w, Vela.Launcher.UI.Nav.Accept, Vela.Launcher.UI.Nav.Right, Vela.Launcher.UI.Nav.Accept, Vela.Launcher.UI.Nav.Menu);
        Assert.Equal("12", _system.Password);
    }

    [AvaloniaFact] public async Task Desktop_pc_shows_no_dead_controls_and_fits_4k()
    {
        _system.Handheld = false;
        var w = await OpenAsync(3840, 2160); Shot(w, "home-4k");
        w.Quick.Toggle(); Settle();
        var text = w.Quick.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.DoesNotContain("Brightness", text); Assert.DoesNotContain("Bluetooth", text); Assert.Contains("Volume", text);
    }

    [AvaloniaFact] public async Task Learned_button_is_saved()
    {
        var w = await OpenAsync();
        w.Host.Push(new ButtonsScreen(w.State)); Settle(); Shot(w, "buttons");
        Nav(w, Vela.Launcher.UI.Nav.Accept, Vela.Launcher.UI.Nav.Accept);
        Assert.IsType<LearnButtonRequest>(_link.Sent.Last());
        _link.Push(new ButtonLearned("hid:0B05:1ABE:FF31:0076:5AA6", "Device button")); Settle();
        Assert.Contains("5AA6", File.ReadAllText(Path.Combine(_dir, "bindings.json"))); Assert.IsType<ReloadBindingsRequest>(_link.Sent.Last());
    }

    [Fact] public void Held_direction_repeats_after_a_pause()
    {
        var seen = new List<Nav>(); var r = new NavRepeater(seen.Add); var t = DateTimeOffset.UnixEpoch;
        for (var ms = 0; ms <= 600; ms += 10) r.Tick(0.9, 0, t.AddMilliseconds(ms));
        Assert.Equal(4, seen.Count); // at 0, 380, 480 and 580 ms with 10 ms ticks
        r.Tick(0.5, 0, t.AddMilliseconds(610)); r.Tick(0, 0, t.AddMilliseconds(620)); r.Press("pad:a");
        Assert.Equal(Vela.Launcher.UI.Nav.Accept, seen.Last());
    }
}
