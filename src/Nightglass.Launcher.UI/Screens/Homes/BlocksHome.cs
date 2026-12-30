using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>A few words over the glass clock. The first leads to the games, which stand in rows like things on a shelf.</summary>
public sealed class BlocksHome : HomePage
{
    readonly Wheel _menu;
    readonly Glide _scroll = new(horizontal: false);
    readonly WrapPanel _shelf = new() { Margin = new(64, 26, 40, 160) };
    readonly TextBlock _name = Ui.Text("", "strong"), _detail = Ui.Text("", "quiet");
    readonly DockPanel _browser;
    protected override bool Quiet => _inside;
    string? _key;
    bool _inside;

    public override IReadOnlyList<(string, string)> Hints => _inside ? [.. base.Hints, ("B", T("Back"))] : base.Hints;

    public BlocksHome(LauncherState state, Action selected) : base(state, selected)
    {
        _menu = new(d => (0, 280 + d * 56, d == 0 ? 1.18 : 1, d == 0 ? 1 : Math.Abs(d) > 6 ? 0 : .62)) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new(850, 0, 0, 0) };
        _name.FontSize = 30; _name.Foreground = Ui.Brush("Signal"); _name.HorizontalAlignment = _detail.HorizontalAlignment = HorizontalAlignment.Right;
        var head = Ui.Stack(2, _name, _detail); head.Margin = new(56, 0, 60, 4); head.MinHeight = 66;
        _browser = new DockPanel { IsVisible = false }; DockPanel.SetDock(head, Dock.Top);
        _scroll.View.Content = _shelf;
        _browser.Children.AddRange([head, _scroll.View]);
        Content = new Panel { Children = { _menu, _browser } };
        SizeChanged += (_, e) => _menu.Margin = new(e.NewSize.Width * .36 + 389, 0, 0, 0); // beside the clock in the background
        Menu(0); Shelf();
    }

    void Menu(int at)
    {
        Button Word(string text, Action go) { var t = Ui.Text(text); t.FontSize = 27; var b = Ui.Button(t, go, "bare"); b.Height = 44; return b; }
        List<Button> all = [Word(T("Games"), Enter), .. Pages.Select(p => Word(p.Page == Frame.Settings ? T("System settings") : p.Name(), () => Go(p.Page))), Word(T("Power"), () => Host.Push(new PowerDialog(State, desktop: true)))];
        _menu.Fill(all, at);
    }

    void Shelf()
    {
        _shelf.Children.Clear();
        foreach (var g in Games(60))
        {
            var cover = new Cover(g, State.Art, 132, 132, grey: !g.Installed) { CornerRadius = default };
            // A second face makes a box of it.
            var side = new Avalonia.Controls.Shapes.Polygon { Points = [new(0, 0), new(18, -12), new(18, 118), new(0, 132)], Fill = new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#66FFFFFF"), 0), new(Color.Parse("#1AFFFFFF"), 1) } }, Margin = new(132, 0, 0, 0) };
            var lid = new Avalonia.Controls.Shapes.Polygon { Points = [new(0, 0), new(18, -12), new(150, -12), new(132, 0)], Fill = new SolidColorBrush(Color.Parse("#73FFFFFF")) };
            var rim = new Border { BorderBrush = Ui.Brush("Signal"), BorderThickness = new(3), Margin = new(-6) }; rim.Classes.Add("rim");
            var b = Ui.Button(new Panel { Width = 150, Height = 132, ClipToBounds = false, Children = { lid, side, new Panel { Width = 132, HorizontalAlignment = HorizontalAlignment.Left, Children = { cover, rim } } } }, () => Play(g), "bare", "cover");
            b.Tag = g; b.Margin = new(12, 22, 26, 16);
            Avalonia.Automation.AutomationProperties.SetName(b, $"{g.Title}, {Say(g)}");
            b.GotFocus += (_, _) => { _key = g.Key; Describe(g); Choose(g); Dispatcher.UIThread.Post(() => _scroll.To(b.Bounds.Y - 150), DispatcherPriority.Loaded); };
            b.Classes.Set("chosen", g.Key == _key);
            _shelf.Children.Add(b);
        }
        if (_shelf.Children.Count > 0) return;
        var stores = Ui.Button(Ui.IconText("store", T("Choose your stores")), () => Go(Frame.Stores), "solid");
        _name.Text = T("Your games will appear here"); _shelf.Children.Add(stores);
    }
    void Describe(Game g) { _name.Text = g.Title; _detail.Text = Say(g); }

    void Enter() { _inside = true; Show(); }
    void Leave() { _inside = false; Show(); }
    void Show()
    {
        (_menu.IsVisible, _browser.IsVisible) = (!_inside, _inside);
        UpdateLayout();
        if (_inside) (_shelf.Children.FirstOrDefault(c => (c.Tag as Game)?.Key == _key) ?? _shelf.Children[0]).Focus(NavigationMethod.Directional); else { _menu.Take(); Choose(null); }
    }

    public override void Rebuild()
    {
        var had = IsKeyboardFocusWithin;
        Menu(_menu.Index); Shelf();
        if (!_inside) Note(null);
        if (had && IsShown) Dispatcher.UIThread.Post(() => { if (IsShown) Show(); }, DispatcherPriority.Loaded);
    }
    public override void Rise() { if (_inside) Leave(); else _menu.Choose(0); }

    public override bool OnNav(Nav nav)
    {
        if (_inside) { if (nav is Nav.Up or Nav.Down or Nav.Left or Nav.Right) { SpatialFocus.Move(_shelf, nav); return true; } return base.OnNav(nav); }
        if (nav is Nav.Up or Nav.Down) { _menu.Step(nav == Nav.Down ? 1 : -1); return true; }
        return nav is Nav.Left or Nav.Right;
    }
}
