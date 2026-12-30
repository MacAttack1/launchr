using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Contracts;
using Nightglass.Core.Music;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Library;
using Nightglass.Core.Updates;
using Nightglass.Launcher.UI.Controls;
using Nightglass.Launcher.UI.Screens;
namespace Nightglass.Launcher.UI;

public sealed class MainWindow : Window
{
    readonly LauncherState _state;
    readonly ScreenHost _host;
    Frame _frame;
    readonly QuickMenuWindow _quick;
    readonly Backdrop _backdrop;
    PerformanceWindow? _performance;
    /// <summary>The performance overlay, while it is on.</summary>
    public PerformanceWindow? Performance => _performance;

    /// <param name="thrifty">True when drawing has no GPU.</param>
    /// <param name="greet">False to begin without the logo.</param>
    public MainWindow(LauncherServices services, bool thrifty = false, bool greet = true)
    {
        Motion.Thrifty = thrifty;
        _state = new(services);
        Title = Product.Name;
        SystemDecorations = SystemDecorations.None; WindowState = WindowState.FullScreen; ShowInTaskbar = false; CanResize = false;
        Motion.Still = services.Settings.ReduceMotion;
        Classes.Set("still", Motion.Still);
        L.Use(services.Settings.Language);
        Sky.Use(services.Themes.Find(services.Settings.Sky) ?? Core.Themes.BuiltInThemes.Colours[0]);
        _backdrop = new();
        _state.BackdropWanted += (g, v) => _backdrop.Show(g, _state.Art, v);
        _host = new(services.Settings.InterfaceScale);
        _frame = NewFrame();
        _quick = new(_state);
        _host.Push(_frame);
        if (!services.Settings.SetupDone) _host.Push(new SetupScreen(_state, services.Settings.SetupStep));
        // Pages opened from Home, such as Wi-Fi, need a calm background.
        _host.Changed += () => { if (_host.Top is not StoreScreen && _keys is { IsVisible: true }) _keys.Shut(); };
        _host.Changed += () => { if (_host.Top is { IsDialog: false } and not (Frame or SetupScreen or GameScreen or LaunchScreen or ArticleScreen or StoreScreen)) _state.ShowBehind(null, View.Calm); };
        Opened += (_, _) => SayUpdated();
        _keys = new(_state); _ring = new(_state);
        _state.StoreWanted += OpenStore;
        StoreKeyboard.StayInactive(this, () => _host.Top is StoreScreen { Ending: false });
        _state.BringForward = BringForward;
        _keys.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) KeyboardMoved(); };
        _quick.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) _state.MayRaise = !_quick.IsVisible; };
        _watch.Tick += (_, _) => Watch();
        _look.Tick += (_, _) => { if (IsActive && _state.Mode == OperatingMode.Gaming && _state.Running is null && _host.Top is Frame or GameScreen) _ = _state.RefreshQuietlyAsync(); };
        Opened += (_, _) => _look.Start();
        Sounds.On = services.Settings.Sounds;
        Sounds.Use(_state.Packs.FolderOf(Sky.Current.Theme)); Sky.Changed += () => Sounds.Use(_state.Packs.FolderOf(Sky.Current.Theme));
        Opened += (_, _) => Sounds.Play(Core.Music.Cue.Start);
        // Music follows what is in front. A short wait, because one window goes before the next one comes.
        _hear.Tick += (_, _) => { _hear.Stop(); Hear(); };
        void Listen() { _hear.Stop(); _hear.Start(); }
        Activated += (_, _) => { Listen(); _backdrop.Wake(); }; Deactivated += (_, _) => Listen(); Opened += (_, _) => Listen();
        PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) Listen(); };
        _quick.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty || e.Property == IsActiveProperty) Listen(); };
        _state.Changed += () => Dispatcher.UIThread.Post(Listen); _host.Changed += Listen; Sky.Changed += Listen;
        _state.Launching += g => { Sounds.Play(Cue.Open); _host.Push(new LaunchScreen(_state, g)); StartWatch(g); };
        _state.Relabelled += () => { var page = _frame.Page; _frame = NewFrame(page); _host.ReplaceBottom(_frame); };
        Content = new Panel { Children = { _backdrop, _host } };
        if (greet) Opened += (_, _) => Greet();
        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        services.Session.Received += m => Dispatcher.UIThread.Post(() => OnMessage(m));
        _state.Changed += () => Dispatcher.UIThread.Post(UpdateOverlay);
        Closing += (_, e) => { if (e.CloseReason == WindowCloseReason.WindowClosing) e.Cancel = true; }; // Alt+F4 must not remove the shell
    }

    readonly DispatcherTimer _hear = new() { Interval = TimeSpan.FromMilliseconds(180) };
    /// <summary>The menus have music while they are in front, and never over a game, a store or the desktop.</summary>
    void Hear()
    {
        if (MenuMusic.Left is { TotalMilliseconds: > 0 } wait && MenuMusic.Wish is null) { DispatcherTimer.RunOnce(Hear, wait + TimeSpan.FromMilliseconds(50)); return; }
        MenuMusic.Want(_state.Mode == OperatingMode.Gaming && !_state.Busy && IsVisible && (IsActive || _quick.IsActive) && _host.Top is not (StoreScreen or LaunchScreen) ? _state.Music.Wish(Sky.Current.Theme) : null);
        if (_state.Busy || !IsVisible || _state.Mode != OperatingMode.Gaming) Sounds.Hush?.Invoke();
    }

    Frame NewFrame(int page = 0) => new(_state, page);
    public LauncherState State => _state;
    public ScreenHost Host => _host;
    public QuickMenuWindow Quick => _quick;

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (_host.Top is TextDialog t && t.OnPhysicalKey(e.Key, e.KeySymbol)) { e.Handled = true; return; }
        if (ScreenHost.FromKey(e.Key) is { } nav) { Navigate(nav); e.Handled = true; }
    }

    /// <summary>Controller input. Goes to whichever LAUNCHR window is in front, and nowhere while a game is.</summary>
    public void Navigate(Nav nav)
    {
        _backdrop.Wake();
        if (_curtain is { } c) { c.Skip(); return; } // the first press only ends the greeting
        if (_quick.IsVisible) _quick.Host.Navigate(nav);
        else if (_keys.IsVisible) _keys.Navigate(nav);
        else if (nav == Nav.Menu && _host.Top is not TextDialog) _quick.Toggle();
        else if (nav == Nav.Areas) { if (_host.Top is Frame) _host.Push(new AreasScreen(_state, _frame.Page, _frame.Show)); else if (_host.Top is AreasScreen) _host.Pop(); }
        else _host.Navigate(nav);
    }

    void OnMessage(SessionMessage message)
    {
        _state.OnMessage(message);
        switch (message)
        {
            case ModeChanged m:
                if (m.Mode == OperatingMode.Desktop) { StopWatch(); (_host.Top as StoreScreen)?.Finish(); Hide(); } else BringForward();
                break;
            case RequestFailed: StopWatch(); (_host.Top as StoreScreen)?.Fail(); break;
            case GameEnded when _host.Top is StoreScreen: StopWatch(); break; // the store stays in front
            case GameEnded when _state.Mode == OperatingMode.Gaming: StopWatch(); BringForward(); break;
            case ActionTriggered a: OnAction(a.Action); break;
        }
    }

    void OnAction(SystemAction action)
    {
        switch (action)
        {
            case SystemAction.QuickMenu: _quick.Toggle(); break;
            case SystemAction.PowerMenu: _quick.Open(s => new PowerDialog(s)); break;
            case SystemAction.PerformanceOverlay: _state.S.Settings.ShowPerformanceOverlay ^= true; _state.S.SaveSettings(); UpdateOverlay(); break;
            case SystemAction.Home or SystemAction.Settings or SystemAction.SystemInfo when _state.Mode == OperatingMode.Gaming && _state.S.Settings.SetupDone:
                if (_host.Top is StoreScreen open) { open.Finish(); break; }
                while (_host.Depth > 1) _host.Pop();
                if (action == SystemAction.SystemInfo) _host.Push(new SystemInfoScreen(_state)); else _frame.Show(action == SystemAction.Home ? Frame.Home : Frame.Settings);
                BringForward();
                break;
        }
    }

    readonly StoreKeyboard _keys;
    readonly PointerWindow _ring;
    readonly Core.Input.StickPointer _stick = new();
    readonly HashSet<string> _pressed = [];
    readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(400) };
    readonly DispatcherTimer _look = new() { Interval = TimeSpan.FromSeconds(20) };
    int _watched;
    string? _gameFolder;
    public StoreKeyboard Keyboard => _keys;

    void OpenStore(IStoreProvider store, LaunchSpec launch, StoreVisit? visit)
    {
        if (_host.Top is StoreScreen) return;
        StopWatch();
        Sounds.Play(Cue.Open);
        _host.Push(new StoreScreen(_state, store, launch, visit));
    }
    public void ToggleKeyboard() { if (_keys.IsVisible) _keys.Shut(); else _keys.Open(this); }
    void KeyboardMoved() { if (_host.Top is StoreScreen s) s.KeyboardTop = _keys.IsVisible ? _keys.Position.Y : int.MaxValue; }

    // A store may ask something before a game starts: an update, a cloud save conflict, a licence. Those windows are
    // brought forward until the game itself runs.
    void StartWatch(Game g) { _gameFolder = g.EffectiveLaunch.ProcessRoot; _watched = 0; _state.S.StoreWindows.Begin(null); _watch.Start(); }
    void StopWatch() { if (!_watch.IsEnabled) return; _watch.Stop(); _state.S.StoreWindows.End(minimise: false); }
    void Watch()
    {
        _state.S.StoreWindows.Arrange(null, _state.MayRaise);
        // Two minutes at most, and a few seconds after the game's own program appeared.
        if (++_watched > 300 || _watched % 10 == 0 && _gameFolder is { } f && _state.S.StoreWindows.AnyRunning(f)) { if (_watched < 290) _watched = 290; }
        if (_watched > 300) StopWatch();
    }

    /// <summary>True while the controller moves the pointer in another program's window.</summary>
    public bool Pointing => _state.Mode == OperatingMode.Gaming && !_quick.IsVisible && !_keys.IsVisible &&
        (_host.Top is StoreScreen { Ending: false } || _watch.IsEnabled && _gameFolder is not null && _state.S.StoreWindows.OtherInFront(_gameFolder));

    public void PointerDown(string button)
    {
        var into = _state.S.StoreWindows;
        switch (button)
        {
            case "pad:a" or "pad:x": if (_pressed.Add(button)) into.Button(button == "pad:a", true); break;
            case "pad:y": ToggleKeyboard(); break;
            case "pad:b": if (_host.Top is StoreScreen s) s.Finish(); else into.Press(PadKey.Escape); break;
            case "pad:start": into.Press(PadKey.Enter); break;
            case "pad:rb": into.Press(PadKey.Tab); break;
            case "pad:lb": into.Press(PadKey.BackTab); break;
            case "pad:up": into.Press(PadKey.Up); break;
            case "pad:down": into.Press(PadKey.Down); break;
            case "pad:left": into.Press(PadKey.Left); break;
            case "pad:right": into.Press(PadKey.Right); break;
        }
    }
    /// <summary>Always passed on, so that no mouse button stays down when the page changes.</summary>
    public void PointerUp(string button) { if (_pressed.Remove(button)) _state.S.StoreWindows.Button(button == "pad:a", false); }
    public void PointerTick(bool pointing, (double X, double Y) left, (double X, double Y) right, double seconds)
    {
        if (!pointing) { if (_ring.IsVisible) _ring.Hide(); return; }
        var (x, y, wheel) = _stick.Move(left.X, left.Y, right.Y, seconds, Screens.Primary?.Bounds.Height ?? 1080);
        if (x != 0 || y != 0) _state.S.StoreWindows.MovePointer(x, y);
        if (wheel != 0) _state.S.StoreWindows.Wheel(wheel);
        if (x != 0 || y != 0 || _ring.IsVisible) _ring.Follow(_state.S.StoreWindows.Pointer);
    }

    void BringForward() { Show(); WindowState = WindowState.FullScreen; if (TryGetPlatformHandle()?.Handle is { } h) _state.S.Windows.Activate(h); }

    void UpdateOverlay()
    {
        var wanted = _state.S.Settings.ShowPerformanceOverlay;
        if (wanted && _performance is null) { _performance = new(_state); _performance.Show(); }
        else if (!wanted && _performance is { } p) { _performance = null; p.Close(); }
        Motion.Still = _state.S.Settings.ReduceMotion;
        Classes.Set("still", Motion.Still);
    }

    void SayUpdated()
    {
        var (s, now) = (_state.S.Settings, Product.Version.ToString());
        if (s.SeenVersion == now) return;
        if (s.SeenVersion is not null && s.SetupDone) _state.Tell(T("{0} was updated to version {1}. Settings, Updates shows what is new.", Product.Name, now));
        s.SeenVersion = now;
        _state.S.SaveSettings();
    }

    LaunchCurtain? _curtain;
    /// <summary>True until the greeting has gone.</summary>
    public bool Greeting => _curtain is not null;
    /// <summary>The logo takes off while the library loads.</summary>
    async void Greet()
    {
        var curtain = _curtain = new LaunchCurtain();
        ((Panel)Content!).Children.Add(curtain);
        await curtain.PlayAsync();
        ((Panel)Content!).Children.Remove(curtain);
        _curtain = null;
    }
}

/// <summary>Pages, clock, button hints and messages around the main screens.</summary>
public sealed class Frame : Screen
{
    public const int Home = 0, Library = 1, Downloads = 2, News = 3, Stores = 4, Settings = 5;
    readonly LauncherState _state;
    readonly Panel _body = new();
    readonly StackPanel _tabs = Ui.Line(2), _status = Ui.Line(18), _hints = Ui.Line(26);
    readonly TextBlock _notice = Ui.Text("");
    readonly Border _noticeBox;
    readonly HomePage _home;
    readonly Core.Themes.Arrangement _layout = Sky.Current.Theme.Layout;
    readonly StackPanel _heading = Ui.Line(14);
    readonly StackPanel _before = Ui.Line(0), _after = Ui.Line(0);
    readonly LibraryScreen _library;
    readonly DownloadsScreen _downloads;
    readonly NewsScreen _news;
    TextBlock? _progress;
    readonly StoresScreen _stores;
    readonly SettingsScreen _settings;
    readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(10) };
    CancellationTokenSource? _noticeTimer;
    int _index;
    public int Page => _index;

    public Frame(LauncherState state, int page)
    {
        (_state, _index) = (state, page);
        _home = HomePage.Create(state, UpdateHints);
        _library = new(state); _downloads = new(state); _news = new(state); _stores = new(state); _settings = new(state);
        string[] names = [T("Home"), T("Library"), T("Downloads"), T("News"), T("Stores"), T("Settings")];
        _names = names;
        for (var i = 0; i < names.Length; i++) { var index = i; _pages.Add(Tab(index, () => Show(index))); }
        var top = Ui.Split(Top(), _layout == Core.Themes.Arrangement.Strip ? Ui.Line(26, Ui.Line(6, _pages[Downloads], _pages[Settings]), _status) : _status); top.Margin = new(56, 24, 56, 14);
        _hints.HorizontalAlignment = HorizontalAlignment.Left; _hints.Margin = new(56, 14, 0, 22);
        _noticeBox = Ui.Glass(_notice, 0); _noticeBox.Padding = new(20, 12); _noticeBox.Background = Ui.Brush("Panel"); _noticeBox.HorizontalAlignment = HorizontalAlignment.Right; _noticeBox.VerticalAlignment = VerticalAlignment.Bottom; _noticeBox.Margin = new(0, 0, 40, 16); _noticeBox.IsVisible = false; _noticeBox.IsHitTestVisible = false; _noticeBox.MaxWidth = 620;
        _notice.TextWrapping = TextWrapping.Wrap;
        var dock = new DockPanel();
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(_hints, Dock.Bottom);
        dock.Children.AddRange([top, _hints, _body]);
        Control whole = dock;
        if (_layout == Core.Themes.Arrangement.Blades)
        {
            // The page lies between the edges of the others.
            var g = new Grid { ColumnDefinitions = new("Auto,*,Auto") };
            Grid.SetColumn(dock, 1); Grid.SetColumn(_after, 2);
            g.Children.AddRange([_before, dock, _after]);
            top.Margin = new(34, 24, 34, 14); _hints.Margin = new(34, 14, 0, 22);
            whole = g;
        }
        Content = new Panel { Children = { whole, _noticeBox } };
        state.Changed += OnChanged; state.Notice += OnNotice; state.DownloadMoved += OnMoved;
        AddHandler(GotFocusEvent, (_, _) => { if (_index == Settings) UpdateHints(); }); // B leads to the rail or to Home
        _clock.Tick += (_, _) => UpdateStatus();
        AttachedToVisualTree += (_, _) => { UpdateStatus(); _clock.Start(); };
        DetachedFromVisualTree += (_, _) => _clock.Stop();
    }
    readonly string[] _names;
    readonly List<Button> _pages = [];
    static readonly string[] Signs = ["house", "library-big", "download", "newspaper", "store", "settings"];

    /// <summary>A word, or in some arrangements only a sign.</summary>
    Button Tab(int index, Action go)
    {
        var sign = _layout is Core.Themes.Arrangement.Mosaic or Core.Themes.Arrangement.Map || _layout == Core.Themes.Arrangement.Strip && index is Downloads or Settings;
        var b = Ui.Button(sign ? new Icon(Signs[index], 25) : index == Home && _layout == Core.Themes.Arrangement.Strip ? T("Games") : _names[index], go, "tab");
        if (sign) { b.Width = b.Height = 48; b.Padding = default; b.CornerRadius = new(24); b.HorizontalContentAlignment = HorizontalAlignment.Center; }
        else if (_layout is Core.Themes.Arrangement.Strip or Core.Themes.Arrangement.Flow or Core.Themes.Arrangement.Scores or Core.Themes.Arrangement.Cases) { b.FontSize = 24; b.Padding = new(14, 0); b.Classes.Add("word"); }
        Avalonia.Automation.AutomationProperties.SetName(b, _names[index]);
        return b;
    }

    /// <summary>What stands at the top besides the clock.</summary>
    Control Top()
    {
        switch (_layout)
        {
            case Core.Themes.Arrangement.Strip:
                // Words at the left, the two signs next to the clock.
                _tabs.Children.AddRange([_pages[Home], _pages[Library], _pages[News], _pages[Stores]]);
                _tabs.Margin = new(-10, 0, 0, 0);
                return _tabs;
            case Core.Themes.Arrangement.Flow or Core.Themes.Arrangement.Scores or Core.Themes.Arrangement.Cases:
                _tabs.Children.AddRange(_pages);
                return Ui.Line(18, new Mark(38), _tabs);
            case Core.Themes.Arrangement.Mosaic or Core.Themes.Arrangement.Map:
                _tabs.Children.AddRange(_pages); _tabs.Spacing = 10;
                return Ui.Line(22, new Mark(38), _tabs);
            case Core.Themes.Arrangement.Nightglass:
                _tabs.Children.AddRange(_pages);
                var pill = Ui.Glass(_tabs, 4); pill.CornerRadius = Sky.Round(27);
                return Ui.Line(20, new Mark(38), pill);
            default:
                _heading.MinHeight = 44;
                return _heading;
        }
    }

    void WriteHeading()
    {
        _heading.Children.Clear();
        var text = _index != Home ? _names[_index] : _layout == Core.Themes.Arrangement.Blades ? T("Games") : _layout is Core.Themes.Arrangement.Blocks or Core.Themes.Arrangement.Cross ? DateTime.Now.ToString("d") : "";
        if (_index != Home) _heading.Children.Add(new Icon(Signs[_index], 30));
        var t = Ui.Text(text, "strong"); t.FontSize = _index == Home && _layout != Core.Themes.Arrangement.Blades ? 21 : 29; t.VerticalAlignment = VerticalAlignment.Center;
        _heading.Children.Add(t);
        if (_layout != Core.Themes.Arrangement.Blades) return;
        _before.Children.Clear(); _after.Children.Clear();
        for (var i = 0; i < _names.Length; i++) if (i != _index) { var index = i; (i < _index ? _before : _after).Children.Add(new Blade(i == Home ? T("Games") : _names[i], i < _index, () => Show(index))); }
    }

    /// <summary>Stops listening, for a frame that a new one replaces.</summary>
    public void Retire() { _state.Changed -= OnChanged; _state.Notice -= OnNotice; _state.DownloadMoved -= OnMoved; _downloads.Retire(); }
    void OnMoved() { if (_progress is not null && _state.S.Downloads.Active is { } a) _progress.Text = Percent(a); }
    static string Percent(Core.Downloads.DownloadItem i) => (i.Phase == Core.Downloads.DownloadPhase.Installing ? i.Installed : i.Fraction) is { } f ? $"{Math.Floor(f * 100):0}%" : "…";

    void OnNotice(string text) => Dispatcher.UIThread.Post(() => ShowNotice(text));
    void OnChanged() => Dispatcher.UIThread.Post(() =>
    {
        _home.Rebuild(); _library.Rebuild(); _downloads.Rebuild(); UpdateHints(); UpdateStatus();
        // Rebuilding can remove the focused control. A controller user must never be left without focus.
        Dispatcher.UIThread.Post(() => { if (Host.Top == this && !SpatialFocus.Targets(this).Any(b => b.IsFocused)) (SpatialFocus.Targets(Current).FirstOrDefault(b => b.Classes.Contains("chosen")) ?? SpatialFocus.Targets(Current).FirstOrDefault())?.Focus(NavigationMethod.Directional); }, DispatcherPriority.Background);
    });

    Screen Current => _index switch { Home => _home, Library => _library, Downloads => _downloads, News => _news, Stores => _stores, _ => _settings };
    public override void OnShown()
    {
        foreach (var s in new Screen[] { _home, _library, _downloads, _news, _stores, _settings }) s.Host = Host;
        if (_body.Children.Count == 0) Show(_index); else Behind();
    }
    void Behind() { if (_index == Home) _home.ShowBehind(); else _state.ShowBehind(null, _index == Settings && _layout == Core.Themes.Arrangement.Blocks ? View.Sky : View.Calm); }

    DispatcherTimer? _coming;
    /// <summary>How a page comes in: each arrangement in its own way.</summary>
    void Come(int from)
    {
        if (Motion.Still || from == _index) return;
        var (x, y, small, time) = _layout switch
        {
            Core.Themes.Arrangement.Blades => (_index > from ? 420.0 : -420, 0.0, 0.0, 330), Core.Themes.Arrangement.Shelf => (140, 0, 0, 260), Core.Themes.Arrangement.Cross => (_index > from ? 70 : -70, 0, 0, 240),
            Core.Themes.Arrangement.Blocks => (0, 0, .10, 420), Core.Themes.Arrangement.Flow => (0, 0, .28, 320), Core.Themes.Arrangement.Scores => (0, _index > from ? 160 : -160, 0, 200), Core.Themes.Arrangement.Map => (_index > from ? 240 : -240, 0, 0, 380), Core.Themes.Arrangement.Cases => (0, -60, 0, 280), Core.Themes.Arrangement.Orb => (0, 0, .16, 340), _ => (0, 36, 0, 220)
        };
        _body.RenderTransformOrigin = RelativePoint.Center;
        Motion.Run(100, 0, time, v => { var k = v / 100; _body.Opacity = 1 - k; _body.RenderTransform = k <= 0 ? null : new MatrixTransform(Matrix.CreateScale(1 - small * k, 1 - small * k) * Matrix.CreateTranslation(x * k, y * k)); }, ref _coming);
    }

    public void Show(int index)
    {
        var from = _index;
        _index = Math.Clamp(index, 0, _names.Length - 1);
        Come(from);
        _body.Children.Clear();
        _body.Children.Add(Current);
        Current.OnShown();
        for (var i = 0; i < _names.Length; i++) _pages[i].Classes.Set("current", i == _index);
        WriteHeading();
        if (_index == Home) _home.Rebuild();
        Behind();
        UpdateHints();
        Dispatcher.UIThread.Post(() => { if (Host.Top == this) (SpatialFocus.Targets(Current).FirstOrDefault(b => b.Classes.Contains("chosen")) ?? SpatialFocus.Targets(Current).FirstOrDefault() ?? _pages[_index]).Focus(NavigationMethod.Directional); }, DispatcherPriority.Loaded);
    }
    public void ShowUpdates() { _settings.Host = Host; _settings.OpenUpdates(); Show(Settings); }

    public override bool OnNav(Nav nav)
    {
        var count = _names.Length;
        if (nav is Nav.PreviousTab or Nav.NextTab) 
        {
            // In the order in which they are seen.
            int[] order = _layout == Core.Themes.Arrangement.Strip ? [Home, Library, News, Stores, Downloads, Settings] : [.. Enumerable.Range(0, count)];
            Show(order[(Array.IndexOf(order, _index) + (nav == Nav.NextTab ? 1 : count - 1)) % count]); return true;
        }
        if (nav == Nav.Back) { if (_index == Settings && _settings.Back()) return true; if (_index != Home) Show(Home); else _home.Rise(); return true; }
        if (_layout != Core.Themes.Arrangement.Blades || nav is not (Nav.Left or Nav.Right or Nav.Up or Nav.Down)) return Current.OnNav(nav);
        // Where nothing more lies in that direction, the next page slides in.
        if (Current.OnNav(nav)) return true;
        if (nav is Nav.Left or Nav.Right && SpatialFocus.Targets(Current).FirstOrDefault(b => b.IsFocused) is ValueRow { Adjust: not null }) return false;
        if (!SpatialFocus.Move(Current, nav) && (nav == Nav.Left ? _index - 1 : nav == Nav.Right ? _index + 1 : -1) is var to && to >= 0 && to < count) Show(to);
        return true;
    }

    void UpdateStatus()
    {
        _status.Children.Clear();
        if (_state.S.Updates.Status is { State: UpdateState.Ready } u) { var t = Ui.Text(T("Update ready"), "small"); t.VerticalAlignment = VerticalAlignment.Center; var ready = Ui.Button(Ui.Line(8, new Icon("download", 18), t), ShowUpdates, "tab"); _status.Children.Add(ready); }
        TextBlock Label(string s) { var t = Ui.Text(s, "strong"); t.VerticalAlignment = VerticalAlignment.Center; return t; }
        _progress = null;
        if (_state.S.Downloads.Active is { } active) _status.Children.Add(Ui.Line(8, new Icon("download", 22), _progress = Label(Percent(active))));
        Motion.OnBattery = _state.S.System.Battery is { Charging: false };
        var battery = _state.S.System.Battery;
        _status.Children.Add(Ui.Line(8, new BatterySign(battery), battery is { } b ? Label($"{b.Percent}%") : null));
        _status.Children.Add(Label(DateTime.Now.ToString("t")));
    }

    void UpdateHints()
    {
        _hints.Children.Clear();
        foreach (var (button, text) in (_body.Children.Count == 0 ? [] : Current.Hints).Append(("LB RB", T("Switch page, hold for all")))) _hints.Children.Add(Ui.Hint(button, text));
    }

    async void ShowNotice(string text)
    {
        _noticeTimer?.Cancel();
        var mine = _noticeTimer = new();
        _notice.Text = text; _noticeBox.IsVisible = true;
        try { await Task.Delay(6000, mine.Token); _noticeBox.IsVisible = false; } catch (OperationCanceledException) { }
    }
}
