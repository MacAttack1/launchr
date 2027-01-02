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
    /// <param name="behind">LAUNCHR starts again while a game runs. It is not shown, and it makes no sound, until the game has ended.</param>
    public MainWindow(LauncherServices services, bool thrifty = false, bool greet = true, bool behind = false)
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
        _quick = new(_state); _quick.Wanted += GoTo;
        _host.Push(_frame);
        if (!services.Settings.SetupDone) _host.Push(new SetupScreen(_state, services.Settings.SetupStep));
        // Pages opened from Home, such as Wi-Fi, need a calm background.
        _host.Changed += () => { if (_host.Top is not StoreScreen && _keys is { IsVisible: true }) _keys.Shut(); };
        _host.Changed += () => { if (_host.Top is { IsDialog: false } and not (Frame or SetupScreen or GameScreen or LaunchScreen or ArticleScreen or StoreScreen)) _state.ShowBehind(null, View.Calm); };
        _keys = new(_state); _ring = new(_state);
        _state.StoreWanted += OpenStore;
        StoreKeyboard.StayInactive(this, () => _host.Top is StoreScreen { Ending: false });
        _state.BringForward = BringForward;
        _keys.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) KeyboardMoved(); };
        _quick.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) _state.MayRaise = !_quick.IsVisible; };
        _watch.Tick += (_, _) => Watch();
        _look.Tick += (_, _) => { if (IsActive && _state.Mode == OperatingMode.Gaming && _state.Running is null && _host.Top is Frame or GameScreen) _ = _state.RefreshQuietlyAsync(); };
        Sounds.On = services.Settings.Sounds;
        _state.TakePacks();
        Sounds.Use(_state.Packs.FolderOf(Sky.Current.Theme)); Sky.Changed += () => Sounds.Use(_state.Packs.FolderOf(Sky.Current.Theme));
        // Music follows what is in front. A short wait, because one window goes before the next one comes.
        _hear.Tick += (_, _) => { _hear.Stop(); Hear(); };
        void Listen() { _hear.Stop(); _hear.Start(); }
        Activated += (_, _) => { Listen(); _backdrop.Wake(); }; Deactivated += (_, _) => Listen();
        PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) Listen(); };
        _quick.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty || e.Property == IsActiveProperty) Listen(); };
        _state.Changed += () => Dispatcher.UIThread.Post(Listen); _host.Changed += Listen; Sky.Changed += Listen;
        _state.Launching += g => { Sounds.Play(Cue.Open); _host.Push(new LaunchScreen(_state, g)); StartWatch(g); };
        _state.Relabelled += () => { var page = _frame.Page; _frame = NewFrame(page); _host.ReplaceBottom(_frame); };
        greet &= !behind; _greets = _doorWaits = greet;
        Content = new Panel { Children = { _backdrop, _host, new Television() } };
        // Avalonia says "opened" every time a hidden window is shown again, such as after Desktop Mode. The start happens once.
        void First(object? sender, EventArgs e)
        {
            Opened -= First;
            SayUpdated(); _look.Start(); Listen();
            if (!behind) Sounds.Play(Cue.Start);
            if (greet) Greet();
        }
        Opened += First;
        _rest.Tick += (_, _) => StepBack(); _rest.Start();
        var shop = Shop.Here;
        Sky.Changed += () => { if (Shop.Here && !shop) _doorWaits = _greets; shop = Shop.Here; };
        _host.Changed += ReturnToGame;
        _host.Changed += () => Dispatcher.UIThread.Post(() => { if (_curtain is null) Door(); });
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
        if (_door is { } door) { if (nav == Nav.Menu) { door.Enter(); _quick.Toggle(main: true); } else { Sounds.Play(Cue.Open); door.Enter(); } return; }
        if (_quick.IsVisible) _quick.Host.Navigate(nav);
        else if (_keys.IsVisible) _keys.Navigate(nav);
        else if (nav == Nav.Menu && _host.Top is not TextDialog) _quick.Toggle(main: true);
        else if (nav == Nav.Areas) { if (_host.Top is Frame) _host.Push(new AreasScreen(_state, _frame.Page, _frame.Show)); else if (_host.Top is AreasScreen) _host.Pop(); }
        else _host.Navigate(nav);
    }

    readonly DispatcherTimer _rest = new() { Interval = TimeSpan.FromSeconds(2) };
    int _taken, _empty;
    /// <summary>Whether <see cref="StepBack"/> is called every two seconds. A test calls it itself.</summary>
    public bool KeepsWatch { set => _rest.IsEnabled = value; }
    /// <summary>
    /// While a game is in front, the launcher behind it draws nothing and holds no memory of the graphics card. It comes back as
    /// soon as nobody is in front, so that the screen is never left empty.
    /// </summary>
    public void StepBack()
    {
        if (_state.Mode != OperatingMode.Gaming) { _taken = _empty = 0; return; }
        var other = _state.S.StoreWindows.OtherInFront(null);
        if (IsVisible)
        {
            _empty = 0;
            var game = _state.Running is not null && other && !_watch.IsEnabled && !_quick.IsVisible && _host.Top is not StoreScreen;
            _taken = game ? _taken + 1 : 0;
            if (_taken < 2) return;
            _taken = 0;
            Hide();
            _state.S.Windows.Rest(true);
            return;
        }
        _taken = 0;
        _empty = other || _quick.IsVisible ? 0 : _empty + 1;
        if (_empty >= 3) { _empty = 0; BringForward(); }
    }

    void OnMessage(SessionMessage message)
    {
        var before = _state.Mode;
        _state.OnMessage(message);
        switch (message)
        {
            case ModeChanged m:
                if (m.Mode == OperatingMode.Desktop) { StopWatch(); (_host.Top as StoreScreen)?.Finish(); Hide(); } else { if (before == OperatingMode.Desktop || IsVisible && _state.Running is null) BringForward(); if (_then is { } go) { _then = null; go(); } }
                break;
            case RequestFailed: StopWatch(); (_host.Top as StoreScreen)?.Fail(); break;
            case GameEnded when _host.Top is StoreScreen: StopWatch(); break; // the store stays in front
            case GameEnded when _state.Mode == OperatingMode.Gaming: StopWatch(); if (!_state.S.Windows.ScreenTaken) BringForward(); break; // a game whose first program only starts the second one is still there
            case ActionTriggered a: OnAction(a.Action); break;
        }
    }

    void OnAction(SystemAction action)
    {
        switch (action)
        {
            case SystemAction.QuickMenu: _quick.Toggle(); break;
            case SystemAction.MainMenu: _quick.Toggle(main: true); break;
            case SystemAction.Screenshot: Capture(); break;
            case SystemAction.PowerMenu: _quick.Open(main: true, power: true); break;
            case SystemAction.PerformanceOverlay: _state.S.Settings.ShowPerformanceOverlay ^= true; _state.S.SaveSettings(); UpdateOverlay(); break;
            case SystemAction.Home or SystemAction.Settings or SystemAction.SystemInfo when _state.Mode == OperatingMode.Gaming && _state.S.Settings.SetupDone:
                GoTo(action == SystemAction.Home ? Frame.Home : Frame.Settings);
                if (action == SystemAction.SystemInfo && _host.Top is Frame) _host.Push(new SystemInfoScreen(_state));
                break;
        }
    }

    /// <summary>Shows a page, from wherever the user is. A game keeps running behind it.</summary>
    void GoTo(int page) => GoTo(page, null, 0);
    /// <param name="page">Null for the page that is open.</param>
    /// <param name="more">Opens something on top of that page.</param>
    /// <param name="game">The window of a game, to which the user returns from what was opened.</param>
    void GoTo(int? page, Action<ScreenHost>? more, nint game)
    {
        if (!_state.S.Settings.SetupDone) return;
        if (_state.Mode == OperatingMode.Desktop) { _then = () => GoTo(page, more, 0); _state.Send(new SwitchModeRequest(OperatingMode.Gaming)); return; }
        _return = 0;
        if (_host.Top is StoreScreen open)
        {
            // That page closes first, which can take a moment.
            void Later() { if (_host.Top == open) return; _host.Changed -= Later; Dispatcher.UIThread.Post(() => GoTo(page, more, game)); }
            _host.Changed += Later; open.Finish(); return;
        }
        while (_host.Depth > 1) _host.Pop();
        if (page is { } p) _frame.Show(p);
        BringForward();
        if (more is null) return;
        more(_host);
        if (_host.Depth > 1) _return = game;
    }
    Action? _then;
    nint _return;
    /// <summary>Whoever looked something up during a game is back in the game afterwards.</summary>
    void ReturnToGame()
    {
        if (_return == 0 || _host.Top is not Frame) return;
        var game = _return; _return = 0;
        if (_state.S.Windows.GameIn(game) is not null) _state.S.Windows.Activate(game);
    }

    async void Capture()
    {
        try { _state.Tell(T("Saved {0}", Path.GetFileName(await _state.S.System.CaptureScreenAsync()))); Sounds.Play(Cue.Select); }
        catch (Exception e) { _state.S.Log("Capture: " + e); _state.Tell(T("The screenshot could not be saved.")); }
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
    void KeyboardMoved() { if (_host.Top is StoreScreen s) s.KeyboardTop = _keys.IsVisible ? _keys.KeysTop ?? _keys.Position.Y : int.MaxValue; }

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
        if (Machine.Linux) { Move(pointing, left, right, seconds); return; } // the pointer itself is seen there
        if (!pointing) { if (_ring.IsVisible) _ring.Hide(); return; }
        var (x, y, wheel) = _stick.Move(left.X, left.Y, right.Y, seconds, this.TheScreen()?.Bounds.Height ?? 1080);
        if (x != 0 || y != 0) _state.S.StoreWindows.MovePointer(x, y);
        if (wheel != 0) _state.S.StoreWindows.Wheel(wheel);
        if (x != 0 || y != 0 || _ring.IsVisible) _ring.Follow(_state.S.StoreWindows.Pointer);
    }

    void Move(bool pointing, (double X, double Y) left, (double X, double Y) right, double seconds)
    {
        if (!pointing) return;
        var (x, y, wheel) = _stick.Move(left.X, left.Y, right.Y, seconds, this.TheScreen()?.Bounds.Height ?? 800);
        if (x != 0 || y != 0) _state.S.StoreWindows.MovePointer(x, y);
        if (wheel != 0) _state.S.StoreWindows.Wheel(wheel);
    }

    void BringForward() { _state.S.Windows.Rest(false); Show(); WindowState = WindowState.FullScreen; if (TryGetPlatformHandle()?.Handle is { } h) _state.S.Windows.Activate(h); }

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

    Curtain? _curtain;
    /// <summary>True until the greeting has gone.</summary>
    public bool Greeting => _curtain is not null;
    /// <summary>The logo takes off while the library loads. A console theme starts in the manner of its console.</summary>
    async void Greet()
    {
        Door(); // already behind the logo, so that Home is not seen in between
        var curtain = _curtain = Curtain.For(Sky.Current.Theme);
        _state.Calm = curtain.Still; // drawing the pages again would hold up the picture
        ((Panel)Content!).Children.Add(curtain);
        await curtain.PlayAsync();
        if (curtain.Skipped) { Sounds.Hush?.Invoke(); MenuMusic.Wait(TimeSpan.Zero); Hear(); } // whoever goes on at once has no use for the rest of the start sound
        ((Panel)Content!).Children.Remove(curtain);
        _curtain = null;
        Door();
    }

    readonly bool _greets;
    bool _doorWaits;
    Storefront? _door;
    /// <summary>True while the neon signs of the video store wait for a press.</summary>
    public bool AtTheDoor => _door is not null && _curtain is null;
    /// <summary>The front of the store, once after the start and once after this theme was chosen, when Home is about to be seen.</summary>
    async void Door()
    {
        if (!_doorWaits || _door is not null || !Shop.Here || _host.Top is not Frame) return;
        _doorWaits = false;
        var door = _door = new Storefront();
        var layers = (Panel)Content!;
        layers.Children.Insert(layers.Children.Count - 1, door); // under the lines of the television
        await door.Entered;
        layers.Children.Remove(door);
        _door = null;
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
    public void Search() => _library.Search();

    public Frame(LauncherState state, int page)
    {
        (_state, _index) = (state, page);
        _home = HomePage.Create(state, UpdateHints);
        _library = new(state); _downloads = new(state); _news = new(state); _stores = new(state); _settings = new(state);
        string[] names = [T("Home"), T("Library"), T("Downloads"), T("News"), T("Stores"), T("Settings")];
        _names = names;
        for (var i = 0; i < names.Length; i++) { var index = i; _pages.Add(Tab(index, () => Show(index))); }
        var top = Ui.Split(Top(), _layout == Core.Themes.Arrangement.Strip ? Ui.Line(26, Ui.Line(6, _pages[Downloads], _pages[Settings]), _status) : _status); top.Margin = new(56, 24, 56, 14);
        if (Shop.Here) { top.VerticalAlignment = VerticalAlignment.Top; top.Margin = new(40, 12, 40, 0); }
        _hints.HorizontalAlignment = HorizontalAlignment.Left; _hints.Margin = new(56, 14, 0, 22);
        _noticeBox = Ui.Glass(_notice, 0); _noticeBox.Padding = new(20, 12); _noticeBox.Background = Ui.Brush("Panel"); _noticeBox.HorizontalAlignment = HorizontalAlignment.Right; _noticeBox.VerticalAlignment = VerticalAlignment.Bottom; _noticeBox.Margin = new(0, 0, 40, 16); _noticeBox.IsVisible = false; _noticeBox.IsHitTestVisible = false; _noticeBox.MaxWidth = 620;
        _notice.TextWrapping = TextWrapping.Wrap;
        var dock = new DockPanel();
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(_hints, Dock.Bottom);
        if (Shop.Here)
        {
            // The signs hang between the store's name and the clock, and lower than both.
            var ceiling = new Panel { Height = 146, Children = { top, _aisles } }; DockPanel.SetDock(ceiling, Dock.Top);
            _hints.Margin = new(56, 10, 0, 18);
            var foot = OnPicture.Bright(new Border { Background = new SolidColorBrush(Color.Parse("#B8000000")), Child = _hints }); DockPanel.SetDock(foot, Dock.Bottom);
            dock.Children.AddRange([ceiling, foot, _body]);
        }
        else dock.Children.AddRange([top, _hints, _body]);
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
    readonly Panel _aisles = new() { ClipToBounds = true };
    readonly TextBlock _where = Shop.Caps("", 12.5, Ui.Brush("Mist"), 3.4, FontWeight.Bold);
    readonly string[] _names;
    readonly List<Button> _pages = [];
    static readonly string[] Signs = ["house", "library-big", "download", "newspaper", "store", "settings"];

    /// <summary>A word, or in some arrangements only a sign.</summary>
    Button Tab(int index, Action go)
    {
        if (_layout == Core.Themes.Arrangement.Store)
        {
            var hung = Ui.Button(new HangingSign(T("Aisle {0}", index + 1), StoreHome.Aisle(index)), go, "bare", "hung");
            hung.HorizontalAlignment = HorizontalAlignment.Center; hung.VerticalAlignment = VerticalAlignment.Top; hung.Margin = new(0, 34, 0, 0); hung.RenderTransformOrigin = new(.5, 0, RelativeUnit.Relative);
            if (!Motion.Still) hung.Transitions = [new Avalonia.Animation.TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(450), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }, new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(300) }];
            Avalonia.Automation.AutomationProperties.SetName(hung, _names[index]);
            return hung;
        }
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
            case Core.Themes.Arrangement.Store:
                Border Shoulder(string key, HorizontalAlignment side) => new() { HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Top, Margin = new(18, 68, 18, 0), Padding = new(6, 2), CornerRadius = new(4), Background = new SolidColorBrush(Color.Parse("#50FFFFFF")), Child = Shop.Caps(key, 13, Brushes.White) };
                _where.HorizontalAlignment = HorizontalAlignment.Center; _where.VerticalAlignment = VerticalAlignment.Bottom; _where.Margin = new(0, 0, 0, 2);
                _aisles.Children.AddRange(_pages); _aisles.Children.AddRange([_where, Shoulder("LB", HorizontalAlignment.Left), Shoulder("RB", HorizontalAlignment.Right)]);
                return new StoreLogo();
            case Core.Themes.Arrangement.Nightglass:
                _tabs.Children.AddRange(_pages);
                var pill = Ui.Glass(_tabs, 4); pill.CornerRadius = Sky.Round(27);
                return Ui.Line(20, new Mark(38), pill);
            default:
                _heading.MinHeight = 44;
                return _heading;
        }
    }

    /// <summary>The sign of this page hangs in the middle, those of its neighbours in the dark at both sides.</summary>
    void HangSigns()
    {
        var n = _pages.Count;
        for (var i = 0; i < n; i++)
        {
            var d = ((i - _index) % n + n + n / 2) % n - n / 2; if (d == -n / 2) d = n / 2;
            var b = _pages[i];
            b.Opacity = d == 0 ? 1 : Math.Abs(d) == 1 ? .34 : 0; b.IsHitTestVisible = Math.Abs(d) < 2; b.Focusable = d == 0; b.ZIndex = d == 0 ? 1 : 0;
            b.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse(d == 0 ? "translate(0px,0px) scale(1)" : FormattableString.Invariant($"translate({d * 700}px,62px) scale(0.62)"));
        }
        var detail = _index switch { Home => T("Recently played & fresh on the shelf"), Library => T("{0} games", _state.S.Library.Games.Count(g => !g.Record.Hidden)), _ => "" };
        _where.Text = Shop.Loud(detail == "" ? _names[_index] : $"{_names[_index]} · {detail}");
    }

    void WriteHeading()
    {
        if (_layout == Core.Themes.Arrangement.Store) { HangSigns(); return; }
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
        // Pages that are not shown are written again when they are opened.
        _old = [_library, _downloads]; Renew(); if (_index == Home) _home.Rebuild(); UpdateHints(); UpdateStatus();
        // Rebuilding can remove the focused control. A controller user must never be left without focus.
        Dispatcher.UIThread.Post(() => { if (Host.Top == this && !SpatialFocus.Targets(this).Any(b => b.IsFocused)) (SpatialFocus.Targets(Current).FirstOrDefault(b => b.Classes.Contains("chosen")) ?? SpatialFocus.Targets(Current).FirstOrDefault())?.Focus(NavigationMethod.Directional); }, DispatcherPriority.Background);
    });

    HashSet<Screen> _old = [];
    void Renew() { if (!_old.Remove(Current)) return; if (_index == Library) _library.Rebuild(); else _downloads.Rebuild(); }
    Screen Current => _index switch { Home => _home, Library => _library, Downloads => _downloads, News => _news, Stores => _stores, _ => _settings };
    public override void OnShown()
    {
        foreach (var s in new Screen[] { _home, _library, _downloads, _news, _stores, _settings }) s.Host = Host;
        if (_body.Children.Count == 0) Show(_index); else Behind();
    }
    void Behind() { if (_index == Home) _home.ShowBehind(); else _state.ShowBehind(null, _index == Settings && _layout == Core.Themes.Arrangement.Blocks ? View.Sky : View.Calm); }

    Ticker? _coming;
    /// <summary>How a page comes in: each arrangement in its own way.</summary>
    void Come(int from)
    {
        if (Motion.Still || from == _index) return;
        if (_layout == Core.Themes.Arrangement.Store)
        {
            // The picture tears for a moment, as when a tape is fed on.
            Television.Slip();
            var way = _index > from ? 1 : -1;
            Motion.Run(100, 0, 380, v =>
            {
                var k = v / 100; var shake = Math.Sin(k * 34) * 7 * k;
                _body.Opacity = 1 - k * .8; _body.RenderTransform = k <= 0 ? null : new MatrixTransform(Matrix.CreateSkew(Math.Sin(k * 27) * .02 * k, 0) * Matrix.CreateTranslation(way * 90 * k + shake, Math.Sin(k * 40) * 4 * k));
            }, ref _coming);
            return;
        }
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
        if (_index == Home) _home.Rebuild(); else Renew();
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
        if (_layout == Core.Themes.Arrangement.Store && nav is Nav.Left or Nav.Right && _pages[_index].IsFocused) { Show((_index + (nav == Nav.Right ? 1 : count - 1)) % count); return true; }
        if (_layout != Core.Themes.Arrangement.Blades || nav is not (Nav.Left or Nav.Right or Nav.Up or Nav.Down)) return Current.OnNav(nav);
        // Where nothing more lies in that direction, the next page slides in.
        if (Current.OnNav(nav)) return true;
        if (nav is Nav.Left or Nav.Right && SpatialFocus.Targets(Current).FirstOrDefault(b => b.IsFocused) is ValueRow { Adjust: not null }) return false;
        if (!SpatialFocus.Move(Current, nav) && (nav == Nav.Left ? _index - 1 : nav == Nav.Right ? _index + 1 : -1) is var to && to >= 0 && to < count) Show(to);
        return true;
    }

    void UpdateStatus()
    {
        if (_layout == Core.Themes.Arrangement.Store) { ShowRecorder(); return; }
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

    /// <summary>The display of a video recorder: what it does, its power and the time.</summary>
    void ShowRecorder()
    {
        _status.Children.Clear(); _status.Spacing = 14;
        var p = Shop.Paint; IBrush on = Shop.Brush(p.Lcd), faint = new SolidColorBrush(Shop.A(p.Lcd, .62));
        if (_state.S.Updates.Status is { State: UpdateState.Ready }) { var t = Shop.Caps(T("Update ready"), 13, Ui.Brush("OnSignal")); var ready = Ui.Button(Ui.Line(8, new Icon("download", 17), t), ShowUpdates, "tab", "pulse"); ready.Background = Ui.Brush("Signal"); ready.Foreground = Ui.Brush("OnSignal"); ready.CornerRadius = new(4); ready.MinHeight = 34; _status.Children.Add(ready); }
        TextBlock Digits(string s, double size, IBrush ink) => new() { Text = s, FontFamily = Shop.Display, FontWeight = FontWeight.Normal, FontSize = size, Foreground = ink, VerticalAlignment = VerticalAlignment.Center, LetterSpacing = .5 };
        var cells = new StackPanel { Orientation = Orientation.Horizontal };
        void Cell(string label, params Control[] what)
        {
            if (cells.Children.Count > 0) cells.Children.Add(new Border { Width = 1, Margin = new(12, 0), Background = new SolidColorBrush(Shop.A(p.Lcd, .22)) });
            var line = Ui.Line(8, label == "" ? null : Digits(label, 14, faint)); line.Children.AddRange(what); cells.Children.Add(line);
        }
        _progress = null;
        if (_state.S.Downloads.Active is { } active) Cell("REW", new Reels(22, 1.1, frame: false), _progress = Digits(Percent(active), 29, on));
        if (_state.S.System.ActiveProfile is { } profile) Cell("MODE", Digits(profile switch { Core.Performance.PerformanceProfile.BatterySaver => "EP", Core.Performance.PerformanceProfile.Balanced => "LP", _ => "SP" }, 29, on));
        var battery = _state.S.System.Battery; Motion.OnBattery = battery is { Charging: false };
        Cell("BATT", battery is { } b ? [Digits($"{b.Percent}%", 29, on), new BatterySign(battery, 21) { Ink = on }] : [Digits("AC", 29, on), new BatterySign(null, 21) { Ink = on }]);
        Cell("", Digits(DateTime.Now.ToString("t"), 31, on));
        _status.Children.Add(new Border { Background = Shop.Brush(p.LcdBack), BorderBrush = new SolidColorBrush(Color.Parse("#30FFFFFF")), BorderThickness = new(1.5), CornerRadius = new(5), Padding = new(14, 0), Height = 44, VerticalAlignment = VerticalAlignment.Top, Child = cells });
        _status.VerticalAlignment = VerticalAlignment.Top;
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
