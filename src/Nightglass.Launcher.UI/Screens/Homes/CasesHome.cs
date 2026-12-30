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

/// <summary>Game cases on a wooden shelf, of which one sees the backs. The chosen one is pulled out and turned to the front.</summary>
public sealed class CasesHome : HomePage
{
    const double Back = 50, Gap = 5;
    readonly TextBlock _title = Ui.Text("", "heading"), _line = Ui.Text("", "quiet");
    readonly StatsBar _stats = new();
    readonly ProgressPanel _progress;
    readonly Panel _body = new();
    readonly Grid _page = new() { RowDefinitions = new("*,Auto") };
    readonly Wheel _wheel;
    readonly Board _board = new() { VerticalAlignment = VerticalAlignment.Bottom, Height = 46, IsHitTestVisible = false };
    double Tall => Math.Clamp(Bounds.Height - 268, 230, 480);
    double Front => Tall * .667;
    double _built;

    public CasesHome(LauncherState state, Action selected) : base(state, selected)
    {
        _progress = new(state, _stats);
        _wheel = new(d =>
        {
            var (at, x0) = (_wheel?.Index ?? 0, Math.Max(200, Bounds.Width * .30));
            x0 = Math.Min(x0, 60 + at * (Back + Gap)); // the first cases stand at the left end of the shelf
            var x = d <= 0 ? x0 + d * (Back + Gap) : x0 + Back + Front + 26 + (d - 1) * (Back + Gap);
            return (x + (d == 0 ? 6 : 0), _wheel is { Bounds.Height: > 0 } w ? w.Bounds.Height - 40 - Tall - (d == 0 ? 16 : 0) : 0, 1, x < -Back || x > Bounds.Width + Back ? 0 : 1);
        });
        _wheel.Chose += _ => Told();
        _wheel.SizeChanged += (_, _) => _wheel.Arrange();
        _title.MaxLines = 1; _title.TextWrapping = TextWrapping.NoWrap; _title.MaxWidth = 1000; _line.MaxWidth = 900; _title.HorizontalAlignment = _line.HorizontalAlignment = HorizontalAlignment.Left;
        var words = Ui.Stack(6, _title, _line, new Panel { Margin = new(0, 6, 0, 0), MinHeight = 78, Children = { _stats, _progress } }); words.Margin = new(60, 18, 60, 6);
        Grid.SetRow(words, 1); _page.Children.AddRange([_board, _wheel, words]);
        Content = _body;
        SizeChanged += (_, _) => { if (Math.Abs(_built - Tall) > 1) Rebuild(); else _wheel.Arrange(); };
        Rebuild();
    }

    Button Case(Game g)
    {
        // The back takes its colours from the cover, which is stretched from a few points.
        var paint = new Border { Background = Ui.Brush("Hover"), CornerRadius = new(4), BorderBrush = new SolidColorBrush(Color.Parse("#50FFFFFF")), BorderThickness = new(1.2, 1.2, 0, 0) };
        _ = Tint();
        async Task Tint() { var c = await State.Art.CoverAsync(g, 6) ?? NightScene.Get(g.Key, 6, 9); paint.Background = new ImageBrush(g.Installed ? c : Greyscale.Of(c)) { Stretch = Stretch.Fill }; }
        var name = new TextBlock { Text = g.Title, FontSize = 19, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = Tall - 74, VerticalAlignment = VerticalAlignment.Center };
        var turned = new LayoutTransformControl { LayoutTransform = new RotateTransform(90), Child = name, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 20, 0, 0) };
        var foot = new Icon(g.Installed ? "gamepad-2" : "download", 22) { Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 14) };
        var shade = new Border { CornerRadius = new(4), Background = new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(1, 0, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#40000000"), 0), new(Color.Parse("#52000000"), .5), new(Color.Parse("#A8000000"), 1) } } };
        var spine = new Panel { Width = Back, Height = Tall, Children = { paint, shade, turned, foot } };
        var cover = new Cover(g, State.Art, Front, Tall, grey: !g.Installed) { CornerRadius = new(2, 8, 8, 2) };
        var front = new Border { Width = 0, Height = Tall, ClipToBounds = true, Child = cover, HorizontalAlignment = HorizontalAlignment.Left }; cover.HorizontalAlignment = HorizontalAlignment.Left;
        if (!Motion.Still) front.Transitions = [new DoubleTransition { Property = WidthProperty, Duration = TimeSpan.FromMilliseconds(190), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }];
        var rim = new Border { BorderBrush = Ui.Brush("Signal"), BorderThickness = new(3), CornerRadius = new(10), Margin = new(-6), BoxShadow = new(new BoxShadow { OffsetY = 14, Blur = 34, Color = Color.Parse("#B0000000") }) }; rim.Classes.Add("rim");
        var b = Ui.Button(new Panel { Children = { rim, Ui.Line(0, spine, front) } }, () => Play(g), "bare");
        b.Tag = g; b.Name = null; _fronts[b] = front;
        Avalonia.Automation.AutomationProperties.SetName(b, g.Installed ? g.Title : $"{g.Title}, {Say(g)}");
        return b;
    }
    readonly Dictionary<Button, Border> _fronts = [];

    public override void Rebuild()
    {
        var had = _wheel.IsKeyboardFocusWithin; var key = Current?.Key; _built = Tall; _fronts.Clear();
        var games = Games(60);
        _body.Children.Clear();
        if (games.Count == 0) { Note(null); _wheel.Fill([], 0); _body.Children.Add(Empty()); return; }
        _body.Children.Add(_page);
        _wheel.Fill(games.Select(Case), Math.Max(0, games.FindIndex(g => g.Key == key)));
        Open(); Describe(); Note(_wheel.Item?.Tag as Game);
        if (had && IsShown) Dispatcher.UIThread.Post(_wheel.Take, DispatcherPriority.Loaded);
    }
    void Open() { foreach (var (b, f) in _fronts) f.Width = b == _wheel.Item ? Front : 0; }
    void Told() { Open(); Choose(_wheel.Item?.Tag as Game); Describe(); }
    void Describe()
    {
        if (_wheel.Item?.Tag is not Game g) return;
        _title.Text = g.Title; _line.Text = g.Description ?? ""; _line.IsVisible = _line.Text.Length > 0;
        _stats.Show(State, g); _progress.Show(g);
    }
    public override void Rise() => _wheel.Choose(0);
    public override bool OnNav(Nav nav)
    {
        if (nav is Nav.Left or Nav.Right && _wheel.Count > 0) { _wheel.Step(nav == Nav.Right ? 1 : -1); return true; }
        return base.OnNav(nav);
    }

    sealed class Board : Control
    {
        public override void Render(DrawingContext c)
        {
            var (w, wood) = (Bounds.Width, Sky.Current.Raised);
            Color Mix(double t, Color to) => Color.FromRgb((byte)(wood.R + (to.R - wood.R) * t), (byte)(wood.G + (to.G - wood.G) * t), (byte)(wood.B + (to.B - wood.B) * t));
            static LinearGradientBrush Down(Color a, Color b) => new() { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(a, 0), new(b, 1) } };
            c.FillRectangle(Down(Mix(.55, Colors.Black), Mix(.05, Colors.Black)), new(0, 0, w, 20)); // the top, on which the cases stand
            c.FillRectangle(Down(Mix(.32, Sky.Current.Horizon), Mix(.25, Colors.Black)), new(0, 20, w, 16));
            c.FillRectangle(new SolidColorBrush(Mix(.45, Sky.Current.Horizon)), new(0, 20, w, 1.5));
            var random = new Random(5); // the grain of the wood
            for (var i = 0; i < w / 16; i++) c.FillRectangle(new SolidColorBrush(Colors.Black, .05 + random.NextDouble() * .10), new(random.NextDouble() * w, 22 + random.NextDouble() * 12, 40 + random.NextDouble() * 160, 1));
            c.FillRectangle(Down(Color.Parse("#90000000"), Color.Parse("#00000000")), new(0, 36, w, 10));
        }
    }
}
