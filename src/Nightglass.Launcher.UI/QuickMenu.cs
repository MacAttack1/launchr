using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nightglass.Core.Device;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Performance;
using Nightglass.Launcher.UI.Controls;
using Nightglass.Launcher.UI.Screens;
namespace Nightglass.Launcher.UI;

/// <summary>What one changes during a game, on pages behind a rail of signs at the left edge. It opens on the page about performance.</summary>
sealed class QuickMenuScreen : Screen
{
    const double Rail = 68, Inner = QuickMenuWindow.QuickWidth - Rail - 44;
    /// <summary>Deep indigo, and the theme's own panel where its letters are dark.</summary>
    public static IBrush Ground => Sky.Current.Light ? Ui.Brush("Panel") : new LinearGradientBrush { StartPoint = RelativePoint.TopLeft, EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#FA2F2C56"), 0), new(Color.Parse("#FA393A6C"), 1) } };

    readonly LauncherState _st;
    readonly QuickMenuWindow _w;
    readonly StackPanel _rail = Ui.Stack(0);
    readonly ScrollViewer _page = new();
    readonly TextBlock _title = Ui.Text("", "heading");
    readonly (string Icon, string Name, Func<Control?[]> Rows)[] _tabs;
    int _tab = -1;
    public override bool FromTop => true;
    public override Button? Opening => SpatialFocus.Targets(_page).FirstOrDefault();

    public QuickMenuScreen(LauncherState st, QuickMenuWindow w)
    {
        (_st, _w) = (st, w);
        _tabs = [("bell", T("Notifications"), Notes), ("users", T("Friends"), FriendsPage), ("settings", T("Quick settings"), Settings), ("zap", T("Performance"), Performance), ("music", T("Music"), Music), ("circle-help", T("Help"), Help), ("plug", T("Extras"), Extras)];
        for (var i = 0; i < _tabs.Length; i++)
        {
            var index = i;
            var b = Ui.Button(new Icon(_tabs[i].Icon, 27), () => { Turn(index); Opening?.Focus(NavigationMethod.Directional); }, "rail");
            b.GotFocus += (_, e) => { if (e.NavigationMethod == NavigationMethod.Directional) Turn(index); };
            AutomationProperties.SetName(b, _tabs[i].Name); _rail.Children.Add(b);
        }
        _rail.VerticalAlignment = VerticalAlignment.Center;
        var rail = new Border { Width = Rail, Background = new SolidColorBrush(Color.Parse(Sky.Current.Light ? "#18000000" : "#70101B33")), Child = _rail };
        _title.Margin = new(22, 26, 22, 12); _title.FontSize = 32;
        var right = new DockPanel(); DockPanel.SetDock(_title, Dock.Top); DockPanel.SetDock(rail, Dock.Left);
        right.Children.AddRange([_title, _page]);
        var dock = new DockPanel { Children = { rail, right } };
        Content = dock;
        AttachedToVisualTree += (_, _) => { if (_tab < 0) Turn(3); };
        // The device's own volume buttons work while the menu is open.
        var look = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        look.Tick += (_, _) => _look?.Invoke();
        AttachedToVisualTree += (_, _) => look.Start(); DetachedFromVisualTree += (_, _) => { look.Stop(); _limitSoon.Stop(); };
        _limitSoon.Tick += (_, _) => { _limitSoon.Stop(); Change(GraphicsSetting.FrameLimit, _limit); };
    }
    Action? _look;

    void Turn(int tab, bool again = false)
    {
        if (_tab == tab && !again) return;
        _tab = tab; _look = null;
        for (var i = 0; i < _rail.Children.Count; i++) _rail.Children[i].Classes.Set("chosen", i == tab);
        _title.Text = _tabs[tab].Name;
        var at = again ? SpatialFocus.Targets(_page).ToList().FindIndex(b => b.IsFocused) : -1;
        var rows = Ui.Stack(0, _tabs[tab].Rows()); rows.Margin = new(0, 0, 0, 30);
        foreach (var b in rows.Children.OfType<Button>()) { b.Padding = new(22, 12); b.CornerRadius = default; }
        _page.Content = rows; if (!again) _page.Offset = default;
        if (at >= 0) { _page.UpdateLayout(); var all = SpatialFocus.Targets(_page).ToList(); if (all.Count > 0) all[Math.Min(at, all.Count - 1)].Focus(NavigationMethod.Directional); }
    }

    public override bool OnNav(Nav nav)
    {
        if (nav is Nav.PreviousTab or Nav.NextTab) { var inside = _page.IsKeyboardFocusWithin; Turn((_tab + (nav == Nav.NextTab ? 1 : _tabs.Length - 1)) % _tabs.Length); if (!inside || Opening is not { } f) _rail.Children[_tab].Focus(NavigationMethod.Directional); else f.Focus(NavigationMethod.Directional); return true; }
        if (_rail.IsKeyboardFocusWithin)
        {
            if (nav is Nav.Up or Nav.Down) SpatialFocus.Move(_rail, nav);
            else if (nav == Nav.Right) Opening?.Focus(NavigationMethod.Directional);
            return nav is Nav.Up or Nav.Down or Nav.Left or Nav.Right;
        }
        if (nav == Nav.Left && SpatialFocus.Targets(_page).FirstOrDefault(b => b.IsFocused) is not ValueRow { Adjust: not null })
        {
            if (!SpatialFocus.Move(_page, nav)) _rail.Children[_tab].Focus(NavigationMethod.Directional);
            return true;
        }
        if (nav is Nav.Up or Nav.Down) { if (!SpatialFocus.Move(_page, nav) && nav == Nav.Up) _page.Offset = default; return true; }
        return false;
    }

    static Border Line() => new() { Height = 1, Margin = new(22, 6), Background = Ui.Brush("Track") };
    static TextBlock Say(string text, double above = 0) { var t = Ui.Text(text, "quiet", "small"); t.TextWrapping = TextWrapping.Wrap; t.Margin = new(22, above, 22, 8); return t; }
    static Button Row(string icon, string text, Action go) => Ui.Button(Ui.IconText(icon, text), go);

    // ---- Performance ----
    Control?[] Performance()
    {
        var s = _st.S.Settings;
        var rows = new List<Control?> { Battery(), Line(), OverlayLevel(), Line(), ControlRows.PowerModes(_st, Host, flat: true), Line() };
        var basic = Ui.Button(s.PerformanceBasic ? T("Advanced view") : T("Basic view"), () => { s.PerformanceBasic ^= true; _st.S.SaveSettings(); Turn(3, again: true); }, "solid");
        var place = new Border { Margin = new(22, 6), Child = basic }; rows.Add(place);
        if (s.PerformanceBasic) return [.. rows];
        rows.Add(Line());
        var head = Ui.Text(T("Performance settings"), "strong"); head.Margin = new(22, 12, 22, 4); rows.Add(head);
        if (_st.RunningGame is { } game)
        {
            rows.Add(Say(_st.OwnProfile ? T("Using the profile of {0}", game.Title) : T("Using default profile")));
            rows.Add(new SwitchRow(T("Own power profile for this game"), _st.OwnProfile, on => { _st.UseOwnProfile(on); Turn(3, again: true); }, "gamepad-2"));
        }
        else rows.Add(Say(T("Using default profile")));
        rows.AddRange(Driver());
        return [.. rows];
    }

    Control Battery()
    {
        var b = _st.S.System.Battery;
        var left = Ui.Line(12, new BatterySign(b, 34)); 
        if (b is not null) left.Children.Add(new TextBlock { Text = $"{b.Percent}%", FontSize = 38, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        Control right = b is null ? Ui.Text(T("Plugged in"), "quiet")
            : Ui.Stack(0, b.Charging ? Right(T("Charging"), "strong") : b.Remaining is { } r ? Right(T("{0} h {1} min", (int)r.TotalHours, r.Minutes), "strong") : null, b.Charging ? b.Watts is { } w ? Right($"{Math.Abs(w):0} W", "quiet", "small") : null : b.Remaining is null ? null : Right(T("remaining"), "quiet", "small"));
        var g = Ui.Split(left, right); g.Margin = new(22, 4, 22, 8); AutomationProperties.SetName(g, BatterySign.Say(b));
        return g;
        static TextBlock Right(string text, params string[] classes) { var t = Ui.Text(text, classes); t.HorizontalAlignment = HorizontalAlignment.Right; return t; }
    }

    Control OverlayLevel()
    {
        var s = _st.S.Settings;
        int Now() => s.ShowPerformanceOverlay ? Overlay.PresetOf(s) ?? 0 : 0;
        ValueRow row = null!;
        void Show() { row.Percent = Now() * 25; row.Value = !s.ShowPerformanceOverlay ? T("Off") : Overlay.Summary(s); }
        row = new ValueRow(T("Performance overlay level"), "", bar: true, marks: [T("Off"), "1", "2", "3", "4"])
        {
            Step = 25,
            Adjust = d =>
            {
                var level = Math.Clamp((int)Math.Round((row.Percent + d) / 25), 0, 4);
                if (level == Now() && (level > 0 || !s.ShowPerformanceOverlay)) return;
                s.ShowPerformanceOverlay = level > 0;
                if (level > 0) { s.OverlayLevel = level; s.OverlayItems = null; }
                _st.S.SaveSettings(); _st.Raise(); Show();
            }
        };
        row.Click += (_, _) => { s.ShowPerformanceOverlay ^= true; _st.S.SaveSettings(); _st.Raise(); Show(); };
        Show();
        return row;
    }

    readonly DispatcherTimer _limitSoon = new() { Interval = TimeSpan.FromMilliseconds(450) };
    int _limit;
    /// <summary>What the graphics driver can do. Asking it takes a moment, so the rows show what was known last, and are filled in then.</summary>
    Control?[] Driver()
    {
        var now = _st.Graphics;
        var (wait, none) = (T("Asking the graphics driver"), now?.Driver == false ? T("Needs a graphics driver from AMD") : T("Your graphics driver does not offer this"));
        string Why(bool there) => there ? "" : now is null ? _asked ? T("The graphics driver did not answer") : wait : none;
        var most = Math.Max(now?.LeastLimit + 5 ?? 35, Math.Min(now?.MostLimit ?? 60, _st.S.System.CurrentDisplayMode?.RefreshRate ?? now?.MostLimit ?? 60)); var least = now?.LeastLimit ?? 30;
        var limit = now?.FrameLimit;
        ValueRow slider = null!;
        void Tell(int fps) { slider.Value = fps > 0 ? T("{0} FPS", fps) : T("Off"); slider.Percent = fps > 0 ? (fps - least) * 100.0 / (most - least) : 100; }
        slider = new ValueRow(T("Frame limit"), "", bar: true, icon: "chart-no-axes-column", marks: [least.ToString(), most.ToString()])
        {
            IsEnabled = limit is not null, Step = Math.Max(1, (int)Math.Ceiling(500.0 / (most - least))),
            Adjust = d => { var fps = Math.Clamp((int)Math.Round((least + (slider.Percent + d) / 100 * (most - least)) / 5) * 5, least, most); _limit = fps; Tell(fps); free.On = false; _limitSoon.Stop(); _limitSoon.Start(); }
        };
        Tell(limit ?? 0);
        free = new SwitchRow(T("Disable frame limit"), limit is null or 0, on => { _limitSoon.Stop(); _limit = on ? 0 : Math.Min(60, most); Tell(_limit); Change(GraphicsSetting.FrameLimit, _limit); }, "rows-3", Why(limit is not null)) { IsEnabled = limit is not null };
        var vrr = new SwitchRow(T("Enable VRR"), now?.Vrr == true, on => Change(GraphicsSetting.Vrr, on ? 1 : 0), "activity", now is { Driver: true, Vrr: null } ? T("The screen cannot do this") : Why(now?.Vrr is not null)) { IsEnabled = now?.Vrr is not null };
        var hdr = new SwitchRow(T("Enable HDR"), now?.Hdr == true, on => Change(GraphicsSetting.Hdr, on ? 1 : 0), "sun", now is null ? Why(false) : now.Hdr is null ? T("The screen cannot do this") : "") { IsEnabled = now?.Hdr is not null };
        var tear = new ValueRow(T("Allow tearing"), now?.Tearing switch { Tearing.Allowed => T("On"), Tearing.Never => T("Off"), null => "–", _ => T("The game decides") }, icon: "wind") { IsEnabled = now?.Tearing is not null };
        tear.Click += (_, _) => Host.Push(new PickerDialog(T("Allow tearing"), new[] { (T("The game decides"), Tearing.GameDecides), (T("On"), Tearing.Allowed), (T("Off"), Tearing.Never) }.Select(o => (o.Item1, o.Item2 == now?.Tearing, (Action)(() => Change(GraphicsSetting.Tearing, (int)o.Item2))))));
        if (!_asking && !_asked) Ask(null, 0);
        return [slider, free, Line(), vrr, hdr, tear];
    }
    SwitchRow free = null!;
    bool _asking, _asked;
    void Change(GraphicsSetting what, int value) => Ask(what, value);
    readonly Queue<(GraphicsSetting?, int)> _wishes = [];
    async void Ask(GraphicsSetting? what, int value)
    {
        _wishes.Enqueue((what, value));
        if (_asking) return;
        _asking = true;
        while (_wishes.TryDequeue(out var wish))
        {
            var answer = await _st.S.System.GraphicsAsync(wish.Item1, wish.Item2);
            if (answer is null && wish.Item1 is not null) _st.Tell(T("The graphics driver did not accept that.")); else if (answer is not null) _st.Graphics = answer;
        }
        (_asking, _asked) = (false, true);
        // Later, because an answer that comes at once would arrive while the page is still being put together.
        Dispatcher.UIThread.Post(() => { if (_tab == 3 && !_limitSoon.IsEnabled && _rail.IsAttachedToVisualTree()) Turn(3, again: true); });
    }

    // ---- The other pages ----
    Control?[] Notes()
    {
        var all = _st.Notes;
        if (all.Count == 0) return [Say(T("Nothing new. What LAUNCHR tells you is kept here until the device restarts."))];
        var rows = new List<Control?> { Row("trash", T("Clear all"), () => { _st.ClearNotes(); Turn(0, again: true); _rail.Children[0].Focus(NavigationMethod.Directional); }), Line() };
        foreach (var (when, text) in all.Reverse()) { var t = Ui.Text(text); t.TextWrapping = TextWrapping.Wrap; rows.Add(new Border { Margin = new(22, 8), Child = Ui.Stack(2, Ui.Text(when.ToString("t"), "quiet", "small"), t) }); }
        return [.. rows];
    }

    Control?[] FriendsPage() =>
    [
        Say(Friends.Installed(_st) ? T("Friends and chat open in Discord, inside LAUNCHR.") : T("Friends and chat use Discord. It is optional, and everything else works without it.")),
        Row("users", Friends.Installed(_st) ? T("Open Discord") : T("Connect Discord"), () => Friends.Open(_st, _w, Host))
    ];

    Control?[] Settings()
    {
        var volume = ControlRows.Volume(_st);
        _look = () => volume?.Refresh?.Invoke();
        return [volume, ControlRows.Brightness(_st), Line(),
            ControlRows.Network(_st, RadioKind.WiFi, () => Host.Push(new Narrow(new WifiScreen(_st))), true), ControlRows.Network(_st, RadioKind.Bluetooth, () => Host.Push(new Narrow(new BluetoothScreen(_st))), true),
            ControlRows.Display(_st, Host), Line(), _w.Capture(), Row("settings", T("All settings"), () => _w.Go(Frame.Settings))];
    }

    Control?[] Music()
    {
        var head = Ui.Text(Words.PlayingNow, "strong"); head.Margin = new(22, 12, 22, 6);
        var title = Ui.Text(T("Nothing is playing")); title.TextWrapping = TextWrapping.Wrap; title.Margin = new(22, 0);
        var by = Say("");
        var busy = false; Action look = () => { };
        Button Key(string icon, string name, MediaStep step) { var b = Ui.Button(new Icon(icon, 26) { HorizontalAlignment = HorizontalAlignment.Center }, async () => { await _st.S.System.MediaAsync(step); await Task.Delay(350); look(); }, "solid"); b.Width = 92; AutomationProperties.SetName(b, name); return b; }
        var (back, play, next) = (Key("skip-back", T("Previous"), MediaStep.Previous), Key("play", T("Play or pause"), MediaStep.PlayPause), Key("skip-forward", T("Next"), MediaStep.Next));
        var keys = Ui.Line(10, back, play, next); keys.Margin = new(22, 8); keys.IsVisible = false;
        look = Look;
        async void Look()
        {
            if (busy) return;
            busy = true;
            try
            {
                var now = await _st.S.System.PlayingAsync();
                title.Text = now?.Title ?? T("Nothing is playing"); by.Text = now is null ? T("Start music in any program, also in the background. Its buttons then appear here.") : string.Join(", ", new[] { now.Artist, now.Program }.Where(t => t != ""));
                keys.IsVisible = now is not null; if (now is not null) play.Content = new Icon(now.Playing ? "pause" : "play", 26) { HorizontalAlignment = HorizontalAlignment.Center };
            }
            finally { busy = false; }
        }
        var n = 0; _look = () => { if (++n % 5 == 0) Look(); };
        Look();
        return [MusicRows.Loudness(_st), Line(), head, title, by, keys];
    }

    Control?[] Help()
    {
        var rows = new List<Control?>();
        foreach (var (keys, does) in ButtonsScreen.Overview(_st)) { var t = Ui.Text(does); t.TextWrapping = TextWrapping.Wrap; rows.Add(new Border { Margin = new(22, 7), Child = Ui.Stack(1, Ui.Text(keys, "quiet", "small"), t) }); }
        rows.Add(Line());
        rows.Add(Row("gamepad-2", T("Change buttons"), () => _w.Go(null, h => h.Push(new ButtonsScreen(_st)))));
        rows.Add(Row("info", T("System information"), () => _w.Go(null, h => h.Push(new SystemInfoScreen(_st)))));
        rows.Add(Say(T("If something does not work, System information can save a report for you."), 6));
        return [.. rows];
    }

    Control?[] Extras() =>
    [
        Row("palette", T("Theme"), () => _w.Go(null, h => h.Push(new ThemesScreen(_st)))),
        Row("activity", T("Performance overlay"), () => Host.Push(new OverlayScreen(_st, QuickMenuWindow.QuickWidth - 56))),
        Machine.Linux ? null : Row("rocket", T("Programs that start in Gaming Mode"), () => _w.Go(null, h => h.Push(new StartupScreen(_st)))),
        Machine.Linux ? null : Row("trash", T("Windows' extra apps"), () => _w.Go(null, h => h.Push(new ExtrasScreen(_st)))),
        Row("refresh-cw", T("Updates"), () => _w.Go(null, h => h.Push(new UpdatesScreen(_st))))
    ];

    // The full-size pages for Wi-Fi and Bluetooth, narrowed to the panel.
    sealed class Narrow(Screen inner) : Screen
    {
        public override void OnShown()
        {
            if (Content is not null) return;
            inner.Host = Host;
            if (inner.Content is StackPanel p) { p.Width = QuickMenuWindow.QuickWidth - 56; p.Margin = new(28); }
            Content = inner;
        }
    }
}
