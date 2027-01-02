using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Controls;
using Nightglass.Launcher.UI.Screens;
namespace Nightglass.Launcher.UI;

/// <summary>
/// The main menu, which covers the screen with a column at the left, and the quick menu at the right edge: a topmost window over the
/// launcher, the desktop or a borderless game. It never injects into games, so it is safe with anti-cheat, and exclusive-fullscreen games
/// minimise when it opens.
/// </summary>
public sealed class QuickMenuWindow : Window
{
    readonly LauncherState _state;
    readonly ScreenHost _host;
    readonly Border _frame;
    nint _before, _game;

    public QuickMenuWindow(LauncherState state)
    {
        _state = state;
        Title = Product.Name + " menu";
        SystemDecorations = SystemDecorations.None; ShowInTaskbar = false; Topmost = true; CanResize = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        if (Motion.Still) Classes.Add("still");
        _host = new(state.S.Settings.InterfaceScale, fitWidth: false);
        _host.EmptyBack += CloseMenu;
        Content = _frame = new Border { Child = _host };
        // All windows of the launcher share one focus. A page behind the menu that is drawn anew takes it back for itself, so the menu keeps it.
        _host.GotFocus += (_, e) => _last = e.Source as Button;
        _host.LostFocus += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (IsVisible && _last is { } b && _host.Top is { } top && top.IsVisualAncestorOf(b) && b.IsEffectivelyEnabled && !SpatialFocus.Targets(top).Any(t => t.IsFocused) && !_host.IsKeyboardFocusWithin) b.Focus(Avalonia.Input.NavigationMethod.Directional);
        }, Avalonia.Threading.DispatcherPriority.Background);
        KeyDown += (_, e) => { if (_host.Top is TextDialog t && t.OnPhysicalKey(e.Key, e.KeySymbol)) e.Handled = true; else if (ScreenHost.FromKey(e.Key) is { } n) { _host.Navigate(n); e.Handled = true; } };
        Deactivated += (_, _) => { if (IsVisible && !_busy && !state.S.Windows.OneAtATime) HideOnly(); };
    }
    bool _busy;
    Button? _last;
    public ScreenHost Host => _host;
    public const double QuickWidth = 500;

    /// <summary>The main menu comes from the left: where to go, and the device itself. The quick menu comes from the right: what one changes during a game.</summary>
    public bool Main { get; private set; }
    /// <summary>Something in the launcher was chosen: a page, or what is opened on top of it. The number is the window of the game that was played.</summary>
    public event Action<int?, Action<ScreenHost>?, nint>? Wanted;
    public void Go(int? page, Action<ScreenHost>? more = null) { var game = GameWindow; HideOnly(); Wanted?.Invoke(page, more, game); }

    public void Toggle(bool main = false)
    {
        if (!IsVisible) Open(main);
        else if (Main == main) CloseMenu();
        else Fill(main, false); // straight from one to the other
    }

    /// <param name="power">The main menu begins with the choices for switching off.</param>
    public void Open(bool main = false, bool power = false)
    {
        if (!IsVisible) _before = _state.S.Windows.Foreground;
        // Also when a page of the launcher lies over the game, the way back leads to the game.
        if (_state.S.Windows.GameIn(_before) is not null) _game = _before;
        Fill(main, power);
    }

    void Fill(bool main, bool power)
    {
        Main = main;
        _host.Clear();
        if (this.TheScreen() is { } screen)
        {
            var area = screen.Bounds;
            var width = main ? area.Width : Math.Min(area.Width, (int)(area.Height / 800.0 * QuickWidth * _state.S.Settings.InterfaceScale));
            Position = new(area.Right - width, area.Y);
            (Width, Height) = (width / screen.Scaling, area.Height / screen.Scaling);
            if (Machine.Linux)
            {
                // Steam Deck's window system stretches a window over a game to the whole screen, so this one is as large and mostly clear.
                Position = area.Position; Width = area.Width / screen.Scaling;
                var panel = (Border)Content!; panel.Width = width / screen.Scaling; panel.HorizontalAlignment = main ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            }
        }
        _frame.Background = main ? Brushes.Transparent : QuickMenuScreen.Ground;
        Show();
        _host.Push(main ? new MainMenuScreen(_state, this, power) : new QuickMenuScreen(_state, this));
        if (TryGetPlatformHandle()?.Handle is { } h) _state.S.Windows.Activate(h);
    }

    public void HideOnly() { Hide(); _host.Clear(); }
    public void CloseMenu() { HideOnly(); if (_before != 0) _state.S.Windows.Activate(_before); }

    nint GameWindow => _game != 0 && _state.S.Windows.GameIn(_game) is not null ? _game : 0;
    public void Resume() { var game = GameWindow; HideOnly(); if ((game != 0 ? game : _before) is var to and not 0) _state.S.Windows.Activate(to); if (game == 0) _state.S.Windows.ShowGame(); }

    /// <summary>The game that is played, also one that was not started from LAUNCHR, and the way to end it. Null without a game.</summary>
    internal (string Title, Game? Known, Action<bool> Stop)? Played()
    {
        var all = _state.S.Library.Games;
        if (_state.Running is { } r) return (r.Title, all.FirstOrDefault(g => g.Key == r.Key), force => _state.Send(new StopGameRequest(force)));
        if (_state.Mode != OperatingMode.Gaming || GameWindow is not (not 0 and var window) || _state.S.Windows.GameIn(window) is not { } title) return null;
        return (title, all.FirstOrDefault(g => g.Title.Equals(title, StringComparison.OrdinalIgnoreCase)), force => _state.S.Windows.Close(window, force));
    }

    /// <summary>Takes a picture of the screen without the menu on it.</summary>
    internal Button Capture() => ControlRows.Capture(_state, () => { _busy = true; Hide(); }, () => { _busy = false; HideOnly(); if (_before != 0) _state.S.Windows.Activate(_before); });
}
