using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Nightglass.Core.Themes;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>
/// The theme's background, drawn from its colours. It moves slowly while the user does something and comes to rest after
/// that, so that a device lying on the table spends no power on it.
/// </summary>
public sealed class Scenery : Control
{
    static readonly TimeSpan Awake = TimeSpan.FromSeconds(40), Settle = TimeSpan.FromSeconds(5);
    readonly Ticker _timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(Motion.Thrifty ? 33 : 16) };
    readonly bool _onlyDust;
    RenderTargetBitmap? _small;
    double _time = 8;
    long _woken = Environment.TickCount64, _last;

    public Scenery(bool onlyDust = false) { _onlyDust = onlyDust; ClipToBounds = true; _timer.Tick += (_, _) => Move(); }

    /// <summary>True while a picture lies over all of it.</summary>
    public bool Covered { set { if (_covered == value) return; _covered = value; if (!value) Wake(); } }
    bool _covered;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); Sky.Changed += InvalidateVisual; Wake(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); Sky.Changed -= InvalidateVisual; _timer.Stop(); _small?.Dispose(); _small = null; }
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e) { base.OnPropertyChanged(e); if (e.Property == BoundsProperty) InvalidateVisual(); }

    public void Wake()
    {
        _woken = Environment.TickCount64;
        if (Motion.Still || _covered || _timer.IsEnabled || TopLevel.GetTopLevel(this) is null) return;
        _last = _woken; _timer.Start();
    }
    void Move()
    {
        var now = Environment.TickCount64;
        if (!Motion.OnBattery) _woken = now;
        var rest = (now - _woken - Awake.TotalMilliseconds) / Settle.TotalMilliseconds;
        if (rest >= 1 || _covered || Motion.Still || Sky.Current.Theme.Scene is Scene.Plain || TopLevel.GetTopLevel(this) is not Window { IsActive: true }) { _timer.Stop(); return; }
        _time += Math.Min(.25, (now - _last) / 1000.0) * (1 - Math.Clamp(rest, 0, 1)) * Pace(Sky.Current.Theme.Scene);
        _last = now;
        if (Motion.Thrifty) DrawSmall();
        InvalidateVisual();
    }
    static double Pace(Scene s) => s switch { Scene.Silk => 2.4, Scene.Waves => 2, Scene.Rods => 2, Scene.Core => 2, Scene.Blades => 2.4, Scene.Tiles => 2, Scene.Drift => 1.8, Scene.Road or Scene.Arcade or Scene.Window or Scene.Shop => 1, _ => 1.2 };

    /// <summary>Without a graphics card a picture of half the size is drawn and enlarged, and only as often as leaves the processor most of its time.</summary>
    void DrawSmall()
    {
        if (Bounds is not { Width: >= 2, Height: >= 2 } b) return;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var size = new PixelSize((int)(b.Width / 2), (int)(b.Height / 2));
        if (_small?.PixelSize != size) { _small?.Dispose(); _small = new(size); }
        using (var c = _small.CreateDrawingContext(true)) Draw(c, size.Width, size.Height, Sky.Current, _time, _onlyDust, parts: 1);
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(clock.Elapsed.TotalMilliseconds * 3, 40, 250));
    }

    static Color A(Color c, double alpha) => Color.FromArgb((byte)(255 * Math.Clamp(alpha, 0, 1)), c.R, c.G, c.B);
    static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    static LinearGradientBrush Line(double x1, double y1, double x2, double y2, params (Color, double)[] stops) { var b = new LinearGradientBrush { StartPoint = new(x1, y1, RelativeUnit.Relative), EndPoint = new(x2, y2, RelativeUnit.Relative) }; foreach (var (c, at) in stops) b.GradientStops.Add(new(c, at)); return b; }
    static RadialGradientBrush Round(params (Color, double)[] stops) { var b = new RadialGradientBrush(); foreach (var (c, at) in stops) b.GradientStops.Add(new(c, at)); return b; }
    static StreamGeometry Shape(IEnumerable<Point> points, bool filled) { var g = new StreamGeometry(); using var d = g.Open(); var first = true; foreach (var p in points) { if (first) d.BeginFigure(p, filled); else d.LineTo(p); first = false; } d.EndFigure(filled); return g; }

    public override void Render(DrawingContext c) 
    {
        if (Bounds is not { Width: >= 1, Height: >= 1 } b) return;
        if (Motion.Thrifty && _timer.IsEnabled && _small is { } s) { c.DrawImage(s, new(0, 0, s.Size.Width, s.Size.Height), new(0, 0, b.Width, b.Height)); return; }
        Draw(c, b.Width, b.Height, Sky.Current, _time, _onlyDust);
    }

    static readonly Dictionary<Theme, Bitmap> Previews = [];
    /// <summary>The theme in small: its background with a few tiles and its accent on it.</summary>
    public static Bitmap Preview(Theme theme)
    {
        if (Previews.TryGetValue(theme, out var ready)) return ready;
        if (Previews.Count > 80) Previews.Clear(); // while colours are being changed, every step is a theme of its own
        const int w = 440, h = 248;
        var sky = new Sky(theme); sky.LoadPicture(w);
        var made = new RenderTargetBitmap(new(w, h));
        using (var c = made.CreateDrawingContext())
        {
            Draw(c, w, h, sky, 8);
            Sketch(c, w, h, sky);
        }
        return Previews[theme] = made;
    }

    /// <summary>How the first page is arranged, in a few strokes.</summary>
    static void Sketch(DrawingContext c, double w, double h, Sky s)
    {
        var (theme, square) = (s.Theme, s.Theme.Tiles == TileShape.Square);
        IBrush lamp = new SolidColorBrush(s.Lamp), ink = new SolidColorBrush(s.Ink), quiet = new SolidColorBrush(Color.Parse(theme.Quiet));
        void Tile(double x, double y, double tw, double th, bool chosen = false, double light = .85)
        {
            var round = 10 * theme.Corners; var at = new Rect(x, y, tw, th);
            if (chosen) c.DrawRectangle(null, new Pen(lamp, 4), at.Inflate(5), round + 5, round + 5);
            c.DrawRectangle(new SolidColorBrush(A(chosen ? Mix(s.Raised, s.Lamp, .35) : s.Raised, chosen ? 1 : light)), null, at, round, round);
        }
        void Words(double x, double y, double wide, bool strong = true) => c.DrawRectangle(strong ? ink : quiet, null, new Rect(x, y, wide, strong ? 9 : 6), 3, 3);
        switch (theme.Layout)
        {
            case Arrangement.Strip:
                Tile(34, 30, 54, 54, true); for (var i = 0; i < 8; i++) Tile(102 + i * 44, 30, 36, 36);
                Words(34, 150, 150); Words(34, 168, 110, false);
                c.DrawRectangle(Brushes.White, null, new Rect(34, 190, 86, 26), 13, 13); break;
            case Arrangement.Shelf:
                for (var i = 0; i < 6; i++) c.DrawEllipse(new SolidColorBrush(A(s.Ink, .55)), null, new(44 + i * 26, 34), 8, 8);
                Tile(34, 66, 104, 104, true); for (var i = 0; i < 5; i++) Tile(152 + i * 76, 66, 70, 70);
                c.FillRectangle(lamp, new(29, 178, 114, 17)); Words(158, 182, 120); Words(34, 214, 190, false); break;
            case Arrangement.Cross:
                for (var i = 0; i < 6; i++) c.DrawRectangle(new SolidColorBrush(A(s.Ink, i == 2 ? 1 : .5)), null, new Rect(28 + i * 64 - (i == 2 ? 4 : 0), 66 - (i == 2 ? 4 : 0), i == 2 ? 36 : 28, i == 2 ? 36 : 28), 7, 7);
                for (var i = 0; i < 4; i++) { Tile(152, 122 + i * 32, 25, 25, light: 1); Words(188, 126 + i * 32, i == 0 ? 150 : 100, i == 0); } break;
            case Arrangement.Blocks:
            {
                var space = new Glass3D(c, new(w * .36, h * .5), h * .30);
                for (var i = 1; i < 6; i++) space.Block(new Point3(Math.Cos(i * 1.047), Math.Sin(i * 1.047), 0), .5, p => p.TurnX(i * .5).TurnY(i * .7), Mix(s.Ink, s.Horizon, .5), 0, 0, null, default);
                space.Block(new Point3(1.1, 0, -.3), .62, p => p.TurnY(.2), s.Lamp, .75, 1, null, default);
                c.DrawRectangle(lamp, null, new Rect(268, 108, 96, 8), 3, 3); Words(268, 126, 132); Words(268, 144, 70, false); break;
            }
            case Arrangement.Mosaic:
                for (var i = 0; i < 6; i++) c.DrawEllipse(new SolidColorBrush(A(i == 0 ? s.Lamp : s.Ink, i == 0 ? 1 : .45)), null, new(44 + i * 24, 30), 8, 8);
                Tile(34, 96, 82, 82, true); for (var i = 0; i < 6; i++) Tile(128 + i * 60, 126, 52, 52);
                for (var i = 0; i < 4; i++) Tile(34 + i * 96, 192, 88, 30); break;
            case Arrangement.Blades:
                for (var i = 0; i < 6; i++) { if (i == 0) c.DrawRectangle(lamp, null, new Rect(26, 40, 130, 20), 10, 10); else c.DrawRectangle(new SolidColorBrush(s.Raised), null, new Rect(26, 40 + i * 28, 130, 20), 10, 10); }
                Tile(176, 40, 146, 148, light: 1); Words(190, 160, 90);
                for (var i = 0; i < 4; i++) c.DrawGeometry(new SolidColorBrush(A(s.Raised, .95)), new Pen(new SolidColorBrush(s.Horizon), 1.5), Shape(Enumerable.Range(0, 13).Select(k => new Point(346 + i * 24 + 9 * (1 - Math.Pow(k / 6.0 - 1, 2)), h * k / 12)).Concat([new(w, h), new(w, 0)]), true)); break;
            case Arrangement.Orb:
                for (var i = -2; i <= 2; i++)
                {
                    var (x, y) = (w * .27 + Math.Sqrt(118 * 118 - i * i * 34 * 34), h * .5 + i * 34);
                    c.DrawLine(new Pen(new SolidColorBrush(A(s.Lamp, .6)), 2), new(w * .27 + (x - w * .27) * .58, h * .5 + i * 20), new(x, y));
                    c.DrawRectangle(i == 0 ? lamp : new SolidColorBrush(A(s.Raised, .95)), null, new Rect(x, y - 11, 150, 22), 11, 11);
                }
                break;
            case Arrangement.Flow:
                for (var i = 3; i >= 1; i--) foreach (var side in new[] { -1, 1 })
                {
                    var (x, tall, wide) = (w / 2 + side * (52 + i * 36), 104.0 - i * 13, 34.0); double lean = side * 6;
                    c.DrawGeometry(new SolidColorBrush(Mix(s.Raised, s.Horizon, .12 * i)), new Pen(new SolidColorBrush(A(s.Deep, .7)), 1.5), Shape([new(x - wide / 2, 96 - tall / 2 - lean), new(x + wide / 2, 96 - tall / 2 + lean), new(x + wide / 2, 96 + tall / 2 + lean), new(x - wide / 2, 96 + tall / 2 - lean)], true));
                }
                Tile(w / 2 - 40, 36, 80, 120, true); Words(w / 2 - 70, 186, 140); Words(w / 2 - 48, 204, 96, false); break;
            case Arrangement.Scores:
                for (var i = 0; i < 6; i++) { if (i == 1) c.FillRectangle(lamp, new(26, 44 + i * 29, 206, 22)); IBrush on = i == 1 ? new SolidColorBrush(s.OnLamp) : ink; c.FillRectangle(on, new(34, 51 + i * 29, 16, 8)); c.FillRectangle(on, new(62, 51 + i * 29, 70 + i * 23 % 50, 8)); c.FillRectangle(on, new(196, 51 + i * 29, 28, 8)); }
                c.DrawRectangle(new SolidColorBrush(Mix(s.Deep, s.Raised, .7)), new Pen(new SolidColorBrush(s.Raised), 6), new Rect(262, 42, 146, 104), 10, 10); Words(284, 164, 102); c.FillRectangle(lamp, new(300, 184, 70, 9)); break;
            case Arrangement.Map:
            {
                double Y(double x) => h * .46 + h * .13 * Math.Sin(x / w * 7 + .4);
                var way = Shape(Enumerable.Range(-2, 30).Select(i => new Point(i * w / 24, Y(i * w / 24))), false);
                foreach (var (colour, thick) in new[] { (Color.Parse("#D9B377"), 104.0), (s.Raised, 96), (Color.Parse("#A9C98A"), 78) }) c.DrawGeometry(null, new Pen(new SolidColorBrush(colour), thick, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), way);
                c.DrawGeometry(null, new Pen(new SolidColorBrush(Color.Parse("#B98A54")), 7, lineJoin: PenLineJoin.Round), way);
                for (var i = 0; i < 5; i++) { var x = 50 + i * 88; var r = i == 1 ? 25 : 18; c.DrawRectangle(Brushes.White, i == 1 ? new Pen(lamp, 5) : null, new Rect(x - r, Y(x) - r, r * 2, r * 2), 9, 9); c.DrawRectangle(new SolidColorBrush(Mix(s.Horizon, s.Lamp, i * .22)), null, new Rect(x - r + 5, Y(x) - r + 5, r * 2 - 10, r * 2 - 10), 6, 6); }
                Words(34, 208, 150); Words(34, 226, 96, false); break;
            }
            case Arrangement.Cases:
            {
                double[] tints = [.1, .7, .35, .9, .5, .2, .8, .4, .6, .15, .75, .3]; var x = 34.0;
                for (var i = 0; i < 12; i++) { var open = i == 3; c.DrawRectangle(new SolidColorBrush(Mix(s.Raised, i % 3 == 0 ? Color.Parse("#4E7A9A") : i % 3 == 1 ? Color.Parse("#B5533C") : s.Lamp, tints[i])), null, new Rect(x, open ? 42 : 52, 17, 116), 2, 2); x += 19; if (open) { c.DrawRectangle(new SolidColorBrush(Mix(s.Lamp, s.Horizon, .4)), new Pen(lamp, 3), new Rect(x - 1, 42, 80, 116), 3, 3); x += 88; } }
                c.FillRectangle(new SolidColorBrush(Mix(s.Raised, s.Horizon, .3)), new(0, 168, w, 11)); Words(34, 200, 150); Words(34, 218, 96, false); break;
            }
            case Arrangement.Store:
            {
                var p = Shop.Of(theme); IBrush neon = Shop.Brush(p.NeonA);
                using (c.PushTransform(Matrix.CreateSkew(-.14, 0) * Matrix.CreateTranslation(3, 0))) c.DrawRectangle(lamp, null, new Rect(26, 14, 86, 20), 3, 3);
                c.DrawRectangle(Shop.Brush(p.LcdBack), null, new Rect(w - 116, 14, 90, 20), 3, 3); c.FillRectangle(Shop.Brush(p.Lcd), new(w - 104, 21, 24, 6)); c.FillRectangle(Shop.Brush(p.Lcd), new(w - 66, 21, 30, 6));
                c.FillRectangle(quiet, new(w / 2 - 54, 30, 1, 14)); c.FillRectangle(quiet, new(w / 2 + 54, 30, 1, 14)); c.DrawRectangle(lamp, null, new Rect(w / 2 - 84, 44, 168, 30), 4, 4); c.FillRectangle(Shop.Brush(p.SignEdge), new(w / 2 - 82, 71, 164, 4));
                c.DrawRectangle(new SolidColorBrush(s.OnLamp), null, new Rect(w / 2 - 58, 54, 116, 10), 2, 2);
                using (c.PushOpacity(.35)) { c.DrawRectangle(lamp, null, new Rect(w - 100, 50, 112, 20), 3, 3); c.DrawRectangle(lamp, null, new Rect(-12, 50, 112, 20), 3, 3); }
                string[] tints = [p.NeonA, "#2C8C5A", p.NeonC, "#A8452A", p.NeonB, "#5B3BB8", "#C08A1E"];
                for (var row = 0; row < 2; row++)
                {
                    var y = 98.0 + row * 90;
                    for (var i = 0; i < 7; i++) { var up = row == 0 && i == 1; var at = new Rect(34 + i * 54, y - (up ? 7 : 0), 40, 62); if (up) c.DrawRectangle(null, new Pen(lamp, 3.5), at.Inflate(4), 4, 4); c.DrawRectangle(Brushes.Black, null, at, 3, 3); c.FillRectangle(new SolidColorBrush(Mix(Color.Parse(tints[(i + row * 3) % 7]), s.Deep, up ? .1 : .4)), at.Deflate(3)); if (i == 4 - row * 2) c.DrawEllipse(neon, null, new(at.Right, at.Y + 8), 8, 8); }
                    c.FillRectangle(Shop.Brush(p.ShelfTop), new(22, y + 62, w - 44, 4)); c.FillRectangle(Shop.Brush(p.ShelfFace), new(22, y + 66, w - 44, 9)); c.FillRectangle(Shop.Brush(p.Strip), new(32, y + 67, w - 64, 6));
                }
                break;
            }
            default:
                var (tw, th) = square ? (74.0, 74.0) : (62.0, 93.0);
                for (var i = 0; i < 4; i++) { var grow = i == 0 ? 6 : 0; Tile(34 + i * (tw + 13) - grow, 178 - th - grow, tw + grow * 2, th + grow * 2, i == 0); }
                Words(34, 206, 150); Words(34, 223, 96, false); break;
        }
    }

    // Eleven by eight points. "a" and "b" belong to one of the two steps of their walk.
    static readonly string[][] Visitors =
    [
        ["  #     #  ", " ###   ### ", " ######### ", " ## ### ## ", " ######### ", "  #### ##  ", "a  #   #  a", " b #   # b "], // a cat
        ["    ###    ", "  #######  ", " ######### ", "## # # # ##", "###########", "  #######  ", "  a  b  a  ", " a  b    a "], // a saucer
        ["   #####   ", "  #######  ", " ## ### ## ", " ######### ", " ######### ", " # # # # # ", " a b a b a ", " b a b a b "], // a jellyfish
        ["     #     ", " #  ###  # ", "  #######  ", " ## ### ## ", "###########", "  #######  ", " aa     aa ", "b         b"], // a beetle
    ];
    static readonly string[] Ship = ["     #     ", "    ###    ", "    # #    ", "   #####   ", "  #######  ", " ######### ", "### ### ###", "#    #    #"];

    static void Draw(DrawingContext c, double w, double h, Sky s, double t, bool onlyDust = false, double? parts = null)
    {
        if (!onlyDust) c.FillRectangle(Line(0, 0, 0, 1, (s.High, 0), (s.Deep, .55), (s.Deep, 1)), new(0, 0, w, h));
        if (s.Picture is { } picture && !onlyDust)
        {
            var scale = Math.Max(w / picture.Size.Width, h / picture.Size.Height);
            var (pw, ph) = (picture.Size.Width * scale, picture.Size.Height * scale);
            c.DrawImage(picture, new(0, 0, picture.Size.Width, picture.Size.Height), new((w - pw) / 2, (h - ph) / 2, pw, ph));
            c.FillRectangle(new SolidColorBrush(A(s.Deep, .5)), new(0, 0, w, h)); // words must stay readable on any picture
            return;
        }
        var random = new Random(41);
        double R(double a, double b) => a + random.NextDouble() * (b - a);
        // A picture for a small preview has fewer parts, or it would be only noise.
        var many = parts ?? (w > 500 ? 1.0 : .35);
        var white = s.Light ? Mix(s.Horizon, s.Deep, .2) : Colors.White;
        switch (s.Theme.Scene)
        {
            case Scene.Stars:
                Glow(w * .72, h * .42, w * .62, h * .62, .44);
                for (var i = 0; i < 190 * many; i++)
                {
                    var bright = random.NextDouble();
                    var r = Math.Max(.4, h / 800 * (.5 + bright * bright * 1.4));
                    var twinkle = 1 + .35 * Math.Sin(t * R(.5, 1.6) + i);
                    c.DrawEllipse(new SolidColorBrush(A(white, (.16 + bright * .6) * twinkle)), null, new(random.NextDouble() * w, random.NextDouble() * h * .85), r, r);
                }
                break;

            case Scene.Waves: // wide bands of light that cross each other
                Glow(w * .5, h * .5, w * .8, h * .5, .5);
                for (var i = 0; i < 6; i++)
                {
                    var (middle, swing, length, speed, thick) = (h * R(.26, .46), h * R(.06, .14), R(.7, 1.5), R(.10, .24) * (i % 2 == 0 ? 1 : -1), h * R(.05, .16));
                    var phase = R(0, 6) + t * speed;
                    double Y(double x, double more) => middle + swing * Math.Sin(x * 6.28 / length + phase) + swing * .5 * Math.Sin(x * 11 / length - phase * 1.4) + more * (.6 + .4 * Math.Sin(x * 5 + phase * .7));
                    var top = Enumerable.Range(0, 49).Select(k => new Point(w * k / 48, Y(k / 48.0, 0)));
                    var foot = Enumerable.Range(0, 49).Reverse().Select(k => new Point(w * k / 48, Y(k / 48.0, thick)));
                    c.DrawGeometry(Line(0, 0, 0, 1, (A(white, .19), 0), (A(white, .01), 1)), null, Shape(top.Concat(foot), true));
                    c.DrawGeometry(null, new Pen(new SolidColorBrush(A(white, .22)), Math.Max(.6, h / 900)), Shape(Enumerable.Range(0, 49).Select(k => new Point(w * k / 48, Y(k / 48.0, 0))), false));
                }
                break;

            case Scene.Silk: // one ribbon, made of many fine threads
            {
                Glow(w * .5, h * .1, w * .9, h * .7, .5); Glow(w * .3, h * 1.05, w * .8, h * .45, .35);
                var threads = (int)(44 * Math.Max(many, .4));
                double Edge(double x, double e) => h * (.34 + .13 * Math.Sin(x * 3.6 + t * .16 + e * 1.1) + .06 * Math.Sin(x * 7.5 - t * .21 + e * 2.3) + (e - .5) * (.05 + .20 * Math.Pow(Math.Sin(x * 2.4 + .5 + t * .07), 2)));
                c.DrawGeometry(Line(0, 0, 1, 0, (A(white, .03), 0), (A(white, .16), .45), (A(white, .05), 1)), null, Shape(Enumerable.Range(0, 61).Select(k => new Point(w * k / 60, Edge(k / 60.0, 0))).Concat(Enumerable.Range(0, 61).Reverse().Select(k => new Point(w * k / 60, Edge(k / 60.0, 1)))), true));
                for (var i = 0; i <= threads; i++)
                {
                    var e = (double)i / threads;
                    c.DrawGeometry(null, new Pen(Line(0, 0, 1, 0, (A(white, .03), 0), (A(white, .13 + .22 * Math.Pow(Math.Abs(e - .5) * 2, 3)), .5), (A(white, .03), 1)), Math.Max(.5, h / 1000)), Shape(Enumerable.Range(0, 61).Select(k => new Point(w * k / 60, Edge(k / 60.0, e))), false));
                }
                for (var i = 0; i < 46 * many; i++) { var x = R(0, 1); var r = h * R(.0008, .0026); c.DrawEllipse(new SolidColorBrush(A(white, R(.1, .6) * (.6 + .4 * Math.Sin(t * R(.6, 2) + i)))), null, new(x * w, Edge(x, R(0, 1)) + R(-.05, .05) * h), r, r); }
                break;
            }

            case Scene.Drift: // dust in a beam of light
            {
                if (!onlyDust) { Glow(w * .82, h * .2, w * .75, h * .8, .5); Glow(w * .1, h * .95, w * .5, h * .5, .22); }
                if (!onlyDust) using (c.PushTransform(Matrix.CreateRotation(-.42) * Matrix.CreateTranslation(w * .35, h * .75)))
                    for (var i = 0; i < 3; i++) c.FillRectangle(Line(0, 0, 0, 1, (A(white, 0), 0), (A(white, .045), .5), (A(white, 0), 1)), new(-w * .6, h * (-.32 + i * .19), w * 1.9, h * R(.12, .26)));
                var warm = Color.Parse("#FFD9A0");
                for (var i = 0; i < 150 * many; i++)
                {
                    var along = (R(0, 1) + t * R(.002, .009)) % 1.0;
                    var off = (R(-1, 1) + R(-1, 1)) * .22;
                    var near = Math.Pow(random.NextDouble(), 6);
                    var r = h * (.0010 + near * .012);
                    var light = R(.12, .7) * (1 - near * .8) * Math.Sin(along * Math.PI) * (.75 + .25 * Math.Sin(t * R(.4, 1.3) + i));
                    var at = new Point(w * (along * 1.2 - .1), h * (.95 - along * .85 + off + .02 * Math.Sin(t * .3 + i)));
                    c.DrawEllipse(new SolidColorBrush(A(s.Light ? white : i % 3 == 0 ? Mix(s.Horizon, Colors.White, .5) : warm, light)), null, at, r, r);
                }
                break;
            }

            case Scene.Towers: // pillars standing in mist, and lights that wander between them
            {
                Glow(w * .5, h * .62, w * .6, h * .5, .75);
                for (var row = 0; row < 4; row++)
                {
                    var depth = 1 - row / 3.0; // 1 is far away
                    var size = h * (.045 + .05 * (1 - depth));
                    var count = (int)(w / size / 2.1);
                    for (var i = 0; i < count; i++)
                    {
                        var x = (i + .5) * w / count + R(-.4, .4) * size;
                        // Low in the middle, so that they stand around the viewer.
                        var tall = h * (.10 + .60 * Math.Pow(Math.Abs(x / w - .5) * 2, 1.4) * R(.6, 1.15) + R(0, .10)) * (.55 + .45 * (1 - depth));
                        var foot = h * (.72 + .30 * (1 - depth));
                        var colour = Mix(Mix(s.Horizon, Colors.White, .12), s.Deep, .25 + .3 * (1 - depth));
                        var side = size * .3;
                        c.FillRectangle(Line(0, 0, 0, 1, (A(colour, .62), 0), (A(colour, .05), .9), (A(colour, 0), 1)), new(x - size / 2, foot - tall, size, tall));
                        c.DrawGeometry(Line(0, 0, 0, 1, (A(Mix(colour, s.Deep, .55), .75), 0), (A(s.Deep, 0), 1)), null, Shape([new(x + size / 2, foot - tall), new(x + size / 2 + side, foot - tall - side * .6), new(x + size / 2 + side, foot - side * .6), new(x + size / 2, foot)], true));
                        c.DrawGeometry(new SolidColorBrush(A(Mix(colour, Colors.White, .35), .7)), null, Shape([new(x - size / 2, foot - tall), new(x - size / 2 + side, foot - tall - side * .6), new(x + size / 2 + side, foot - tall - side * .6), new(x + size / 2, foot - tall)], true));
                    }
                    c.FillRectangle(Line(0, 0, 0, 1, (A(s.Horizon, 0), 0), (A(s.Horizon, .13), .7), (A(s.Deep, .5), 1)), new(0, h * .4, w, h * .6));
                }
                for (var i = 0; i < 6; i++)
                {
                    var (speed, start, tail) = (R(.12, .3), R(0, 6), Mix(s.Lamp, i % 3 == 0 ? Color.Parse("#FF9AC4") : Colors.White, .4));
                    Point At(double k) => new(w * (.5 + .40 * Math.Sin(k * speed + start)), h * (.42 + .20 * Math.Sin(k * speed * 1.7 + start * 2)));
                    for (var k = 9; k >= 0; k--) { var p = At(t - k * .22); var r = h * .0055 * (1 - k * .07); c.DrawEllipse(new SolidColorBrush(A(tail, .55 * Math.Pow(1 - k / 10.0, 2))), null, p, r, r); }
                    var head = At(t); c.DrawEllipse(Round((A(tail, .7), 0), (A(tail, 0), 1)), null, head, h * .035, h * .035);
                }
                break;
            }

            case Scene.Core: // a glowing ball in a dark machine
            {
                var (x, y, r) = (w * (s.Theme.Layout == Arrangement.Orb ? .27 : .76), h * .50, h * .27);
                Glow(x, y, w * .55, h * .85, .5 + .14 * Math.Sin(t * .8)); // it breathes
                for (var i = 0; i < 9; i++)
                {
                    var ring = r * (1.18 + i * .19);
                    var from = R(0, 360) + t * R(2, 7) * (i % 2 == 0 ? 1 : -1);
                    var sweep = R(90, 250);
                    Point On(double a) => new(x + ring * Math.Cos(a * Math.PI / 180), y + ring * Math.Sin(a * Math.PI / 180));
                    var g = new StreamGeometry(); using (var d = g.Open()) { d.BeginFigure(On(from), false); d.ArcTo(On(from + sweep), new(ring, ring), 0, sweep > 180, SweepDirection.Clockwise); d.EndFigure(false); }
                    c.DrawGeometry(null, new Pen(new SolidColorBrush(A(s.Horizon, .38 - i * .035)), h * R(.003, .016), lineCap: PenLineCap.Flat), g);
                }
                c.DrawEllipse(Round((Mix(s.Lamp, Colors.White, .45), 0), (Mix(s.Lamp, s.Horizon, .5), .35 + .06 * Math.Sin(t * .8)), (Mix(s.Horizon, s.Deep, .55), .78), (Mix(s.Horizon, s.Deep, .2), 1)), null, new(x, y), r, r);
                using (c.PushClip(new RoundedRect(new Rect(x - r, y - r, r * 2, r * 2), r)))
                    for (var i = 0; i < 7; i++) { var a = t * .12 + i * .9; c.DrawEllipse(null, new Pen(new SolidColorBrush(A(s.Lamp, .28)), h * .003), new(x, y), r * Math.Abs(Math.Cos(a)), r); }
                break;
            }

            case Scene.Blades: // great arcs from the side
                Glow(w * .92, h * .5, w * .5, h * .9, .5);
                for (var i = 0; i < 5; i++)
                {
                    var r = h * (1.5 + i * .11);
                    var x = w * (.70 + i * .085) + Math.Sin(t * .16 + i * .8) * w * .022 + r;
                    c.DrawEllipse(new SolidColorBrush(A(i % 2 == 0 ? Colors.White : s.Horizon, s.Light ? .34 : .08)), new Pen(new SolidColorBrush(A(s.Horizon, .5)), Math.Max(.6, h / 700)), new(x, h * .52), r, r);
                }
                c.FillRectangle(Line(0, 0, 0, 1, (A(Colors.White, s.Light ? .5 : .06), 0), (A(Colors.White, 0), 1)), new(0, 0, w, h * .34));
                break;

            case Scene.Tiles: // large soft squares, some of them lit
                Glow(w * .85, h * .9, w * .6, h * .8, .5);
                for (var i = 0; i < 26 * Math.Max(many, .6); i++)
                {
                    var size = h * R(.10, .34);
                    var at = new Rect(R(-.05, 1) * w, R(-.1, 1) * h + Math.Sin(t * R(.08, .2) + i) * h * .012, size, size);
                    var lit = random.Next(4) == 0;
                    c.DrawRectangle(new SolidColorBrush(A(lit ? s.Horizon : white, (lit ? .20 : .030) * (.75 + .25 * Math.Sin(t * .4 + i * 2)))), new Pen(new SolidColorBrush(A(lit ? s.Lamp : white, lit ? .16 : .05)), 1), at, size * .06, size * .06);
                }
                break;

            case Scene.Rods: // twelve rods of glass around a round of wandering lights, like the hours of a clock
            {
                for (var i = 0; i < 14; i++) c.DrawEllipse(Round((A(Mix(s.Horizon, i % 3 == 0 ? Color.Parse("#B06A90") : s.High, .35), .26), 0), (A(s.Horizon, 0), 1)), null, new(R(-.1, 1.1) * w + Math.Sin(t * .05 + i) * w * .03, R(-.1, 1.1) * h), w * R(.18, .42), h * R(.2, .5));
                var (x, y) = (w * .36, h * .48);
                c.DrawEllipse(Round((A(s.Deep, .96), 0), (A(s.Deep, .85), .35), (A(s.Deep, 0), 1)), null, new(x, y), h * .62, h * .56);
                var space = new Glass3D(c, new(x, y), h * .44);
                var ice = Mix(s.Lamp, Color.Parse("#1E8C9C"), .55);
                var hour = DateTime.Now.Hour % 12;
                foreach (var i in Enumerable.Range(0, 12).OrderByDescending(i => Math.Sin(i * Math.PI / 6 + t * .05) * Math.Sin(-1)))
                {
                    var angle = i * Math.PI / 6 - Math.PI / 2 + t * .05;
                    space.Rod(angle, .40, .92 + (i == hour ? .12 : 0), .075, t * .24 + i, .72, i == hour ? s.Lamp : Mix(ice, s.Horizon, .22 + .2 * Math.Sin(i * 2.1)), i == hour ? .9 : .15);
                }
                for (var i = 0; i < 7; i++)
                {
                    var (speed, tilt, start) = (.35 + i * .045, .5 + i * .75, i * .9);
                    Point On(double k) => space.Flat(new Point3(Math.Cos(k * speed + start), Math.Sin(k * speed + start), 0).TurnX(tilt).TurnZ(i * .5) * .30);
                    for (var k = 1; k < 26; k++) c.DrawLine(new Pen(new SolidColorBrush(A(Mix(s.Lamp, s.Horizon, .3), .5 * (1 - k / 26.0))), h * .0028), On(t - (k - 1) * .09), On(t - k * .09));
                    var head = On(t);
                    c.DrawEllipse(Round((A(s.Lamp, .8), 0), (A(s.Lamp, 0), 1)), null, head, h * .026, h * .026);
                    c.DrawEllipse(Brushes.White, null, head, h * .0055, h * .0055);
                }
                break;
            }

            case Scene.Road: // a road to a low sun, over a net of light
            {
                var level = h * .56; // the horizon
                c.FillRectangle(Line(0, 0, 0, 1, (s.High, 0), (Mix(s.Deep, s.Horizon, .30), .72), (Mix(s.Horizon, Color.Parse("#FFB347"), .35), 1)), new(0, 0, w, level));
                for (var i = 0; i < 90 * many; i++) { var y = random.NextDouble(); var r = h * R(.0007, .0019); c.DrawEllipse(new SolidColorBrush(A(Colors.White, (1 - y) * R(.2, .9) * (.7 + .3 * Math.Sin(t * R(.6, 2) + i)))), null, new(random.NextDouble() * w, y * level * .8), r, r); }
                var (sx, sy, sr) = (w * .5, level - h * .13, h * .24);
                c.DrawEllipse(Round((A(s.Horizon, .55), 0), (A(s.Horizon, 0), 1)), null, new(sx, sy), sr * 2.3, sr * 1.9);
                using (c.PushClip(new Rect(0, 0, w, level)))
                {
                    var sun = new StreamGeometry(); // with gaps that sink through it
                    using (var d = sun.Open())
                        for (var i = 0; i < 9; i++)
                        {
                            double part = (i + t * .10 % 1.0) / 9, y0 = sy - sr + 2 * sr * part, thick = 2 * sr / 9 * (1 - part * .62);
                            for (var k = 0; k < 4; k++) { var (a, b) = (y0 + thick * k / 4, y0 + thick * (k + 1) / 4); double X(double y) => Math.Sqrt(Math.Max(0, sr * sr - (y - sy) * (y - sy))); d.BeginFigure(new(sx - X(a), a), true); d.LineTo(new(sx + X(a), a)); d.LineTo(new(sx + X(b), b)); d.LineTo(new(sx - X(b), b)); d.EndFigure(true); }
                        }
                    c.DrawGeometry(Line(0, 0, 0, 1, (Color.Parse("#FFE27A"), 0), (Mix(s.Horizon, Color.Parse("#FF8A3D"), .4), .55), (s.Horizon, 1)), null, sun);
                    foreach (var (tall, seed, dark) in new[] { (.13, 3, .45), (.075, 8, .72) })
                    {
                        var m = new Random(seed); var points = new List<Point> { new(-2, level + 2) };
                        for (var i = 0; i <= 26; i++) { var x = i / 26.0; points.Add(new(x * w, level - h * tall * Math.Pow(Math.Abs(x - .5) * 2, .8) * (.35 + .65 * m.NextDouble()))); }
                        points.Add(new(w + 2, level + 2));
                        c.DrawGeometry(new SolidColorBrush(Mix(s.Raised, s.Deep, dark)), new Pen(new SolidColorBrush(A(s.Lamp, .35)), Math.Max(.6, h / 900)), Shape(points, true));
                    }
                }
                c.FillRectangle(Line(0, 0, 0, 1, (Mix(s.Deep, s.Horizon, .34), 0), (s.Deep, .5), (Mix(s.Deep, Colors.Black, .3), 1)), new(0, level, w, h - level));
                using (c.PushClip(new Rect(0, level, w, h - level)))
                {
                    var road = Shape([new(w * .5 - h * .012, level), new(w * .5 + h * .012, level), new(w * .5 + h * .62, h), new(w * .5 - h * .62, h)], true);
                    for (var i = -16; i <= 16; i++) c.DrawLine(new Pen(new SolidColorBrush(A(s.Horizon, .55)), Math.Max(.7, h / 620)), new(w * .5 + i * h * .012, level), new(w * .5 + i * h * .62, h * 1.0));
                    for (var i = 0; i < 16; i++) { var z = 1 - (i + t * .55 % 1.0) / 16; var y = level + (h - level) * (.10 / (z + .10) - .0909) / .909; c.DrawLine(new Pen(new SolidColorBrush(A(s.Horizon, .15 + .5 * (1 - z))), Math.Max(.7, h / 620 * (1.4 - z))), new(0, y), new(w, y)); }
                    c.DrawGeometry(new SolidColorBrush(Mix(s.Deep, Colors.Black, .35)), new Pen(new SolidColorBrush(s.Lamp), Math.Max(1, h / 380)), road);
                    for (var i = 0; i < 12; i++)
                    {
                        double Down(double z) => level + (h - level) * (.10 / (z + .10) - .0909) / .909; double Half(double y) => h * .016 * (y - level) / (h - level) + .4;
                        var near = 1 - (i + t * .8 % 1.0) / 12; var (a, b) = (Down(near), Down(Math.Max(0, near - .035))); c.DrawGeometry(new SolidColorBrush(A(Colors.White, .38)), null, Shape([new(w * .5 - Half(a), a), new(w * .5 + Half(a), a), new(w * .5 + Half(b), b), new(w * .5 - Half(b), b)], true));
                    }
                }
                break;
            }

            case Scene.Arcade: // small visitors that march in step over a field of square stars
            {
                var p = Math.Max(1, Math.Round(h / 200)); // one large pixel
                Glow(w * .5, h * 1.02, w * .8, h * .45, .40);
                for (var i = 0; i < 80 * many; i++) { var layer = i % 3 + 1; var y = (R(0, 1) + t * .012 * layer) % 1.0; c.FillRectangle(new SolidColorBrush(A(i % 7 == 0 ? s.Lamp : Colors.White, .15 + .2 * layer)), new(Math.Floor(R(0, 1) * w / p) * p, Math.Floor(y * h / p) * p, p, p)); }
                var step = (int)(t * 2.2); // they move in jumps, never smoothly
                var (columns, size) = (Math.Max(4, (int)(w / (p * 17))), p * 17);
                var swing = Math.Abs(step % 16 - 8) - 4;
                Color[] paints = [s.Horizon, Color.Parse("#FF5C8A"), Color.Parse("#3FE0C5"), s.Lamp];
                for (var row = 0; row < 4; row++)
                    for (var i = 0; i < columns; i++)
                    {
                        if ((i * 7 + row * 5) % 11 == 0) continue; // somebody got these
                        Visitor(Visitors[row], (step + row) % 2, i * size + (size - 11 * p) / 2 + swing * p, h * .10 + row * p * 14, p, A(paints[row], .15));
                    }
                var ship = w * (.5 + .36 * Math.Sin(t * .31)); ship = Math.Floor(ship / p) * p;
                Visitor(Ship, 0, ship, h - p * 12, p, A(s.Lamp, .8));
                for (var i = 0; i < 2; i++) { var fly = (t * .55 + i * .5) % 1.0; c.FillRectangle(new SolidColorBrush(A(Colors.White, .7)), new(Math.Floor(w * (.5 + .36 * Math.Sin((t - fly / .55) * .31)) / p) * p + p * 5, h - p * 14 - Math.Floor(fly * h * .5 / p) * p, p, p * 4)); }
                break;
                void Visitor(string[] rows, int pose, double x, double y, double dot, Color colour)
                {
                    var g = new StreamGeometry(); using (var d = g.Open())
                        for (var r = 0; r < rows.Length; r++) for (var k = 0; k < rows[r].Length; k++)
                            if (rows[r][k] is var ch && (ch == '#' || ch == (pose == 0 ? 'a' : 'b'))) { d.BeginFigure(new(x + k * dot, y + r * dot), true); d.LineTo(new(x + (k + 1) * dot, y + r * dot)); d.LineTo(new(x + (k + 1) * dot, y + (r + 1) * dot)); d.LineTo(new(x + k * dot, y + (r + 1) * dot)); d.EndFigure(true); }
                    c.DrawGeometry(new SolidColorBrush(colour), null, g);
                }
            }

            case Scene.Contours: // the depths of a sea, as on a chart
            {
                Glow(w * .25, h * .2, w * .5, h * .5, .28); Glow(w * .85, h * .9, w * .6, h * .5, .35);
                var (nx, ny) = (w > 500 ? 60 : 34, w > 500 ? 36 : 20);
                var f = new double[nx + 1, ny + 1]; Span<Point> cut = stackalloc Point[4]; var wide = w / h;
                for (var i = 0; i <= nx; i++) for (var k = 0; k <= ny; k++)
                    { double x = (double)i / nx * wide * 3.1, y = (double)k / ny * 3.1; f[i, k] = Math.Sin(x * 1.3 + t * .10 + Math.Sin(y * 1.1 - t * .06)) + .8 * Math.Sin(y * 1.7 - t * .08 + 1.4 * Math.Sin(x * .7 + .5)) + .45 * Math.Sin((x + y) * 1.9 + t * .05); }
                for (var level = 0; level < 9; level++)
                {
                    var at = -1.8 + level * .45; var g = new StreamGeometry();
                    using (var d = g.Open())
                        for (var i = 0; i < nx; i++) for (var k = 0; k < ny; k++)
                        {
                            double a = f[i, k] - at, b = f[i + 1, k] - at, e = f[i + 1, k + 1] - at, l = f[i, k + 1] - at; var n = 0;
                            if (a * b < 0) cut[n++] = new(i + a / (a - b), k); if (b * e < 0) cut[n++] = new(i + 1, k + b / (b - e)); if (l * e < 0) cut[n++] = new(i + l / (l - e), k + 1); if (a * l < 0) cut[n++] = new(i, k + a / (a - l));
                            for (var j = 0; j + 1 < n; j += 2) { d.BeginFigure(new(cut[j].X * w / nx, cut[j].Y * h / ny), false); d.LineTo(new(cut[j + 1].X * w / nx, cut[j + 1].Y * h / ny)); d.EndFigure(false); }
                        }
                    c.DrawGeometry(null, new Pen(new SolidColorBrush(A(s.Light ? Mix(s.Horizon, s.Ink, .15) : white, level % 3 == 0 ? .55 : .28)), Math.Max(.7, h / (level % 3 == 0 ? 480 : 800)), lineCap: PenLineCap.Round), g);
                }
                break;
            }

            case Scene.Window: // a warm room in the evening, with rain on the window
            {
                c.FillRectangle(Line(0, 0, 0, 1, (s.High, 0), (Mix(s.Deep, s.High, .5), .6), (s.Deep, 1)), new(0, 0, w, h));
                for (var i = 0; i < 40 * Math.Max(many, .5); i++) c.FillRectangle(new SolidColorBrush(A(Colors.Black, .05)), new(i * w / (40 * Math.Max(many, .5)), 0, w / 260, h)); // boards on the wall
                Rect hole = new(w * .55, h * .11, w * .38, h * .40);
                c.DrawRectangle(new SolidColorBrush(A(Colors.Black, .35)), null, hole.Inflate(h * .03).Translate(new(h * .008, h * .012)));
                c.DrawRectangle(new SolidColorBrush(Mix(s.Raised, s.Horizon, .14)), null, hole.Inflate(h * .022));
                c.FillRectangle(Line(0, 0, 0, 1, (Color.Parse("#141B3A"), 0), (Color.Parse("#2B3A66"), .6), (Color.Parse("#54507A"), 1)), hole);
                using (c.PushClip(hole))
                {
                    for (var i = 0; i < 30; i++)
                    {
                        var warm = i % 3 == 0 ? Color.Parse("#FF9E6B") : i % 3 == 1 ? Color.Parse("#FFD98A") : Color.Parse("#7FC4FF"); var r = h * R(.008, .030);
                        c.DrawEllipse(new SolidColorBrush(A(warm, R(.10, .38) * (.8 + .2 * Math.Sin(t * R(.3, 1.2) + i)))), null, new(hole.X + R(0, 1) * hole.Width + Math.Sin(t * .06 + i) * h * .01, hole.Y + hole.Height * R(.52, 1.0)), r, r);
                    }
                    for (var i = 0; i < 46; i++)
                    {
                        var x = hole.X + R(0, 1) * hole.Width; var pace = R(.05, .22); var y = hole.Y + (R(0, 1) + t * pace) % 1.0 * hole.Height * 1.1; var tail = h * R(.02, .08);
                        c.FillRectangle(Line(0, 0, 0, 1, (A(Colors.White, 0), 0), (A(Colors.White, .30), 1)), new(x, y - tail, Math.Max(.8, h / 700), tail)); c.DrawEllipse(new SolidColorBrush(A(Colors.White, .5)), null, new(x + h / 1400, y), h * .0022, h * .0032);
                    }
                    c.FillRectangle(Line(0, 0, 1, 1, (A(Colors.White, .10), 0), (A(Colors.White, 0), .4)), hole);
                }
                var bar = new SolidColorBrush(Mix(s.Raised, s.Horizon, .10));
                c.FillRectangle(bar, new(hole.X + hole.Width * .5 - h * .006, hole.Y, h * .012, hole.Height)); c.FillRectangle(bar, new(hole.X, hole.Y + hole.Height * .46, hole.Width, h * .012));
                c.FillRectangle(new SolidColorBrush(Mix(s.Raised, s.Horizon, .24)), new(hole.X - h * .045, hole.Bottom + h * .016, hole.Width + h * .09, h * .020));
                // A lamp hangs at the left. Its light is never quite still.
                var (lx, ly, flame) = (w * .27, h * .15, 1 + .04 * Math.Sin(t * 1.7) + .03 * Math.Sin(t * 4.1));
                c.DrawEllipse(Round((A(s.Horizon, .62 * flame), 0), (A(s.Horizon, .22 * flame), .4), (A(s.Horizon, 0), 1)), null, new(lx, ly + h * .10), w * .42, h * .62);
                c.DrawLine(new Pen(new SolidColorBrush(Mix(s.Deep, Colors.Black, .4)), h * .004), new(lx, 0), new(lx, ly - h * .03));
                c.DrawGeometry(new SolidColorBrush(Mix(s.Raised, Colors.Black, .25)), null, Shape([new(lx - h * .022, ly - h * .035), new(lx + h * .022, ly - h * .035), new(lx + h * .085, ly + h * .02), new(lx - h * .085, ly + h * .02)], true));
                c.DrawEllipse(new SolidColorBrush(Color.Parse("#FFF0CC")), null, new(lx, ly + h * .022), h * .040, h * .012);
                for (var i = 0; i < 36 * many; i++) { var (x, y) = ((R(0, 1) + t * R(-.004, .004) + 1) % 1.0, (R(0, 1) - t * R(.002, .008) + 100) % 1.0); var r = h * R(.0008, .0020); c.DrawEllipse(new SolidColorBrush(A(Color.Parse("#FFE2B0"), R(.15, .6) * Math.Max(0, 1 - Math.Abs(x - .27) * 2.4))), null, new(x * w, y * h), r, r); }
                break;
            }

            case Scene.Shop: // the wall of a store in panels, with the pattern of the carpet in it
            {
                c.FillRectangle(Line(0, 0, 0, 1, (s.High, 0), (s.Deep, .6), (Mix(s.Deep, Colors.Black, .55), 1)), new(0, 0, w, h));
                using (c.PushOpacity(.075)) Shop.Carpet(c, w, h, Shop.Of(s.Theme), t, h * .275);
                for (var x = h * .12; x < w; x += h * .12) { c.FillRectangle(new SolidColorBrush(A(Colors.Black, .22)), new(x, 0, Math.Max(1, h / 700), h)); c.FillRectangle(new SolidColorBrush(A(Colors.White, .05)), new(x + Math.Max(1, h / 700), 0, Math.Max(1, h / 900), h)); }
                // Tubes of light along the ceiling. One of them is old.
                for (var i = 0; i < 3; i++) { var old = i == 2 && (t % 9 is > 7.2 and < 7.3 or > 7.5 and < 7.56) ? .35 : 1; c.DrawEllipse(Round((A(Mix(s.High, Colors.White, .45), .20 * old), 0), (A(s.High, 0), 1)), null, new(w * (.17 + i * .33), 0), w * .20, h * .36); }
                break;
            }

            default: Glow(w * .75, h * .85, w * .7, h * .7, s.Light ? .55 : .4); break;
        }
        void Glow(double x, double y, double rx, double ry, double strength) => c.DrawEllipse(Round((A(s.Horizon, strength), 0), (A(s.Horizon, 0), 1)), null, new(x, y), rx, ry);
    }
}
