using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>
/// Squares in one row. The chosen one is the largest and always stands at the left edge, while the row moves past it.
/// At the top of the page they are small, and the game has the screen to itself, with its buttons below. Otherwise they
/// are large and stand in the middle, with a word on what A does below the chosen one, and a row of functions above.
/// </summary>
public sealed class ShelfHome : HomePage
{
    readonly bool _top;
    double Small => _top ? 84 : 176;
    double Large => _top ? 128 : 262;
    double Gap => _top ? 14 : 12;
    readonly TextBlock _name = Ui.Text("", "strong"), _title = Ui.Text("", "title"), _line = Ui.Paragraph("", 640);
    readonly StatsBar _stats = new();
    readonly ProgressPanel _progress;
    readonly Panel _body = new();
    readonly StackPanel _functions = Ui.Line(18);
    readonly TextBlock _function = Ui.Text("", "small");
    readonly Button _play, _more;
    StackPanel _tiles = new();
    readonly List<Viewbox> _boxes = [];
    Glide _strip = new(horizontal: true);
    int _at;

    public ShelfHome(LauncherState state, Action selected, bool atTop) : base(state, selected)
    {
        _top = atTop;
        _progress = new(state, _stats);
        _name.FontSize = atTop ? 22 : 27; _name.MaxWidth = 720;
        _title.MaxLines = 2; _title.MaxWidth = 760; _title.HorizontalAlignment = HorizontalAlignment.Left;
        _line.MaxLines = 2; _line.TextTrimming = TextTrimming.CharacterEllipsis; _line.Foreground = Ui.Brush("Canvas"); _line.Opacity = .85;
        _play = Ui.Button(Ui.IconText("play", ""), () => { if (Current is { } g) Play(g); }, "play"); _play.Background = Brushes.White; _play.MinWidth = 220; _play.Classes.Add("white");
        _more = Ui.Button(new Icon("sliders-horizontal", 24), () => { if (Current is { } g) Open(g); }, "solid"); _more.Width = _more.Height = 66; _more.Padding = default; _more.CornerRadius = new(33); _more.HorizontalContentAlignment = HorizontalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(_more, T("More"));
        foreach (var (icon, name, page) in Pages) Function(icon, name(), () => Go(page));
        Function("power", T("Power"), () => Host.Push(new PowerDialog(state, desktop: true)));
        Content = _body;
        Rebuild();
    }

    void Function(string icon, string name, Action go)
    {
        var b = Ui.Button(new Icon(icon, 27), go, "solid");
        b.Width = b.Height = 58; b.MinHeight = 58; b.Padding = default; b.CornerRadius = new(29); b.HorizontalContentAlignment = HorizontalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(b, name);
        b.GotFocus += (_, _) => { _function.Text = name; _functions.Opacity = 1; Choose(null); };
        b.LostFocus += (_, _) => { _function.Text = ""; _functions.Opacity = .6; };
        _functions.Children.Add(b);
    }

    public override void Rebuild()
    {
        var hadFocus = IsKeyboardFocusWithin;
        var place = _play.IsFocused ? 1 : _more.IsFocused ? 2 : _functions.IsKeyboardFocusWithin ? 3 : 0;
        var keep = (_tiles.Children.ElementAtOrDefault(_at)?.Tag as Game)?.Key;
        var games = Games();
        foreach (var c in new Control[] { _name, _title, _line, _stats, _progress, _functions, _function, _play, _more }) (c.Parent as Panel)?.Children.Remove(c);
        _body.Children.Clear(); _boxes.Clear();
        if (games.Count == 0)
        {
            Note(null); _at = 0; _tiles = new(); _body.Children.Add(Empty());
            if (!_top) { var bar = Functions(); bar.VerticalAlignment = VerticalAlignment.Top; _body.Children.Add(bar); }
            return;
        }
        _tiles = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gap, Margin = new(60, 8, 1100, 8), Height = Large + (_top ? 8 : 54) };
        foreach (var g in games) Tile(new Cover(g, State.Art, 262, 262, grey: !g.Installed) { CornerRadius = Sky.Round(26) }, g.Installed ? g.Title : $"{g.Title}, {Say(g)}", g.Installed ? T("Start") : T("Details"), () => Play(g), g);
        var all = Ui.Stack(8, new Icon("library-big", 74), Ui.Text(T("All games"), "strong")); all.VerticalAlignment = VerticalAlignment.Center;
        foreach (var c in all.Children) { c.HorizontalAlignment = HorizontalAlignment.Center; if (c is TextBlock t) t.FontSize = 27; }
        Tile(new Border { Width = 262, Height = 262, CornerRadius = Sky.Round(26), Background = Ui.Brush("Raised"), Child = all }, T("All games"), T("Open"), () => Go(Frame.Library), null);
        _strip = new(horizontal: true) { View = { Content = _tiles } };
        _at = Math.Max(0, games.FindIndex(g => g.Key == keep));

        if (_top)
        {
            var head = new Panel { Children = { _strip.View, _name } };
            _name.HorizontalAlignment = HorizontalAlignment.Left; _name.VerticalAlignment = VerticalAlignment.Top; _name.Margin = new(60 + Large + 18, 8 + Small + 12, 0, 0);
            var side = Ui.Stack(12, _title, _line, Ui.Line(14, _play, _more)); ((Control)side.Children[2]).Margin = new(0, 14, 0, 0); side.Margin = new(60, 0, 0, 24); side.VerticalAlignment = VerticalAlignment.Bottom;
            var foot = new Panel { Margin = new(60, 0, 0, 4), MinHeight = 82, Children = { _stats, _progress } };
            var page = new Grid { RowDefinitions = new("Auto,*,Auto") };
            Grid.SetRow(side, 1); Grid.SetRow(foot, 2);
            page.Children.AddRange([head, side, foot]);
            _body.Children.Add(page);
        }
        else
        {
            var row = new Panel { Children = { _strip.View, _name } };
            _name.HorizontalAlignment = HorizontalAlignment.Left; _name.VerticalAlignment = VerticalAlignment.Top; _name.Margin = new(60 + Large + 20, 8 + Large + 8, 0, 0);
            var foot = Ui.Stack(14, _line, new Panel { MinHeight = 82, Children = { _stats, _progress } }); foot.Margin = new(60, 10, 0, 0);
            var page = Ui.Stack(0, Functions(), row, foot);
            _body.Children.Add(page);
        }
        Describe();
        if (hadFocus && IsShown) Dispatcher.UIThread.Post(() => { if (place == 1) _play.Focus(NavigationMethod.Directional); else if (place == 2) _more.Focus(NavigationMethod.Directional); else if (place != 3) Take(); }, DispatcherPriority.Loaded);
    }

    Control Functions()
    {
        _functions.Opacity = .6; _functions.HorizontalAlignment = HorizontalAlignment.Left;
        _function.VerticalAlignment = VerticalAlignment.Center; _function.FontSize = 21;
        var p = Ui.Line(22, _functions, _function); p.Margin = new(60, 4, 0, 26);
        return p;
    }

    void Tile(Control picture, string name, string verb, Action go, Game? game)
    {
        var index = _tiles.Children.Count;
        var box = new Viewbox { Width = Small, Height = Small, Child = picture, Stretch = Stretch.Uniform };
        if (!Motion.Still) box.Transitions = [new DoubleTransition { Property = WidthProperty, Duration = TimeSpan.FromMilliseconds(150), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }, new DoubleTransition { Property = HeightProperty, Duration = TimeSpan.FromMilliseconds(150), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }];
        var rim = new Border { BorderBrush = Ui.Brush("Signal"), BorderThickness = new(3), CornerRadius = Sky.Round(_top ? 17 : 30), Margin = new(-5) }; rim.Classes.Add("rim");
        var whole = Ui.Stack(0, new Panel { Children = { box, rim } });
        if (!_top)
        {
            var word = Ui.Text(verb, "strong"); word.HorizontalAlignment = HorizontalAlignment.Center; word.Foreground = Ui.Brush("OnSignal");
            var bar = new Border { Height = 42, Background = Ui.Brush("Signal"), Child = word, Margin = new(-5, 2, -5, 0), CornerRadius = Sky.Round(8) }; bar.Classes.Add("rim"); word.VerticalAlignment = VerticalAlignment.Center;
            whole.Children.Add(bar);
        }
        var b = Ui.Button(whole, go, "bare");
        b.VerticalAlignment = VerticalAlignment.Top; b.Tag = game; b.ClipToBounds = false;
        Avalonia.Automation.AutomationProperties.SetName(b, name);
        b.GotFocus += (_, _) => { _at = index; Describe(); Choose(game); };
        _boxes.Add(box); _tiles.Children.Add(b);
    }

    void Describe()
    {
        for (var i = 0; i < _boxes.Count; i++) { _boxes[i].Width = _boxes[i].Height = i == _at ? Large : Small; _tiles.Children[i].Classes.Set("chosen", i == _at); }
        var g = _tiles.Children[_at].Tag as Game;
        Note(g);
        Dispatcher.UIThread.Post(() => _strip.To(_at * (Small + Gap)), DispatcherPriority.Loaded);
        _name.Text = g?.Title ?? (_top ? T("All games") : T("{0} games", Total));
        _title.Text = g?.Title ?? T("{0} games", Total); _title.FontSize = _title.Text.Length > 26 ? 40 : 54; _title.LineHeight = _title.FontSize * 1.2;
        _line.Text = g?.Description ?? ""; _line.IsVisible = _line.Text.Length > 0;
        ((TextBlock)((StackPanel)_play.Content!).Children[1]).Text = g?.Installed == false ? T("Details") : T("Play");
        _play.IsVisible = _more.IsVisible = g is not null;
        _stats.Opacity = g is null ? 0 : 1;
        if (g is not null) { _stats.Show(State, g); _progress.Show(g); }
    }

    void Take() => _tiles.Children.ElementAtOrDefault(_at)?.Focus(NavigationMethod.Directional);
    public override void Rise() { if (_tiles.Children.Count == 0) return; if (_tiles.IsKeyboardFocusWithin) _at = 0; Take(); }

    public override bool OnNav(Nav nav)
    {
        if (_tiles.Children.Count == 0) return base.OnNav(nav);
        if (_tiles.IsKeyboardFocusWithin)
        {
            if (nav is Nav.Left or Nav.Right) { var to = _at + (nav == Nav.Right ? 1 : -1); if (to >= 0 && to < _tiles.Children.Count) _tiles.Children[to].Focus(NavigationMethod.Directional); return true; }
            if (nav == Nav.Down && Current is { } g) { if (_top) _play.Focus(NavigationMethod.Directional); else Open(g); return true; }
            if (nav == Nav.Up && !_top) { _functions.Children[0].Focus(NavigationMethod.Directional); return true; }
            if (nav == Nav.Up) return false; // the tabs
        }
        else if (nav == Nav.Up && (_play.IsFocused || _more.IsFocused) || nav == Nav.Down && _functions.IsKeyboardFocusWithin) { Take(); return true; }
        else if (nav == Nav.Down && (_play.IsFocused || _more.IsFocused) && Current is { } game) { Open(game); return true; }
        return base.OnNav(nav);
    }
}
