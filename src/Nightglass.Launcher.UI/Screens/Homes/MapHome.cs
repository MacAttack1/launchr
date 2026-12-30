using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>A strip of land in the sea with a path on it. Every game is a stop, a figure walks from one to the next, and the library waits at the end.</summary>
public sealed class MapHome : HomePage
{
    const double Step = 196, Start = 190, Stop = 104;
    readonly TextBlock _title = Ui.Text("", "heading"), _line = Ui.Text("", "quiet");
    readonly StatsBar _stats = new();
    readonly ProgressPanel _progress;
    readonly Panel _body = new();
    readonly Grid _page = new() { RowDefinitions = new("*,Auto") };
    readonly Canvas _world = new();
    readonly Land _land;
    readonly Border _walker;
    readonly List<Button> _stops = [];
    double _at, _high = 420;
    int _index;
    DispatcherTimer? _walk;

    public MapHome(LauncherState state, Action selected) : base(state, selected)
    {
        _progress = new(state, _stats);
        _land = new(this);
        _walker = new Border { Width = 46, Height = 46, CornerRadius = new(23), Background = Ui.Brush("Signal"), BorderBrush = Brushes.White, BorderThickness = new(3), Child = new Icon("gamepad-2", 26) { Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center }, IsHitTestVisible = false, ZIndex = 5 };
        _title.MaxLines = 1; _title.TextWrapping = TextWrapping.NoWrap; _title.MaxWidth = 1000; _line.MaxWidth = 900; _title.HorizontalAlignment = _line.HorizontalAlignment = HorizontalAlignment.Left;
        var words = Ui.Stack(6, _title, _line, new Panel { Margin = new(0, 6, 0, 0), MinHeight = 78, Children = { _stats, _progress } }); words.Margin = new(60, 0, 60, 6);
        Grid.SetRow(words, 1); _page.Children.AddRange([_world, words]);
        Content = _body;
        _world.SizeChanged += (_, e) => { _high = e.NewSize.Height; Lay(); };
        Rebuild();
    }

    double X(double i) => Start + i * Step;
    double Y(double i) => _high * .52 + _high * .17 * Math.Sin(i * .95 + .7) + _high * .06 * Math.Sin(i * 2.3);

    /// <summary>Puts everything in its place for where the figure stands now.</summary>
    void Lay()
    {
        var camera = Math.Max(0, X(_at) - Math.Max(300, _world.Bounds.Width * .38));
        _land.Width = Math.Max(_world.Bounds.Width, X(_stops.Count) + 400); _land.Height = Math.Max(1, _high); Canvas.SetLeft(_land, -camera);
        for (var i = 0; i < _stops.Count; i++)
        {
            var near = Math.Max(0, 1 - Math.Abs(i - _at));
            _stops[i].RenderTransformOrigin = RelativePoint.Center; _stops[i].RenderTransform = new ScaleTransform(1 + .30 * near, 1 + .30 * near); _stops[i].ZIndex = near > .5 ? 2 : 1;
            Canvas.SetLeft(_stops[i], X(i) - camera - Stop / 2); Canvas.SetTop(_stops[i], Y(i) - Stop / 2);
        }
        var hop = Math.Abs(Math.Sin(_at * Math.PI)) * 34; // it jumps from stop to stop
        Canvas.SetLeft(_walker, X(_at) - camera - 23); Canvas.SetTop(_walker, Y(_at) - Stop * .65 - 46 - hop);
    }

    public override void Rebuild()
    {
        var had = _world.IsKeyboardFocusWithin; var key = Current?.Key;
        var games = Games(40);
        _body.Children.Clear(); _world.Children.Clear(); _stops.Clear();
        if (games.Count == 0) { Note(null); _body.Children.Add(Empty()); return; }
        _body.Children.Add(_page); _world.Children.Add(_land);
        foreach (var g in games) Add(new Cover(g, State.Art, Stop - 12, Stop - 12, grey: !g.Installed) { CornerRadius = Sky.Round(18) }, g, () => Play(g), g.Installed ? g.Title : $"{g.Title}, {Say(g)}");
        Add(new Icon("library-big", 46) { HorizontalAlignment = HorizontalAlignment.Center }, null, () => Go(Frame.Library), T("All games"));
        _world.Children.Add(_walker);
        _index = key is null ? Math.Min(_index, _stops.Count - 1) : Math.Max(0, games.FindIndex(g => g.Key == key)); _at = _index;
        Mark(); Lay(); _land.InvalidateVisual();
        Note(_stops[_index].Tag as Game); Describe();
        if (had && IsShown) Dispatcher.UIThread.Post(() => _stops[_index].Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
    }
    void Add(Control inside, Game? g, Action go, string name)
    {
        var index = _stops.Count;
        var rim = new Border { BorderBrush = Ui.Brush("Signal"), BorderThickness = new(5), CornerRadius = Sky.Round(26), Margin = new(-4) }; rim.Classes.Add("rim");
        var b = Ui.Button(new Panel { Width = Stop, Height = Stop, Children = { new Border { Background = Brushes.White, CornerRadius = Sky.Round(22), Padding = new(6), Child = inside, BoxShadow = new(new BoxShadow { OffsetY = 5, Blur = 10, Color = Color.Parse("#50203038") }) }, rim } }, go, "bare");
        if (g is null) ((Border)((Panel)b.Content!).Children[0]).Background = Ui.Brush("Raised");
        b.Tag = g; b.GotFocus += (_, _) => { if (_index != index) Walk(index); };
        Avalonia.Automation.AutomationProperties.SetName(b, name);
        _stops.Add(b); _world.Children.Add(b);
    }
    void Mark() { for (var i = 0; i < _stops.Count; i++) _stops[i].Classes.Set("chosen", i == _index); }

    void Walk(int to)
    {
        if (to < 0 || to >= _stops.Count) return;
        _index = to; Mark();
        _walk?.Stop();
        if (Motion.Still) { _at = to; Lay(); }
        else
        {
            var from = _at; Motion.Run(0, 100, Math.Min(620, 300 + (int)(Math.Abs(to - from) * 60)), v => { _at = from + (to - from) * v / 100; Lay(); }, ref _walk);
        }
        _stops[to].Focus(NavigationMethod.Directional);
        Choose(_stops[to].Tag as Game); Describe();
    }
    void Describe()
    {
        if (_stops.ElementAtOrDefault(_index)?.Tag is not Game g) { _title.Text = T("All games"); _line.Text = T("{0} games", Total); _line.IsVisible = true; _stats.IsVisible = false; _progress.IsVisible = false; return; }
        _stats.IsVisible = true;
        _title.Text = g.Title; _line.Text = g.Description ?? ""; _line.IsVisible = _line.Text.Length > 0;
        _stats.Show(State, g); _progress.Show(g);
    }
    public override void Rise() => Walk(0);
    public override bool OnNav(Nav nav)
    {
        if (nav is Nav.Left or Nav.Right && _stops.Count > 0) { Walk(_index + (nav == Nav.Right ? 1 : -1)); return true; }
        return base.OnNav(nav);
    }

    /// <summary>The land, its hills and trees, and the path. The part to games that are installed is walked, the rest is dotted.</summary>
    sealed class Land(MapHome map) : Control
    {
        public override void Render(DrawingContext c)
        {
            var last = map._stops.Count - 1; if (last < 0) return;
            var (sky, high) = (Sky.Current, map._high);
            StreamGeometry Path(double from, double to) { var g = new StreamGeometry(); using var d = g.Open(); d.BeginFigure(new(map.X(from), map.Y(from)), false); for (var i = from + .125; i <= to + .001; i += .125) d.LineTo(new(map.X(i), map.Y(i))); d.EndFigure(false); return g; }
            var whole = Path(-1.6, last + .2);
            Color land = sky.Raised, shore = new HsvColor(1, 38, .42, .86).ToRgb(), grass = Color.Parse("#A9C98A"), trail = Color.Parse("#B98A54");
            if (!sky.Light) (shore, grass) = (sky.Horizon, sky.Raised);
            var wide = high * .50;
            void Along(Color colour, double thick, IDashStyle? dash = null, Geometry? g = null) => c.DrawGeometry(null, new Pen(new SolidColorBrush(colour), thick, dash, PenLineCap.Round, PenLineJoin.Round), g ?? whole);
            using (c.PushTransform(Matrix.CreateTranslation(0, 9))) Along(Color.FromArgb(0x40, 0x10, 0x40, 0x48), wide + 22);
            Along(Color.FromArgb(0x70, 255, 255, 255), wide + 30); Along(shore, wide + 12); Along(land, wide); Along(grass, wide * .80);

            var random = new Random(9);
            for (var i = -1.2; i < last + .4; i += .24)
            {
                var side = random.Next(2) == 0 ? -1 : 1; var away = wide * (.22 + random.NextDouble() * .13) * side; Point at = new(map.X(i) + random.NextDouble() * 20, map.Y(i) + away);
                var size = 9 + random.NextDouble() * 9;
                if (Math.Abs(i - Math.Round(i)) < .30 && side < 0 && i > -.4) continue; // room for the figure
                if (random.Next(5) == 0) { Hill(at, size * 2.3); continue; }
                c.DrawEllipse(new SolidColorBrush(Color.Parse("#2E5A4A"), .22), null, at + new Vector(3, 2), size * .9, size * .35);
                c.FillRectangle(new SolidColorBrush(Color.Parse("#7A5533")), new(at.X - 2, at.Y - 8, 4, 9));
                var leaf = new SolidColorBrush(random.Next(3) == 0 ? Color.Parse("#5E9A5B") : Color.Parse("#427F55"));
                if (random.Next(2) == 0) c.DrawEllipse(leaf, null, at - new Vector(0, 8 + size * .6), size * .75, size * .8);
                else c.DrawGeometry(leaf, null, new PolylineGeometry([at - new Vector(size * .8, 6), at - new Vector(0, 8 + size * 2.1), at - new Vector(-size * .8, 6)], true));
            }
            var walked = map._stops.TakeWhile(b => b.Tag is Game { Installed: true }).Count() - 1;
            if (walked > 0) { Along(Color.FromArgb(255, 0x8C, 0x63, 0x36), 17, null, Path(0, walked)); Along(trail, 12, null, Path(0, walked)); }
            Along(trail, 9, new DashStyle([.1, 2.1], 0), Path(Math.Max(0, walked), last));

            void Hill(Point p, double r)
            {
                c.DrawGeometry(new SolidColorBrush(Color.Parse("#9C8B78")), null, new PolylineGeometry([p - new Vector(r, 0), p - new Vector(r * .1, r * 1.25), p - new Vector(-r, 0)], true));
                c.DrawGeometry(new SolidColorBrush(Color.Parse("#7F6F60")), null, new PolylineGeometry([p - new Vector(r * .1, r * 1.25), p - new Vector(-r, 0), p - new Vector(-r * .1, 0)], true));
                c.DrawGeometry(Brushes.White, null, new PolylineGeometry([p - new Vector(r * .36, r * .89), p - new Vector(r * .1, r * 1.25), p - new Vector(-r * .20, r * .84), p - new Vector(r * .05, r * .94)], true));
            }
        }
    }
}
