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
/// The main menu at the left edge and the quick menu at the right one: a topmost window over the launcher, the desktop or a borderless game.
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
        Title = Product.Name + " menu";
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

    /// <summary>The main menu comes from the left: where to go, and the device itself. The quick menu comes from the right: what one changes during a game.</summary>
    public bool Main { get; private set; }
    /// <summary>A page of the launcher was chosen in the main menu.</summary>
    public event Action<int>? PageWanted;

    public void Toggle(bool main = false)
    {
        if (!IsVisible) Open(null, main);
        else if (Main == main) CloseMenu();
        else Fill(null, main); // straight from one to the other
    }

    public void Open(Func<LauncherState, Screen>? extra, bool main = false)
    {
        _before = _state.S.Windows.Foreground;
        Fill(extra, main);
    }

    void Fill(Func<LauncherState, Screen>? extra, bool main)
    {
        Main = main;
        _host.Clear();
        if (this.TheScreen() is { } screen)
        {
            var area = screen.Bounds;
            var width = Math.Min(area.Width, (int)(area.Height / 800.0 * 480 * _state.S.Settings.InterfaceScale));
            Position = new(main ? area.X : area.Right - width, area.Y);
            (Width, Height) = (width / screen.Scaling, area.Height / screen.Scaling);
            if (Machine.Linux)
            {
                // Steam Deck's window system stretches a window over a game to the whole screen, so this one is as large and mostly clear.
                Position = area.Position; Width = area.Width / screen.Scaling;
                var panel = (Border)Content!; panel.Width = width / screen.Scaling; panel.HorizontalAlignment = main ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            }
        }
        ((Border)Content!).BorderThickness = main ? new(0, 0, 1.5, 0) : new(1.5, 0, 0, 0);
        Show();
        _host.Push(main ? new MainScreen(_state, this) : new QuickScreen(_state, this));
        if (extra is not null) _host.Push(extra(_state));
        if (TryGetPlatformHandle()?.Handle is { } h) _state.S.Windows.Activate(h);
    }

    public void HideOnly() { Hide(); _host.Clear(); }
    public void CloseMenu() { HideOnly(); if (_before != 0) _state.S.Windows.Activate(_before); }

    static Control Group(params Control?[] rows) => Ui.Glass(Ui.Stack(2, rows), 6);
    static DockPanel Column(Control top, Control rows)
    {
        var dock = new DockPanel { Margin = new(20, 28, 20, 12), Width = 440 };
        DockPanel.SetDock(top, Dock.Top); top.Margin = new(20, 0, 20, 14);
        dock.Children.AddRange([top, new ScrollViewer { Content = rows }]);
        return dock;
    }
    /// <summary>The game that is played, also one that was not started from LAUNCHR, and the way out of it. Null without a game.</summary>
    Control? Game(ScreenHost host)
    {
        var (st, window) = (_state, _before);
        var title = st.Running?.Title; Action<bool> stop = force => st.Send(new StopGameRequest(force));
        if (title is null)
        {
            if (st.Mode != OperatingMode.Gaming || (title = st.S.Windows.GameIn(window)) is null) return null;
            stop = force => st.S.Windows.Close(window, force);
        }
        var name = Ui.Text(title, "group"); name.Margin = new(20, 8, 20, 4); name.TextTrimming = TextTrimming.CharacterEllipsis;
        return Group(name, Ui.Button(Ui.IconText("play", T("Return to game")), () => { CloseMenu(); st.S.Windows.ShowGame(); }),
            Ui.Button(Ui.IconText("x", T("Exit game")), () => host.Push(new ConfirmDialog(T("Exit {0}?", title), T("Save your progress in the game first."), (T("Exit"), () => { CloseMenu(); stop(false); }, false), (T("Force it to close"), () => { CloseMenu(); stop(true); }, true), (T("Cancel"), null, false)))));
    }
    static Control Clock(LauncherState st) => Ui.Split(Ui.Text(DateTime.Now.ToString("t"), "heading"), Ui.Line(10, Ui.Text(BatterySign.Say(st.S.System.Battery), "quiet"), new BatterySign(st.S.System.Battery, 26)));

    sealed class MainScreen : Screen
    {
        public MainScreen(LauncherState st, QuickMenuWindow w) => Loaded += (_, _) => { if (Content is null) Build(st, w); };
        void Build(LauncherState st, QuickMenuWindow w)
        {
            var gaming = st.Mode == OperatingMode.Gaming;
            var rows = Ui.Stack(12);
            if (w.Game(Host) is { } game) rows.Children.Add(game);
            Button Page(string icon, string text, int page) => Ui.Button(Ui.IconText(icon, text), () => { w.HideOnly(); w.PageWanted?.Invoke(page); });
            if (st.S.Settings.SetupDone)
            {
                var downloads = new ValueRow(T("Downloads"), "", icon: "download");
                downloads.Click += (_, _) => { w.HideOnly(); w.PageWanted?.Invoke(Frame.Downloads); };
                void Tell()
                {
                    var queue = st.S.Downloads;
                    downloads.Value = queue.Active is { } now ? ProgressPanel.Now(st, now).Share is { } f ? $"{Math.Floor(f * 100):0}%" : T("Starting") : queue.Items.Count(i => i.State is not Nightglass.Core.Downloads.DownloadState.Done) is var n and > 0 ? n.ToString() : "";
                }
                AttachedToVisualTree += (_, _) => { st.DownloadMoved -= Tell; st.DownloadMoved += Tell; Tell(); };
                DetachedFromVisualTree += (_, _) => st.DownloadMoved -= Tell;
                st.DownloadMoved += Tell; Tell();
                rows.Children.Add(Group(Page("house", T("Home"), Frame.Home), Page("library-big", T("Library"), Frame.Library), downloads, Page("store", T("Stores"), Frame.Stores), Page("settings", T("Settings"), Frame.Settings)));
            }
            rows.Children.Add(Group(
                Ui.Button(Ui.IconText("sliders-horizontal", T("Quick menu")), () => w.Toggle()),
                Ui.Button(Ui.IconText(gaming ? "monitor" : "gamepad-2", gaming ? T("Switch to Desktop Mode") : T("Return to Gaming Mode")), () => { w.HideOnly(); st.Send(new SwitchModeRequest(gaming ? OperatingMode.Desktop : OperatingMode.Gaming)); })));
            Button Power(string icon, string text, string title, PowerAction action) => Ui.Button(Ui.IconText(icon, text), () => PowerDialog.Ask(st, Host, title, action, text, w.HideOnly));
            rows.Children.Add(Group(Power("moon", T("Sleep"), T("Sleep?"), PowerAction.Sleep), Power("rotate-ccw", T("Restart"), T("Restart?"), PowerAction.Restart), Power("power", T("Shut down"), T("Shut down?"), PowerAction.ShutDown)));
            Content = Column(Clock(st), rows);
        }
    }

    sealed class QuickScreen : Screen
    {
        public override bool FromTop => true; // otherwise the chosen power mode
        public QuickScreen(LauncherState st, QuickMenuWindow w) => Loaded += (_, _) => { if (Content is null) Build(st, w); };
        void Build(LauncherState st, QuickMenuWindow w)
        {
            var volume = ControlRows.Volume(st);
            var capture = ControlRows.Capture(st, () => { w._busy = true; w.Hide(); }, () => { w._busy = false; w.HideOnly(); if (w._before != 0) st.S.Windows.Activate(w._before); });
            var wifi = ControlRows.Network(st, RadioKind.WiFi, () => Host.Push(new Narrow(new WifiScreen(st))), true);
            var bluetooth = ControlRows.Network(st, RadioKind.Bluetooth, () => Host.Push(new Narrow(new BluetoothScreen(st))), true);
            var network = Group(wifi, bluetooth);
            foreach (var row in new[] { wifi, bluetooth }) row.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) network.IsVisible = wifi.IsVisible || bluetooth.IsVisible; };
            var rows = Ui.Stack(12,
                Group(volume, ControlRows.Brightness(st)),
                ControlRows.PowerModes(st, Host),
                network,
                Group(ControlRows.Overlay(st, Host, 424), ControlRows.Display(st, Host), capture));
            if (w.Game(Host) is { } game) rows.Children.Insert(0, game);
            // The device's own volume buttons work while the menu is open.
            var look = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            look.Tick += (_, _) => volume?.Refresh?.Invoke();
            look.Start(); DetachedFromVisualTree += (_, _) => look.Stop(); AttachedToVisualTree += (_, _) => look.Start();
            Content = Column(Clock(st), rows);
        }
    }

    // The full-size pages for Wi-Fi and Bluetooth, narrowed to the panel.
    sealed class Narrow(Screen inner) : Screen
    {
        public override void OnShown()
        {
            if (Content is not null) return;
            inner.Host = Host;
            if (inner.Content is StackPanel p) { p.Width = 424; p.Margin = new(28); }
            Content = inner;
        }
    }
}
