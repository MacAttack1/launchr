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
    readonly DispatcherTimer _timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(33) };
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
    static double Pace(Scene s) => s switch { Scene.Silk => 2.4, Scene.Waves => 2, Scene.Rods => 2, Scene.Core => 2, Scene.Blades => 2.4, Scene.Tiles => 2, Scene.Drift => 1.8, _ => 1.2 };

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
            default:
                var (tw, th) = square ? (74.0, 74.0) : (62.0, 93.0);
                for (var i = 0; i < 4; i++) { var grow = i == 0 ? 6 : 0; Tile(34 + i * (tw + 13) - grow, 178 - th - grow, tw + grow * 2, th + grow * 2, i == 0); }
                Words(34, 206, 150); Words(34, 223, 96, false); break;
        }
    }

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

            default: Glow(w * .75, h * .85, w * .7, h * .7, s.Light ? .55 : .4); break;
        }
        void Glow(double x, double y, double rx, double ry, double strength) => c.DrawEllipse(Round((A(s.Horizon, strength), 0), (A(s.Horizon, 0), 1)), null, new(x, y), rx, ry);
    }
}
