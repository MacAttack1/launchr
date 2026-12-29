using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Vela.Contracts;
using Vela.Core.Library;
using Vela.Launcher.UI.Controls;
using Vela.Launcher.UI.Screens;
namespace Vela.Launcher.UI;

public sealed class MainWindow : Window
{
    readonly LauncherState _state;
    readonly ScreenHost _host;
    readonly Frame _frame;
    readonly QuickMenuWindow _quick;
    readonly Image _backdrop = new() { Stretch = Stretch.UniformToFill, Opacity = 0.75 };
    PerformanceWindow? _performance;
    string? _backdropKey;

    public MainWindow(LauncherServices services)
    {
        _state = new(services);
        Title = "Vela";
        SystemDecorations = SystemDecorations.None; WindowState = WindowState.FullScreen; ShowInTaskbar = false; CanResize = false;
        if (services.Settings.ReduceMotion) Classes.Add("still");
        _host = new(services.Settings.InterfaceScale);
        _frame = new(_state, ShowBackdrop);
        _quick = new(_state);
        _host.Push(_frame);
        // The gradient keeps text readable over any artwork.
        var shade = new Border { Background = new LinearGradientBrush { StartPoint = new(0, 1, RelativeUnit.Relative), EndPoint = new(0, 0, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#FF0C2B33"), 0.3), new(Color.Parse("#A60C2B33"), 0.6), new(Color.Parse("#730C2B33"), 1) } } };
        Content = new Panel { Children = { _backdrop, shade, _host } };
        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        services.Session.Received += m => Dispatcher.UIThread.Post(() => OnMessage(m));
        _state.Changed += () => Dispatcher.UIThread.Post(UpdateOverlay);
        Closing += (_, e) => { if (e.CloseReason == WindowCloseReason.WindowClosing) e.Cancel = true; }; // Alt+F4 must not remove the shell
    }

    public LauncherState State => _state;
    public ScreenHost Host => _host;
    public QuickMenuWindow Quick => _quick;

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (_host.Top is TextDialog t && t.OnPhysicalKey(e.Key, e.KeySymbol)) { e.Handled = true; return; }
        if (ScreenHost.FromKey(e.Key) is { } nav) { Navigate(nav); e.Handled = true; }
    }

    /// <summary>Controller input. Goes to whichever Vela window is in front, and nowhere while a game is.</summary>
    public void Navigate(Nav nav)
    {
        if (_quick.IsVisible) _quick.Host.Navigate(nav);
        else if (nav == Nav.Menu && _host.Top is not TextDialog) _quick.Toggle();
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
            case SystemAction.Home or SystemAction.Settings or SystemAction.SystemInfo when _state.Mode == OperatingMode.Gaming:
                while (_host.Depth > 1) _host.Pop();
                if (action == SystemAction.SystemInfo) _host.Push(new SystemInfoScreen(_state)); else _frame.Show(action == SystemAction.Home ? 0 : 2);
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
        Classes.Set("still", _state.S.Settings.ReduceMotion);
    }

    async void ShowBackdrop(Game? game)
    {
        if (_backdropKey == game?.Key) return;
        _backdropKey = game?.Key;
        await Task.Delay(120); // do not decode art for games that are only being passed
        if (_backdropKey != game?.Key) return;
        var image = game is null ? null : await _state.Art.BackgroundAsync(game, 1920);
        if (_backdropKey == game?.Key) _backdrop.Source = image;
    }
}

/// <summary>Tabs, clock, button hints and messages around the main screens.</summary>
public sealed class Frame : Screen
{
    readonly LauncherState _state;
    readonly Action<Game?> _backdrop;
    readonly Panel _body = new();
    readonly StackPanel _tabs = Ui.Line(6);
    readonly TextBlock _status = Ui.Text("", "quiet");
    readonly StackPanel _hints = Ui.Line(28);
    readonly TextBlock _notice = Ui.Text("");
    readonly HomeScreen _home;
    readonly LibraryScreen _library;
    readonly SettingsScreen _settings;
    readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(10) };
    CancellationTokenSource? _noticeTimer;
    int _index;

    public Frame(LauncherState state, Action<Game?> backdrop)
    {
        (_state, _backdrop) = (state, backdrop);
        _home = new(state, g => { if (_index == 0) backdrop(g); UpdateHints(); });
        _library = new(state); _settings = new(state);
        foreach (var (name, i) in new[] { "Home", "Library", "Settings" }.Select((n, i) => (n, i))) _tabs.Children.Add(Ui.Button(name, () => Show(i), "tab"));
        var top = Ui.Split(_tabs, _status); top.Margin = new(42, 24, 56, 8);
        _hints.Margin = new(56, 10, 56, 22); _hints.HorizontalAlignment = HorizontalAlignment.Left;
        _notice.HorizontalAlignment = HorizontalAlignment.Right; _notice.Margin = new(56, 10, 56, 22);
        var bottom = Ui.Split(_hints, _notice); bottom.ColumnDefinitions = new("Auto,*");
        bottom.Margin = default;
        var dock = new DockPanel();
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(bottom, Dock.Bottom);
        dock.Children.AddRange([top, bottom, _body]);
        Content = dock;
        state.Changed += () => Dispatcher.UIThread.Post(() => { _home.Rebuild(); _library.Rebuild(); UpdateHints();
            // Rebuilding can remove the focused control. A controller user must never be left without focus.
            Dispatcher.UIThread.Post(() => { if (Host.Top == this && !SpatialFocus.Targets(this).Any(b => b.IsFocused)) SpatialFocus.Targets(Current).FirstOrDefault()?.Focus(NavigationMethod.Directional); }, DispatcherPriority.Background);
        });
        state.Notice += t => Dispatcher.UIThread.Post(() => ShowNotice(t));
        _clock.Tick += (_, _) => UpdateStatus();
        AttachedToVisualTree += (_, _) => { UpdateStatus(); _clock.Start(); };
        DetachedFromVisualTree += (_, _) => _clock.Stop();
    }

    Screen Current => _index switch { 0 => _home, 1 => _library, _ => _settings };
    public override void OnShown() { foreach (var s in new Screen[] { _home, _library, _settings }) s.Host = Host; if (_body.Children.Count == 0) Show(0); }

    public void Show(int index)
    {
        _index = Math.Clamp(index, 0, 2);
        _body.Children.Clear();
        _body.Children.Add(Current);
        Current.OnShown();
        for (var i = 0; i < 3; i++) _tabs.Children[i].Classes.Set("current", i == _index);
        if (_index != 0) _backdrop(null); else _home.Rebuild();
        UpdateHints();
        Dispatcher.UIThread.Post(() => (SpatialFocus.Targets(Current).FirstOrDefault() ?? SpatialFocus.Targets(this).FirstOrDefault())?.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
    }

    public override bool OnNav(Nav nav)
    {
        if (nav is Nav.PreviousTab or Nav.NextTab) { Show((_index + (nav == Nav.NextTab ? 1 : 2)) % 3); return true; }
        if (nav == Nav.Back) { if (_index != 0) Show(0); return true; }
        return Current.OnNav(nav);
    }

    void UpdateStatus()
    {
        var battery = _state.S.System.Battery is { } b ? $"{b.Percent}%{(b.Charging ? " charging" : "")}     " : "";
        _status.Text = battery + DateTime.Now.ToString("t");
    }

    void UpdateHints()
    {
        _hints.Children.Clear();
        foreach (var (button, text) in (_body.Children.Count == 0 ? [] : Current.Hints).Append(("LB RB", "Switch page")))
        {
            var cap = new Border { Background = Ui.Brush("Raised"), CornerRadius = new(14), MinWidth = 28, Height = 28, Padding = new(8, 0), Child = new TextBlock { Text = button, FontSize = 16, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            var label = Ui.Text(text, "small"); label.VerticalAlignment = VerticalAlignment.Center;
            _hints.Children.Add(Ui.Line(8, cap, label));
        }
    }

    async void ShowNotice(string text)
    {
        _noticeTimer?.Cancel();
        var mine = _noticeTimer = new();
        _notice.Text = text;
        try { await Task.Delay(6000, mine.Token); _notice.Text = ""; } catch (OperationCanceledException) { }
    }
}
