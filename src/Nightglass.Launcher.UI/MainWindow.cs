using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Contracts;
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

    /// <param name="still">True when drawing has no GPU: moving pictures would only stutter.</param>
    public MainWindow(LauncherServices services, bool still = false)
    {
        _alwaysStill = still;
        _state = new(services);
        Title = Product.Name;
        SystemDecorations = SystemDecorations.None; WindowState = WindowState.FullScreen; ShowInTaskbar = false; CanResize = false;
        Motion.Still = still || services.Settings.ReduceMotion;
        Classes.Set("still", Motion.Still);
        L.Use(services.Settings.Language);
        Sky.Use(services.Settings.Sky);
        _backdrop = new();
        _state.BackdropWanted += (g, v) => _backdrop.Show(g, _state.Art, v);
        _host = new(services.Settings.InterfaceScale);
        _frame = NewFrame();
        _quick = new(_state);
        _host.Push(_frame);
        if (!services.Settings.SetupDone) _host.Push(new SetupScreen(_state, services.Settings.SetupStep));
        // Pages opened from Home, such as Wi-Fi, need a calm background.
        _host.Changed += () => { if (_host.Top is { IsDialog: false } and not (Frame or SetupScreen or GameScreen or LaunchScreen or ArticleScreen)) _state.ShowBehind(null, View.Sky); };
        Opened += (_, _) => SayUpdated();
        Sounds.On = services.Settings.Sounds;
        _state.Launching += g => { Sounds.Play(Cue.Open); _host.Push(new LaunchScreen(_state, g)); };
        _state.Relabelled += () => { var page = _frame.Page; _frame = NewFrame(page); _host.ReplaceBottom(_frame); };
        Content = new Panel { Children = { _backdrop, _host } };
        if (!Motion.Still) Opened += (_, _) => Greet();
        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        services.Session.Received += m => Dispatcher.UIThread.Post(() => OnMessage(m));
        _state.Changed += () => Dispatcher.UIThread.Post(UpdateOverlay);
        Closing += (_, e) => { if (e.CloseReason == WindowCloseReason.WindowClosing) e.Cancel = true; }; // Alt+F4 must not remove the shell
    }

    readonly bool _alwaysStill;
    Frame NewFrame(int page = 0) => new(_state, page);
    public LauncherState State => _state;
    public ScreenHost Host => _host;
    public QuickMenuWindow Quick => _quick;

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (_host.Top is TextDialog t && t.OnPhysicalKey(e.Key, e.KeySymbol)) { e.Handled = true; return; }
        if (ScreenHost.FromKey(e.Key) is { } nav) { Navigate(nav); e.Handled = true; }
    }

    /// <summary>Controller input. Goes to whichever Nightglass window is in front, and nowhere while a game is.</summary>
    public void Navigate(Nav nav)
    {
        if (_quick.IsVisible) _quick.Host.Navigate(nav);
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
                if (m.Mode == OperatingMode.Desktop) Hide(); else BringForward();
                break;
            case GameEnded when _state.Mode == OperatingMode.Gaming: BringForward(); break;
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
                while (_host.Depth > 1) _host.Pop();
                if (action == SystemAction.SystemInfo) _host.Push(new SystemInfoScreen(_state)); else _frame.Show(action == SystemAction.Home ? Frame.Home : Frame.Settings);
                BringForward();
                break;
        }
    }

    void BringForward() { Show(); WindowState = WindowState.FullScreen; if (TryGetPlatformHandle()?.Handle is { } h) _state.S.Windows.Activate(h); }

    void UpdateOverlay()
    {
        var wanted = _state.S.Settings.ShowPerformanceOverlay;
        if (wanted && _performance is null) { _performance = new(_state); _performance.Show(); }
        else if (!wanted && _performance is { } p) { _performance = null; p.Close(); }
        Motion.Still = _alwaysStill || _state.S.Settings.ReduceMotion;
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

    /// <summary>The name appears over the night sky for a moment while the library loads.</summary>
    async void Greet()
    {
        var name = new TextBlock { Text = Product.Name, FontSize = 64, FontWeight = FontWeight.ExtraBold, LetterSpacing = -1, VerticalAlignment = VerticalAlignment.Center };
        var line = Ui.Line(26, new Mark(84), name); line.HorizontalAlignment = HorizontalAlignment.Center; line.VerticalAlignment = VerticalAlignment.Center;
        var curtain = new Panel { Children = { new Starfield(), line }, IsHitTestVisible = false };
        ((Panel)Content!).Children.Add(curtain);
        await Task.Delay(900);
        curtain.Transitions = [new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(450) }];
        curtain.Opacity = 0;
        await Task.Delay(500);
        ((Panel)Content!).Children.Remove(curtain);
    }
}

/// <summary>Pages, clock, button hints and messages around the main screens.</summary>
public sealed class Frame : Screen
{
    public const int Home = 0, Library = 1, News = 2, Stores = 3, Settings = 4;
    readonly LauncherState _state;
    readonly Panel _body = new();
    readonly StackPanel _tabs = Ui.Line(2), _status = Ui.Line(18), _hints = Ui.Line(26);
    readonly TextBlock _notice = Ui.Text("");
    readonly Border _noticeBox;
    readonly HomeScreen _home;
    readonly LibraryScreen _library;
    readonly NewsScreen _news;
    readonly StoresScreen _stores;
    readonly SettingsScreen _settings;
    readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(10) };
    CancellationTokenSource? _noticeTimer;
    int _index;
    public int Page => _index;

    public Frame(LauncherState state, int page)
    {
        (_state, _index) = (state, page);
        _home = new(state, UpdateHints);
        _library = new(state); _news = new(state); _stores = new(state); _settings = new(state);
        string[] names = [T("Home"), T("Library"), T("News"), T("Stores"), T("Settings")];
        for (var i = 0; i < names.Length; i++) { var index = i; _tabs.Children.Add(Ui.Button(names[i], () => Show(index), "tab")); }
        var pill = Ui.Glass(_tabs, 4); pill.CornerRadius = new(27);
        var left = Ui.Line(20, new Mark(38), pill);
        var top = Ui.Split(left, _status); top.Margin = new(56, 24, 56, 14);
        _hints.HorizontalAlignment = HorizontalAlignment.Left; _hints.Margin = new(56, 14, 0, 22);
        _noticeBox = Ui.Glass(_notice, 0); _noticeBox.Padding = new(20, 12); _noticeBox.Background = Ui.Brush("Panel"); _noticeBox.HorizontalAlignment = HorizontalAlignment.Right; _noticeBox.VerticalAlignment = VerticalAlignment.Bottom; _noticeBox.Margin = new(0, 0, 40, 16); _noticeBox.IsVisible = false; _noticeBox.IsHitTestVisible = false; _noticeBox.MaxWidth = 620;
        _notice.TextWrapping = TextWrapping.Wrap;
        var dock = new DockPanel();
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(_hints, Dock.Bottom);
        dock.Children.AddRange([top, _hints, _body]);
        Content = new Panel { Children = { dock, _noticeBox } };
        state.Changed += OnChanged; state.Notice += OnNotice;
        AddHandler(GotFocusEvent, (_, _) => { if (_index == Settings) UpdateHints(); }); // B leads to the rail or to Home
        _clock.Tick += (_, _) => UpdateStatus();
        AttachedToVisualTree += (_, _) => { UpdateStatus(); _clock.Start(); };
        DetachedFromVisualTree += (_, _) => _clock.Stop();
    }
    /// <summary>Stops listening, for a frame that a new one replaces.</summary>
    public void Retire() { _state.Changed -= OnChanged; _state.Notice -= OnNotice; }

    void OnNotice(string text) => Dispatcher.UIThread.Post(() => ShowNotice(text));
    void OnChanged() => Dispatcher.UIThread.Post(() =>
    {
        _home.Rebuild(); _library.Rebuild(); UpdateHints(); UpdateStatus();
        // Rebuilding can remove the focused control. A controller user must never be left without focus.
        Dispatcher.UIThread.Post(() => { if (Host.Top == this && !SpatialFocus.Targets(this).Any(b => b.IsFocused)) SpatialFocus.Targets(Current).FirstOrDefault()?.Focus(NavigationMethod.Directional); }, DispatcherPriority.Background);
    });

    Screen Current => _index switch { Home => _home, Library => _library, News => _news, Stores => _stores, _ => _settings };
    public override void OnShown()
    {
        foreach (var s in new Screen[] { _home, _library, _news, _stores, _settings }) s.Host = Host;
        if (_body.Children.Count == 0) Show(_index); else Behind();
    }
    void Behind() { if (_index == Home) _home.ShowBehind(); else _state.ShowBehind(null, View.Sky); }

    public void Show(int index)
    {
        _index = Math.Clamp(index, 0, _tabs.Children.Count - 1);
        _body.Children.Clear();
        _body.Children.Add(Current);
        Current.OnShown();
        for (var i = 0; i < _tabs.Children.Count; i++) _tabs.Children[i].Classes.Set("current", i == _index);
        if (_index == Home) _home.Rebuild();
        Behind();
        UpdateHints();
        Dispatcher.UIThread.Post(() => { if (Host.Top == this) (SpatialFocus.Targets(Current).FirstOrDefault(b => b.Classes.Contains("chosen")) ?? SpatialFocus.Targets(Current).FirstOrDefault() ?? (Button)_tabs.Children[_index]).Focus(NavigationMethod.Directional); }, DispatcherPriority.Loaded);
    }
    public void ShowUpdates() { _settings.Host = Host; _settings.OpenUpdates(); Show(Settings); }

    public override bool OnNav(Nav nav)
    {
        var count = _tabs.Children.Count;
        if (nav is Nav.PreviousTab or Nav.NextTab) { Show((_index + (nav == Nav.NextTab ? 1 : count - 1)) % count); return true; }
        if (nav == Nav.Back) { if (_index == Settings && _settings.Back()) return true; if (_index != Home) Show(Home); else _home.Rise(); return true; }
        return Current.OnNav(nav);
    }

    void UpdateStatus()
    {
        _status.Children.Clear();
        if (_state.S.Updates.Status is { State: UpdateState.Ready } u) { var t = Ui.Text(T("Update ready"), "small"); t.VerticalAlignment = VerticalAlignment.Center; var ready = Ui.Button(Ui.Line(8, new Icon("download", 18), t), ShowUpdates, "tab"); _status.Children.Add(ready); }
        TextBlock Label(string s) { var t = Ui.Text(s, "strong"); t.VerticalAlignment = VerticalAlignment.Center; return t; }
        if (_state.S.System.Battery is { } b) _status.Children.Add(Ui.Line(8, new Icon(b.Charging ? "battery-charging" : "battery-medium", 26), Label($"{b.Percent}%")));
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
