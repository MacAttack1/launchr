using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Input;
using Nightglass.Core.Performance;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>
/// First start: one question per page. Steps that this device does not need are left out, every step can be skipped, and
/// the place is remembered, because installing a store or losing power must not start it over.
/// </summary>
public sealed class SetupScreen : Screen
{
    enum Step { Language, Internet, Look, Stores, QuickButton, Power, Done }
    readonly LauncherState _state;
    readonly List<Step> _steps;
    readonly Panel _question = new();
    readonly StackPanel _dots = Ui.Line(10), _hints = Ui.Line(26);
    readonly Lens _lens = new() { Width = 430, Height = 430 };
    readonly Panel _sign = new() { Width = 430, Height = 430 };
    readonly Button _next, _back;
    int _index;
    bool _learning;

    public override IReadOnlyList<(string, string)> Hints => _index == 0 ? [("A", T("Select"))] : [("A", T("Select")), ("B", T("Back"))];

    public SetupScreen(LauncherState state, int start)
    {
        _state = state;
        _steps = [.. Enum.GetValues<Step>().Where(s => s != Step.Power || state.S.System.Battery is not null)];
        _index = Math.Clamp(start, 0, _steps.Count - 1);
        _next = Ui.Button("", Next, "play"); _next.Background = Ui.Brush("Signal"); _next.MinWidth = 210; _next.HorizontalContentAlignment = HorizontalAlignment.Center;
        _back = Ui.Button("", Back, "solid"); _back.MinHeight = 66; _back.CornerRadius = Sky.Round(33); _back.Padding = new(28, 14);
        var name = new Mark(38, name: true);
        var top = Ui.Split(name, _dots); top.Margin = new(56, 34, 56, 0);
        var foot = Ui.Split(_hints, Ui.Line(14, _back, _next)); foot.Margin = new(56, 0, 56, 34);
        var body = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 64, Margin = new(56, 0, 56, 0) };
        var glass = new Panel { Children = { _lens, _sign }, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(_question, 1);
        body.Children.AddRange([glass, _question]);
        var dock = new DockPanel();
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
        dock.Children.AddRange([top, foot, body]);
        Content = dock;
        AttachedToVisualTree += (_, _) => { state.S.Session.Received += OnMessage; state.Relabelled += Show; };
        DetachedFromVisualTree += (_, _) => { state.S.Session.Received -= OnMessage; state.Relabelled -= Show; };
        Show();
    }
    public override void OnShown() => _state.ShowBehind(null, View.Sky);

    void Go(int index)
    {
        _index = Math.Clamp(index, 0, _steps.Count - 1);
        _state.S.Settings.SetupStep = _index; _state.S.SaveSettings();
        Show();
        // Pages with a list start in the list, the others on the button that moves on.
        Dispatcher.UIThread.Post(() => (SpatialFocus.Targets(_question).FirstOrDefault(b => b.Classes.Contains("chosen")) ?? (_steps[_index] is Step.Language or Step.Look or Step.Power or Step.QuickButton ? SpatialFocus.Targets(_question).FirstOrDefault() : null) ?? _next).Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
    }
    void Back() { if (_index > 0) Go(_index - 1); }
    void Next()
    {
        if (_steps[_index] != Step.Done) { Go(_index + 1); return; }
        _state.S.Settings.SetupDone = true; _state.S.Settings.SetupStep = 0; _state.S.SaveSettings();
        Host.Pop();
    }
    public override bool OnNav(Nav nav)
    {
        if (nav == Nav.Back) { Back(); return true; }
        return nav is Nav.PreviousTab or Nav.NextTab;
    }

    void Show()
    {
        var step = _steps[_index];
        var (icon, seed) = step switch { Step.Language => ("globe", "harbour light"), Step.Internet => ("wifi", "signal hill"), Step.Look => ("palette", "ringed evening"), Step.Stores => ("store", "night market"), Step.QuickButton => ("gamepad-2", "pines at dusk"), Step.Power => ("zap", "lantern coast"), _ => ("rocket", "open water") };
        _lens.Picture = NightScene.Get("setup " + seed, 640, 640);
        _sign.Children.Clear();
        _sign.Children.Add(new Border { Width = 124, Height = 124, CornerRadius = new(62), Background = new SolidColorBrush(Color.Parse("#73000010")), BorderBrush = Ui.Brush("Edge"), BorderThickness = new(1.5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = new Icon(icon, 60) { HorizontalAlignment = HorizontalAlignment.Center } });
        _dots.Children.Clear();
        for (var i = 0; i < _steps.Count; i++) { var d = new Border { Width = i == _index ? 34 : 10, Height = 10, CornerRadius = new(5), Background = Ui.Brush(i <= _index ? "Signal" : "Raised"), VerticalAlignment = VerticalAlignment.Center }; _dots.Children.Add(d); }
        _back.Content = T("Back"); _back.IsVisible = _index > 0;
        _next.Content = step == Step.Done ? T("Start playing") : T("Continue");
        _hints.Children.Clear();
        foreach (var (b, t) in Hints) _hints.Children.Add(Ui.Hint(b, t));
        _question.Children.Clear();
        var page = step switch { Step.Language => Language(), Step.Internet => Internet(), Step.Look => Look(), Step.Stores => Stores(), Step.QuickButton => QuickButton(), Step.Power => Power(), _ => Done() };
        page.VerticalAlignment = VerticalAlignment.Center;
        _question.Children.Add(page);
        _state.ShowBehind(null, View.Sky);
    }

    static StackPanel Page(string title, string? text, params Control?[] rest) => Ui.Stack(14, [Ui.Text(title, "heading"), text is null ? null : Ui.Paragraph(text, 640), .. rest]);

    /// <summary>A choice among a few. The chosen one is marked, and choosing keeps the focus where it is.</summary>
    static StackPanel Choices<TValue>(IEnumerable<(TValue Value, Control Label)> options, Func<TValue, bool> isChosen, Action<TValue> choose)
    {
        var list = Ui.Stack(6);
        list.Margin = new(0, 8, 0, 0);
        void Mark() { foreach (var b in list.Children.OfType<Button>()) { var on = isChosen((TValue)b.Tag!); b.Classes.Set("chosen", on); ((Grid)b.Content!).Children[1].IsVisible = on; } }
        foreach (var (value, label) in options)
        {
            var b = Ui.Button(Ui.Split(label, new Icon("check")), () => { choose(value); Mark(); });
            b.Tag = value;
            list.Children.Add(b);
        }
        Mark();
        return list;
    }

    Control Language() => Page(T("Choose your language"), Machine.Linux ? T("This is the language of {0}. Your games keep their own.", Product.Name) : T("This is the language of {0}. Windows and your games keep their own.", Product.Name),
        Choices(L.All.Select(l => (l.Code, (Control)Ui.Text(l.Name))), c => c == L.Current.Code, c =>
        {
            if (c == L.Current.Code) { Next(); return; }
            _state.UseLanguage(c); // rewrites this page
            Dispatcher.UIThread.Post(() => SpatialFocus.Targets(_question).FirstOrDefault(b => b.Tag as string == c)?.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
        }));

    Control Internet()
    {
        var online = _state.S.System.Online;
        var place = new Panel();
        void List()
        {
            var wifi = new WifiScreen(_state) { Host = Host };
            wifi.Joined += () => _state.Tell(T("You are online"));
            if (wifi.Content is StackPanel p) { p.Children.RemoveAt(0); p.Width = double.NaN; p.Margin = default; p.HorizontalAlignment = HorizontalAlignment.Stretch; ((ScrollViewer)p.Children[^1]).MaxHeight = 290; }
            place.Children.Clear(); place.Children.Add(wifi);
        }
        if (online) { var other = Ui.Button(Ui.IconText("wifi", T("Use another network")), List, "solid"); other.HorizontalAlignment = HorizontalAlignment.Left; place.Children.Add(other); } else List();
        return Page(online ? T("You are online") : T("Connect to the internet"), online ? T("This device already has a connection.") : T("Stores, artwork and updates need it. A network cable works too."), place);
    }

    Control Look()
    {
        // Two rows of them; the rest is in Settings.
        var grid = new WrapPanel();
        foreach (var k in _looks)
        {
            var b = ThemesScreen.Card(k, k.Id == Sky.Current.Theme.Id, 176, () =>
            {
                if (k.Id == Sky.Current.Theme.Id) { Next(); return; }
                _state.UseTheme(k); // rewrites this page
                Dispatcher.UIThread.Post(() => SpatialFocus.Targets(_question).FirstOrDefault(x => x.Tag as string == k.Id)?.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
            });
            grid.Children.Add(b);
        }
        return Page(T("Choose a theme"), T("Colours, shapes and background of the whole interface. Settings has more, and lets you make your own."), grid);
    }
    static readonly Nightglass.Core.Themes.Theme[] _looks = [.. Nightglass.Core.Themes.BuiltInThemes.Colours.Take(3), .. Nightglass.Core.Themes.BuiltInThemes.Consoles.Where(t => t.Id is "PS5" or "PS4" or "PS3" or "PS2" or "XboxSeries" or "Xbox360")];
    static TextBlock Centered(string text) { var t = Ui.Text(text); t.VerticalAlignment = VerticalAlignment.Center; return t; }
    Control Stores() => Page(T("Add your game libraries"), null, new ScrollViewer { Content = new StoresPanel(_state, 316, compact: true), MaxHeight = 530 });

    TextBlock? _learned;
    bool Own => _state.S.System.ExtraButtons.Any(b => b.Button == KnownPads.LegionL);
    Control QuickButton()
    {
        _learned = Ui.Paragraph(Machine.Linux ? "" : Own ? T("Holding Legion L switches between Gaming and Desktop Mode.") : T("Holding the guide button always works as well."), 640);
        var set = BindingSet.Load(_state.S.Paths.Bindings);
        var own = set.Bindings.Where(b => b.Action == SystemAction.QuickMenu).Select(ButtonsScreen.Describe).ToList();
        if (own.Count > 0) _learned.Text = T("Now: {0}", string.Join(" / ", own.Take(3)));
        var learn = Ui.Button(Ui.IconText("gamepad-2", T("Choose a button")), () => { _learning = true; _learned.Text = T("Press the button now. Waiting 8 seconds."); _state.Send(new LearnButtonRequest()); }, "solid");
        learn.HorizontalAlignment = HorizontalAlignment.Left;
        return Page(T("Pick a quick menu button"), T("The quick menu holds volume, brightness, the power profile, Wi-Fi and Bluetooth, also during a game. If your device has a spare button, use it for this."), learn, _learned);
    }

    void OnMessage(SessionMessage m) => Dispatcher.UIThread.Post(() =>
    {
        if (m is not ButtonLearned l || !_learning || _learned is null) return;
        _learning = false;
        if (l.ButtonId is null) { _learned.Text = T("No button was seen. You can try again or continue without one."); return; }
        if (ButtonsScreen.UsedByGames(l.ButtonId)) { _learned.Text = T("Games use that button. Choose another."); return; }
        var set = BindingSet.Load(_state.S.Paths.Bindings);
        set.Bindings.RemoveAll(b => b.Buttons is [var only] && only == l.ButtonId && b.Press == PressKind.Tap);
        set.Bindings.Add(new(SystemAction.QuickMenu, [l.ButtonId], PressKind.Tap));
        JsonStore.Save(_state.S.Paths.Bindings, set);
        _state.Send(new ReloadBindingsRequest());
        _learned.Text = T("{0} is set.", l.DisplayName);
    });

    Control Power()
    {
        PerformanceProfile? none = null;
        return Page(T("Battery or speed?"), T("Sets how hard the processor works. You can switch at any time in the quick menu."),
            Choices(ControlRows.Profiles(_state.S.System).Select(p => ((PerformanceProfile?)p, (Control)Ui.Text(ControlRows.NameOf(_state.S.System, p)))).Prepend((none, Ui.Text(Words.Usual))).Select(x => (new Choice(x.Item1), x.Item2)),
                c => c.Value == _state.S.System.ActiveProfile, c =>
                {
                    if (c.Value is { } p) { if (!_state.S.System.ApplyProfile(p)) _state.Tell(Words.ProfileRefused); } else _state.S.System.RestoreOriginalPower();
                    _state.S.Settings.Profile = c.Value; _state.S.SaveSettings();
                }));
    }
    sealed record Choice(PerformanceProfile? Value);

    Control Done()
    {
        var games = _state.S.Library.Games.Count;
        Control Line(string icon, string text) { var t = Ui.Paragraph(text, 560); t.Foreground = Ui.Brush("Canvas"); return Ui.Line(16, new Icon(icon, 26) { Foreground = Ui.Brush("Signal") }, t); }
        return Page(T("Everything is ready"), games == 0 ? T("Install a game in one of your stores and it appears on Home by itself.") : games == 1 ? T("1 game is waiting for you.") : T("{0} games are waiting for you.", games),
            Ui.Stack(16, Line("sliders-horizontal", Own ? T("Legion L, at the top left of the screen, opens the main menu, also to exit a game. Legion R, at the top right, opens the quick menu.") : T("The guide button opens the main menu, also in a game. Guide and A together, or View and Menu held, open the quick menu.")), Line("monitor", T("Desktop Mode is in the main menu, or press Ctrl+Alt+Shift+D.")), Line("refresh-cw", T("When an update is ready, the next restart installs it."))));
    }
}
