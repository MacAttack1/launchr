using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nightglass.Contracts;
using Nightglass.Core.Device;
using Nightglass.Core.Infrastructure;
using Nightglass.Launcher.UI.Controls;
using Nightglass.Launcher.UI.Screens;
namespace Nightglass.Launcher.UI;

/// <summary>
/// The quick menu: a topmost window at the right edge, over the launcher, the desktop or a borderless game.
/// It never injects into games, so it is safe with anti-cheat, and exclusive-fullscreen games minimise when it opens.
/// </summary>
public sealed class QuickMenuWindow : Window
{
    readonly LauncherState _state;
    readonly ScreenHost _host;
    nint _before;

    public QuickMenuWindow(LauncherState state)
    {
        _state = state;
        Title = Product.Name + " quick menu";
        SystemDecorations = SystemDecorations.None; ShowInTaskbar = false; Topmost = true; CanResize = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        if (Motion.Still) Classes.Add("still");
        _host = new(state.S.Settings.InterfaceScale, fitWidth: false);
        _host.EmptyBack += CloseMenu;
        Content = new Border { Background = Ui.Brush("Panel"), BorderBrush = Ui.Brush("Edge"), BorderThickness = new(1.5, 0, 0, 0), Child = _host };
        KeyDown += (_, e) => { if (_host.Top is TextDialog t && t.OnPhysicalKey(e.Key, e.KeySymbol)) e.Handled = true; else if (ScreenHost.FromKey(e.Key) is { } n) { _host.Navigate(n); e.Handled = true; } };
        Deactivated += (_, _) => { if (IsVisible && !_busy && !state.S.Windows.OneAtATime) HideOnly(); };
    }
    bool _busy;
    public ScreenHost Host => _host;

    public void Toggle() { if (IsVisible) CloseMenu(); else Open(null); }

    public void Open(Func<LauncherState, Screen>? extra)
    {
        _before = _state.S.Windows.Foreground;
        _host.Clear();
        if (this.TheScreen() is { } screen)
        {
            var area = screen.Bounds;
            var width = Math.Min(area.Width, (int)(area.Height / 800.0 * 480 * _state.S.Settings.InterfaceScale));
            Position = new(area.Right - width, area.Y);
            (Width, Height) = (width / screen.Scaling, area.Height / screen.Scaling);
            if (Machine.Linux)
            {
                // Steam Deck's window system stretches a window over a game to the whole screen, so this one is as large and mostly clear.
                Position = area.Position; Width = area.Width / screen.Scaling;
                var panel = (Border)Content!; panel.Width = width / screen.Scaling; panel.HorizontalAlignment = HorizontalAlignment.Right;
            }
        }
        Show();
        _host.Push(new QuickScreen(_state, this));
        if (extra is not null) _host.Push(extra(_state));
        if (TryGetPlatformHandle()?.Handle is { } h) _state.S.Windows.Activate(h);
    }

    public void HideOnly() { Hide(); _host.Clear(); }
    public void CloseMenu() { HideOnly(); if (_before != 0) _state.S.Windows.Activate(_before); }

    sealed class QuickScreen : Screen
    {
        public QuickScreen(LauncherState st, QuickMenuWindow w)
        {
            Loaded += (_, _) => Build(st, w);
        }
        void Build(LauncherState st, QuickMenuWindow w)
        {
            var gaming = st.Mode == OperatingMode.Gaming;
            static Control Group(params Control?[] rows) => Ui.Glass(Ui.Stack(2, rows), 6);
            var rows = Ui.Stack(12);
            if (st.Running is { } g)
            {
                var name = Ui.Text(g.Title, "group"); name.Margin = new(20, 8, 20, 4);
                rows.Children.Add(Group(name, Ui.Button(Ui.IconText("play", T("Return to game")), () => { w.CloseMenu(); st.S.Windows.ShowGame(); }),
                    Ui.Button(Ui.IconText("x", T("Close game")), () => Host.Push(new ConfirmDialog(T("Close {0}?", g.Title), T("Save your progress in the game first."), (T("Close"), () => { w.CloseMenu(); st.Send(new StopGameRequest(false)); }, false), (T("Force it to close"), () => { w.CloseMenu(); st.Send(new StopGameRequest(true)); }, true), (T("Cancel"), null, false))))));
            }
            rows.Children.Add(Group(ControlRows.Volume(st), ControlRows.Brightness(st)));
            rows.Children.Add(Group(ControlRows.Profile(st, Host), ControlRows.Overlay(st, Host, 424), ControlRows.Display(st, Host), ControlRows.Network(st, RadioKind.WiFi, () => Host.Push(new WifiPanel(st))), ControlRows.Radio(st, RadioKind.Bluetooth)));
            rows.Children.Add(Group(
                ControlRows.Capture(st, () => { w._busy = true; w.Hide(); }, () => { w._busy = false; w.HideOnly(); if (w._before != 0) st.S.Windows.Activate(w._before); }),
                Ui.Button(Ui.IconText(gaming ? "monitor" : "gamepad-2", gaming ? T("Switch to Desktop Mode") : T("Return to Gaming Mode")), () => { w.HideOnly(); st.Send(new SwitchModeRequest(gaming ? OperatingMode.Desktop : OperatingMode.Gaming)); }),
                Ui.Button(Ui.IconText("power", T("Power")), () => Host.Push(new PowerDialog(st)))));
            var top = Ui.Split(Ui.Text(DateTime.Now.ToString("t"), "heading"), Ui.Line(10, Ui.Text(BatterySign.Say(st.S.System.Battery), "quiet"), new BatterySign(st.S.System.Battery, 26)));
            var dock = new DockPanel { Margin = new(20, 28, 20, 12), Width = 440 };
            DockPanel.SetDock(top, Dock.Top); top.Margin = new(20, 0, 20, 14);
            dock.Children.AddRange([top, new ScrollViewer { Content = rows }]);
            Content = dock;
        }
    }

    // The same Wi-Fi screen, narrowed to the panel.
    sealed class WifiPanel : Screen
    {
        public WifiPanel(LauncherState st) => _inner = new(st);
        readonly WifiScreen _inner;
        public override void OnShown()
        {
            if (Content is not null) return;
            _inner.Host = Host;
            if (_inner.Content is StackPanel p) { p.Width = 424; p.Margin = new(28); }
            Content = _inner;
        }
    }
}
