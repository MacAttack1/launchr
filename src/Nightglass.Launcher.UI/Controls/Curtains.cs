using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Nightglass.Core.Themes;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>What is seen while the launcher starts. It ends with the name of the product, or at the press of any button.</summary>
public abstract class Curtain : Control
{
    readonly Ticker _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(Motion.Thrifty ? 40 : 11) };
    readonly Stopwatch _clock = new();
    readonly TaskCompletionSource _done = new();
    RenderTargetBitmap? _small;
    double _left = double.NaN;

    /// <summary>In seconds. With reduced motion the finished picture is shown for a shorter time.</summary>
    public abstract double Seconds { get; }
    protected virtual double Leave => .5;
    /// <summary>For pictures of one moment.</summary>
    public double? At { get; set; }
    /// <summary>A button ended it before its time.</summary>
    public bool Skipped { get; private set; }
    /// <summary>Done when the last picture stands still, shortly before it goes. What lies behind has that long to get ready.</summary>
    public Task Still => _still.Task;
    readonly TaskCompletionSource _still = new();

    /// <summary>The start of the arrangement that this theme has: console themes each have one of their own.</summary>
    public static Curtain For(Theme theme) => theme.Layout switch
    {
        Arrangement.Strip => new DustCurtain(), Arrangement.Shelf => new WavesCurtain(), Arrangement.Cross => new RibbonCurtain(), Arrangement.Blocks => new TowersCurtain(),
        Arrangement.Mosaic => new BeamCurtain(), Arrangement.Blades => new OrbCurtain(), Arrangement.Orb => new CoreCurtain(), _ => new LaunchCurtain()
    };

    protected Curtain() { ClipToBounds = true; IsHitTestVisible = false; _timer.Tick += (_, _) => Tick(); }
    double Now => At ?? _clock.Elapsed.TotalSeconds;

    public Task PlayAsync() { _clock.Start(); if (!Motion.Still) _timer.Start(); else DispatcherTimer.RunOnce(Finish, TimeSpan.FromSeconds(1.4)); return _done.Task; }
    /// <summary>Any button ends it early.</summary>
    public void Skip() { if (double.IsNaN(_left) && Now > .3) { Skipped = true; _still.TrySetResult(); if (Motion.Still) Finish(); else _left = Now; } }
    void Finish() { _still.TrySetResult(); _timer.Stop(); _small?.Dispose(); _small = null; _done.TrySetResult(); }
    void Tick()
    {
        if (Now >= Seconds - .35) _still.TrySetResult();
        if (double.IsNaN(_left) && Now >= Seconds) _left = Now;
        if (!double.IsNaN(_left)) { var gone = (Now - _left) / Leave; Opacity = 1 - Math.Clamp(gone, 0, 1); if (gone >= 1) { Finish(); return; } }
        if (Motion.Thrifty && Soft) DrawSmall();
        InvalidateVisual();
    }

    /// <summary>True where the picture may be drawn at half the size without a graphics card. Its words are always sharp.</summary>
    protected virtual bool Soft => true;
    void DrawSmall()
    {
        if (Bounds is not { Width: >= 2, Height: >= 2 } b) return;
        var began = _clock.Elapsed;
        var size = new PixelSize((int)(b.Width / 2), (int)(b.Height / 2));
        if (_small?.PixelSize != size) { _small?.Dispose(); _small = new(size); }
        using (var c = _small.CreateDrawingContext(true)) Paint(c, size.Width, size.Height, Now);
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp((_clock.Elapsed - began).TotalMilliseconds * 1.5, 40, 160));
    }

    public sealed override void Render(DrawingContext c)
    {
        var (w, h, t) = (Bounds.Width, Bounds.Height, Motion.Still && At is null ? Seconds : Now);
        if (w < 1 || h < 1) return;
        if (_small is { } s) c.DrawImage(s, new(0, 0, s.Size.Width, s.Size.Height), new(0, 0, w, h)); else Paint(c, w, h, t);
        Words(c, w, h, t);
    }
    protected abstract void Paint(DrawingContext c, double w, double h, double t);
    protected virtual void Words(DrawingContext c, double w, double h, double t) { }

    protected static double Part(double t, double from, double to) => Math.Clamp((t - from) / (to - from), 0, 1);
    protected static double Out(double x) => 1 - Math.Pow(1 - x, 3);
    protected static double InOut(double x) => x < .5 ? 4 * x * x * x : 1 - Math.Pow(-2 * x + 2, 3) / 2;
    protected static double Soften(double x) => x * x * (3 - 2 * x);
    protected static Color A(Color c, double a) => Color.FromArgb((byte)(255 * Math.Clamp(a, 0, 1)), c.R, c.G, c.B);
    protected static Color Mix(Color a, Color b, double t) { t = Math.Clamp(t, 0, 1); return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t)); }
    protected static void Fill(DrawingContext c, double w, double h, Color top, Color foot) => c.FillRectangle(Fade(0, 0, 0, 1, (top, 0), (foot, 1)), new(0, 0, w, h));
    protected static LinearGradientBrush Fade(double x1, double y1, double x2, double y2, params (Color, double)[] stops) { var b = new LinearGradientBrush { StartPoint = new(x1, y1, RelativeUnit.Relative), EndPoint = new(x2, y2, RelativeUnit.Relative) }; foreach (var (k, at) in stops) b.GradientStops.Add(new(k, at)); return b; }
    protected static void Glow(DrawingContext c, double x, double y, double rx, double ry, Color k, double a)
    {
        if (a <= .004 || rx < .5 || ry < .5) return;
        var b = new RadialGradientBrush(); foreach (var (at, part) in new[] { (0.0, 1.0), (.3, .62), (.6, .22), (1, 0) }) b.GradientStops.Add(new(A(k, a * part), at));
        c.DrawEllipse(b, null, new(x, y), rx, ry);
    }
    protected static StreamGeometry Shape(IEnumerable<Point> points, bool filled) { var g = new StreamGeometry(); using var d = g.Open(); var first = true; foreach (var p in points) { if (first) d.BeginFigure(p, filled); else d.LineTo(p); first = false; } d.EndFigure(filled); return g; }

    /// <summary>The sign and the letters in one line around this point.</summary>
    protected static void Sign(DrawingContext c, double x, double y, double tall, Color ink, Color lamp, double light, Func<int, (double Down, double Light)>? letter = null)
    {
        if (light <= 0) return;
        using (c.PushOpacity(light)) using (c.PushTransform(Matrix.CreateTranslation(-Logo.Width / 2, -20) * Matrix.CreateScale(tall / 32, tall / 32) * Matrix.CreateTranslation(x, y)))
        { Logo.Sign(c, new SolidColorBrush(ink), new SolidColorBrush(lamp)); Logo.Name(c, new SolidColorBrush(ink), letter); }
    }
    protected static double Tall(double w, double h, double part) => Math.Min(h * part, w * .7 / Logo.Width * 32);
}

/// <summary>PS5: fine dust is drawn together out of the dark, blooms softly and leaves the name.</summary>
sealed class DustCurtain : Curtain
{
    public override double Seconds => 3.7;
    protected override void Paint(DrawingContext c, double w, double h, double t)
    {
        var s = Sky.Current; var open = Soften(Part(t, .5, 2.4));
        Fill(c, w, h, Mix(Colors.Black, s.High, open), Mix(Colors.Black, s.Deep, open));
        var bloom = Soften(Part(t, .35, 1.5)) * (1 - .62 * Soften(Part(t, 1.5, 3)));
        Glow(c, w / 2, h / 2, w * (.18 + .55 * open), h * (.14 + .5 * open), Mix(s.Horizon, Colors.White, .25), .75 * bloom);
        Glow(c, w / 2, h / 2, w * .20 * (1 + open), h * .07 * (1 + open), Colors.White, .8 * bloom);
        var random = new Random(5); var warm = Color.Parse("#FFE3B8");
        for (var i = 0; i < 260; i++)
        {
            double angle = random.NextDouble() * 6.283, far = .25 + random.NextDouble() * .95, late = random.NextDouble() * .5, size = random.NextDouble(), drift = random.NextDouble();
            // First inwards on a curve, then slowly out again as if the light had pushed it.
            var into = InOut(Part(t, late, late + 1.25)); var push = Out(Part(t, 1.35, 4.2));
            var r = far * (1 - .86 * into) + push * (.16 + .75 * drift) * far; var turn = angle + 1.5 * into + push * .25 + t * .04;
            var (x, y) = (w / 2 + Math.Cos(turn) * r * w * .55, h / 2 + Math.Sin(turn) * r * h * .60);
            var dot = h / 900 * (.7 + 2.3 * size * size); var twinkle = .65 + .35 * Math.Sin(t * (3 + 5 * drift) + i);
            c.DrawEllipse(new SolidColorBrush(A(Mix(Colors.White, i % 3 == 0 ? warm : s.Horizon, .35), (.25 + .7 * size) * twinkle * Part(t, late * .5, late * .5 + .4))), null, new(x, y), dot, dot);
        }
    }
    protected override void Words(DrawingContext c, double w, double h, double t) =>
        Sign(c, w / 2, h / 2, Tall(w, h, .10) * (1.06 - .06 * Out(Part(t, 1.3, 3))), Sky.Current.Ink, Sky.Current.Ink, Soften(Part(t, 1.3, 2.1)));
}

/// <summary>PS4: a line of light in the dark opens into wide waves, and the blue rises behind them.</summary>
sealed class WavesCurtain : Curtain
{
    public override double Seconds => 6.6;
    protected override double Leave => .8;
    protected override void Paint(DrawingContext c, double w, double h, double t)
    {
        var s = Sky.Current; var day = Soften(Part(t, 1.2, 4.6)); var open = Soften(Part(t, .9, 3.6)); var line = Out(Part(t, .15, 1.5));
        Fill(c, w, h, Mix(Colors.Black, s.High, day), Mix(Colors.Black, s.Deep, day));
        Glow(c, w / 2, h * .5, w * .75 * line, h * (.05 + .5 * open), s.Horizon, .25 + .45 * day);
        var random = new Random(12);
        double R(double a, double b) => a + random.NextDouble() * (b - a);
        for (var i = 0; i < 7; i++)
        {
            var (off, swing, length, speed, thick) = (h * R(-.10, .10), h * R(.05, .15), R(.8, 1.7), R(.25, .55) * (i % 2 == 0 ? 1 : -1), h * R(.05, .18)); var phase = R(0, 6) + t * speed;
            double Y(double x, double more) => h * .5 + open * (off + swing * Math.Sin(x * 6.28 / length + phase) + swing * .45 * Math.Sin(x * 11 / length - phase * 1.3) + more * (.6 + .4 * Math.Sin(x * 5 + phase)));
            // The line begins in the middle and runs to both sides.
            Point At(int k, double more) { var x = .5 + (k / 48.0 - .5) * line; return new(x * w, Y(x, more)); }
            c.DrawGeometry(Fade(0, 0, 0, 1, (A(Colors.White, .20 * open), 0), (A(Colors.White, 0), 1)), null, Shape(Enumerable.Range(0, 49).Select(k => At(k, 0)).Concat(Enumerable.Range(0, 49).Reverse().Select(k => At(k, thick))), true));
            c.DrawGeometry(null, new Pen(Fade(0, 0, 1, 0, (A(Colors.White, 0), 0), (A(Colors.White, .55 - .28 * open), .5), (A(Colors.White, 0), 1)), h / 600), Shape(Enumerable.Range(0, 49).Select(k => At(k, 0)), false));
        }
        for (var i = 0; i < 90; i++)
        {
            double x = (random.NextDouble() + t * R(.006, .03)) % 1, y = .5 + (random.NextDouble() - .5) * .75 * open + .02 * Math.Sin(t * R(.4, 1.2) + i), r = h / 1000 * R(.8, 3);
            c.DrawEllipse(new SolidColorBrush(A(Colors.White, R(.1, .6) * Part(t, 1, 2.6) * (.6 + .4 * Math.Sin(t * 2 + i)))), null, new(x * w, y * h), r, r);
        }
        Glow(c, w / 2, h / 2, w * .34, h * .16, Colors.White, .34 * Math.Sin(Math.PI * Part(t, 2.2, 5.6)));
    }
    protected override void Words(DrawingContext c, double w, double h, double t) => Sign(c, w / 2, h / 2, Tall(w, h, .105), Sky.Current.Ink, Sky.Current.Ink, Soften(Part(t, 2.9, 4.3)));
}

/// <summary>PS3: a ribbon of fine threads is drawn across the dark, and the colour of the evening comes up behind it.</summary>
sealed class RibbonCurtain : Curtain
{
    public override double Seconds => 6.6;
    protected override double Leave => .8;
    protected override void Paint(DrawingContext c, double w, double h, double t)
    {
        var s = Sky.Current; var dusk = Soften(Part(t, 1.4, 4.8)); var run = InOut(Part(t, .3, 3.6)) * 1.1;
        Fill(c, w, h, Mix(Colors.Black, s.High, dusk), Mix(Colors.Black, s.Deep, dusk));
        Glow(c, w * .5, h * .55, w * .85, h * .55, s.Horizon, .42 * dusk);
        double Edge(double x, double e) => h * (.52 + .14 * Math.Sin(x * 3.4 + t * .42 + e * 1.0) + .05 * Math.Sin(x * 7.6 - t * .5 + e * 2.2) + (e - .5) * (.03 + .24 * Math.Pow(Math.Sin(x * 2.3 + .4 + t * .16), 2)));
        const int threads = 34;
        for (var i = 0; i <= threads; i++)
        {
            var e = i / (double)threads; var middle = 1 - Math.Abs(e - .5) * 1.4;
            var pen = new Pen(Fade(0, 0, 1, 0, (A(Colors.White, .02), 0), (A(Colors.White, .34 * middle), .45), (A(Colors.White, .30 * middle), .85), (A(Colors.White, 0), 1)), Math.Max(.6, h / 1000));
            c.DrawGeometry(null, pen, Shape(Enumerable.Range(0, 65).Select(k => k / 64.0 * run).Select(x => new Point(x * w, Edge(x, e))), false));
        }
        c.DrawGeometry(Fade(0, 0, 1, 0, (A(Colors.White, .02), 0), (A(Colors.White, .20), .6), (A(Colors.White, .02), 1)), null, Shape(Enumerable.Range(0, 65).Select(k => k / 64.0 * run).Select(x => new Point(x * w, Edge(x, .1))).Concat(Enumerable.Range(0, 65).Reverse().Select(k => k / 64.0 * run).Select(x => new Point(x * w, Edge(x, .9)))), true));
        // The head of the ribbon is bright while it runs.
        if (run < 1.08) { Glow(c, run * w, Edge(run, .5), w * .10, h * .05, Colors.White, .45 * Part(t, .3, 1)); Glow(c, run * w, Edge(run, .5), h * .04, h * .06, Colors.White, .8 * Part(t, .3, 1)); };
        var random = new Random(31);
        for (var i = 0; i < 70; i++)
        {
            double x = random.NextDouble(), e = random.NextDouble() * 1.6 - .3, r = h / 1000 * (.8 + 2.4 * random.NextDouble()), own = random.NextDouble();
            if (x > run) continue;
            c.DrawEllipse(new SolidColorBrush(A(Colors.White, .75 * Math.Pow(.5 + .5 * Math.Sin(t * (1.5 + 3 * own) + i), 4))), null, new(x * w, Edge(x, e) + h * .03 * Math.Sin(t * .7 + i)), r, r);
        }
    }
    protected override void Words(DrawingContext c, double w, double h, double t) => Sign(c, w * .66, h * .70, Tall(w, h, .075), Sky.Current.Ink, Sky.Current.Ink, Soften(Part(t, 3.1, 4.4)));
}

/// <summary>PS2: a slow flight over glass towers in blue fog, then blocks that circle in the dark until the name is there.</summary>
sealed class TowersCurtain : Curtain
{
    public override double Seconds => 8.8;
    protected override double Leave => .7;
    const double Change = 4.9;
    protected override void Paint(DrawingContext c, double w, double h, double t)
    {
        var s = Sky.Current; c.FillRectangle(Brushes.Black, new(0, 0, w, h));
        var gone = Soften(Part(t, Change - .7, Change + .1));
        if (gone < 1) using (c.PushOpacity(Soften(Part(t, .1, 1.3)) * (1 - gone))) Town(c, w, h, t, s);
        if (t > Change - .2) using (c.PushOpacity(Soften(Part(t, Change - .2, Change + .9)))) Blocks(c, w, h, t - Change, s);
    }

    static void Town(DrawingContext c, double w, double h, double t, Sky s)
    {
        Color fog = Mix(s.High, s.Horizon, .35), glass = Mix(s.Lamp, s.Horizon, .45);
        Fill(c, w, h, Mix(Colors.Black, fog, .55), Mix(Colors.Black, fog, .18));
        Glow(c, w * .5, h * .42, w * .7, h * .6, Mix(fog, s.Lamp, .4), .30 + .35 * Math.Sin(Math.PI * Part(t, .5, 3.2)));
        // The view sinks towards the towers, moves on and turns a little.
        var e = Soften(Part(t, 0, Change + .5)); var (high, ahead, turn) = (11.5 - 5.2 * e, -9 + 6.5 * e, -.35 + .6 * e);
        var (sp, cp) = Math.SinCos(.92 - .16 * e); // looking down
        (Point At, double Far) See(double x, double y, double z)
        {
            var p = new Point3(x, 0, z).TurnY(turn); double dx = p.X, dy = y - high, dz = p.Z - ahead;
            double up = dy * cp + dz * sp, far = dz * cp - dy * sp; far = Math.Max(.4, far);
            return (new(w / 2 + dx / far * h * .95, h * .5 - up / far * h * .95), far);
        }
        var random = new Random(77); var towers = new List<(double Far, double X, double Z, double R, double Tall, double Tint)>();
        for (var i = -7; i <= 7; i++) for (var k = -5; k <= 11; k++)
        {
            double tall = Math.Pow(random.NextDouble(), 2.2) * 4.2 + .15, r = .26 + random.NextDouble() * .16, tint = random.NextDouble();
            if (random.NextDouble() < .16) continue;
            towers.Add((See(i * 1.12, 0, k * 1.12).Far, i * 1.12, k * 1.12, r, tall, tint));
        }
        var pen = h / 900;
        foreach (var (far, x, z, r, full, tint) in towers.OrderByDescending(q => q.Far))
        {
            var tall = full * Out(Part(t, .2 + tint * .8, 2.2 + tint));
            var clear = Math.Clamp(1.25 - far / 15, .05, 1); var body = Mix(glass, s.Ink, tint * .25);
            Point[] top = [See(x - r, tall, z - r).At, See(x + r, tall, z - r).At, See(x + r, tall, z + r).At, See(x - r, tall, z + r).At], foot = [See(x - r, 0, z - r).At, See(x + r, 0, z - r).At, See(x + r, 0, z + r).At, See(x - r, 0, z + r).At];
            if (top.All(p => p.X < -w * .1) || top.All(p => p.X > w * 1.1) || top.All(p => p.Y > h * 1.1) && foot.All(p => p.Y > h * 1.1)) continue;
            for (var i = 0; i < 4; i++)
            {
                var n = (i + 1) % 4; // only the sides that face the viewer
                if ((top[n].X - top[i].X) * (foot[i].Y - top[i].Y) - (top[n].Y - top[i].Y) * (foot[i].X - top[i].X) <= 0) continue;
                c.DrawGeometry(Fade(0, 0, 0, 1, (A(Mix(body, Colors.Black, i % 2 == 0 ? .25 : .5), .85 * clear), 0), (A(Mix(body, Colors.Black, .85), .55 * clear), 1)), new Pen(new SolidColorBrush(A(s.Ink, .16 * clear)), pen), Shape([top[i], top[n], foot[n], foot[i]], true));
            }
            c.DrawGeometry(new SolidColorBrush(A(Mix(body, Colors.White, .30), .9 * clear)), new Pen(new SolidColorBrush(A(Colors.White, .45 * clear)), pen), Shape(top, true));
        }
        // Lights that wander between the towers and leave a trail.
        Color[] lights = [s.Lamp, Color.Parse("#FF7A8A"), Color.Parse("#8CFFB0"), Color.Parse("#FFE07A"), s.Ink];
        for (var i = 0; i < 5; i++)
        {
            (Point At, double Far) Place(double q) => See(4.6 * Math.Sin(q * .5 + i * 1.9), 1.4 + .8 * Math.Sin(q * .7 + i), 2.6 + 4 * Math.Cos(q * .42 + i * 2.6));
            for (var k = 14; k >= 0; k--) { var (at, far) = Place(t * 1.5 - k * .07); var r = h * .085 / far * (1 - k * .05); Glow(c, at.X, at.Y, r * (k == 0 ? 2.6 : 1), r * (k == 0 ? 2.6 : 1), k == 0 ? Mix(lights[i], Colors.White, .4) : lights[i], (k == 0 ? .95 : .34 * (1 - k / 15.0)) * Part(t, .7, 1.6)); }
        }
    }

    static void Blocks(DrawingContext c, double w, double h, double t, Sky s)
    {
        Glow(c, w * .5, h * .5, w * .6, h * .55, s.Horizon, .34);
        var space = new Glass3D(c, new(w / 2, h / 2), h * .42); var near = Out(Part(t, 0, 2.4)); const int count = 9;
        Enumerable.Range(0, count).Select(i =>
        {
            var angle = i * 6.283 / count + t * 1.15 + (1 - near) * 2.6; var r = 1.35 + (1 - near) * 2.2;
            return (I: i, At: new Point3(Math.Cos(angle) * r, .10 * Math.Sin(angle * 2), Math.Sin(angle) * r).TurnX(-.42));
        }).OrderByDescending(b => b.At.Z).ToList().ForEach(b => space.Block(b.At, .30, p => p.TurnX(t * .9 + b.I).TurnY(t * 1.1 + b.I * .7), Mix(s.Ink, b.I % 3 == 0 ? s.Lamp : s.Horizon, .85), .3, .6, null, default));
    }
    protected override void Words(DrawingContext c, double w, double h, double t)
    {
        Glow(c, w / 2, h / 2, w * .30, h * .12, Sky.Current.Lamp, .30 * Part(t, 6, 7));
        Sign(c, w / 2, h / 2, Tall(w, h, .10), Sky.Current.Ink, Sky.Current.Lamp, 1 - .999 * (1 - Part(t, 5.9, 6)), i => (0, Soften(Part(t, 6 + i * .09, 6.7 + i * .09))));
    }
}

/// <summary>Xbox Series: the sign lights up out of a green haze, quickly, as those devices do.</summary>
sealed class BeamCurtain : Curtain
{
    public override double Seconds => 2.7;
    protected override void Paint(DrawingContext c, double w, double h, double t)
    {
        var s = Sky.Current; var on = Out(Part(t, .1, .9)); var rest = Soften(Part(t, 1.1, 2.6));
        Fill(c, w, h, Mix(Colors.Black, s.High, .7 * rest), Mix(Colors.Black, s.Deep, rest));
        Glow(c, w / 2, h * (1.05 - .25 * on), w * (.35 + .4 * on), h * (.35 + .4 * on), s.Horizon, .75 * on * (1 - .45 * rest));
        var ring = Out(Part(t, .35, 1.7));
        for (var i = 0; i < 3; i++) { var r = h * (.12 + (.55 + i * .12) * ring); c.DrawEllipse(null, new Pen(new SolidColorBrush(A(Mix(s.Lamp, Colors.White, .4), .55 * (1 - ring) * Part(t, .35, .5))), h * (.010 - i * .003)), new(w / 2, h / 2), r, r); }
        Glow(c, w / 2, h / 2, h * .42, h * .42, s.Lamp, .55 * Math.Sin(Math.PI * Part(t, .2, 1.6)));
    }
    protected override void Words(DrawingContext c, double w, double h, double t)
    {
        var s = Sky.Current; var most = Tall(w, h, .13); var side = InOut(Part(t, .95, 1.6)); var pop = 1.7 - .7 * side; pop *= .82 + .18 * Out(Part(t, .15, .7)); var middle = 16.5 + (Logo.Width / 2 - 16.5) * side;
        using (c.PushOpacity(Soften(Part(t, .15, .55)))) using (c.PushTransform(Matrix.CreateTranslation(-middle, -18) * Matrix.CreateScale(most / 32 * pop, most / 32 * pop) * Matrix.CreateTranslation(w / 2, h / 2)))
        { Logo.Sign(c, new SolidColorBrush(s.Ink), new SolidColorBrush(s.Lamp)); Logo.Name(c, new SolidColorBrush(s.Ink), i => (0, Soften(Part(t, 1.2 + i * .05, 1.55 + i * .05)))); }
    }
}

/// <summary>Xbox 360: green ribbons whirl together on white and close into a silver ball that carries the sign.</summary>
sealed class OrbCurtain : Curtain
{
    public override double Seconds => 6.4;
    protected override double Leave => .7;
    static double Ball(double t) => Soften(Part(t, 1.7, 2.8)) * (1 + .10 * Math.Sin(Math.PI * Part(t, 2.4, 3.3)));
    protected override void Paint(DrawingContext c, double w, double h, double t)
    {
        var s = Sky.Current; Fill(c, w, h, s.High, s.Deep); Glow(c, w / 2, h * .44, w * .5, h * .6, Colors.White, .9);
        var (x0, y0, ball) = (w / 2, h * .43, Ball(t));
        Glow(c, x0, y0, h * .62, h * .62, s.Horizon, .45 * Part(t, 1.6, 3) * (.8 + .2 * Math.Sin(t * 2.4)));
        for (var i = 0; i < 3; i++) { var wave = Out(Part(t, 2.7 + i * .55, 4.5 + i * .55)); if (wave is > 0 and < 1) c.DrawEllipse(null, new Pen(new SolidColorBrush(A(s.Horizon, .75 * (1 - wave))), h * .016 * (1 - wave) + 1), new(x0, y0), h * (.18 + .62 * wave), h * (.18 + .62 * wave)); }
        // Each ribbon is a band along a spiral. It gets shorter and closer until it lies on the ball.
        for (var i = 0; i < 6; i++)
        {
            var come = Out(Part(t, .05 + i * .12, 2.3 + i * .08)); var leave = Part(t, 2.5, 3.3); if (come <= 0 || leave >= 1) continue;
            var start = i * 1.047 + t * (2.6 - 1.2 * come); var far = h * (.95 - .74 * come); var long_ = 2.2 + .6 * (i % 2); var tilt = .55 + .45 * come;
            Point At(double q, double side) { var a = start - q * long_; var r = far * (1 + q * .55 * (1 - .8 * come)) + side * h * .028 * Math.Sin(Math.PI * q); return new(x0 + Math.Cos(a) * r, y0 + Math.Sin(a) * r * tilt); }
            var colour = i % 2 == 0 ? s.Horizon : Mix(s.Lamp, s.Raised, .35);
            c.DrawGeometry(new SolidColorBrush(A(colour, .8 * Math.Min(1, come * 3) * (1 - leave))), null, Shape(Enumerable.Range(0, 41).Select(k => At(k / 40.0, 1)).Concat(Enumerable.Range(0, 41).Reverse().Select(k => At(k / 40.0, -1))), true));
        }
        if (ball <= 0) return;
        var q0 = h * .185 * ball;
        c.DrawEllipse(new RadialGradientBrush { GradientStops = { new(A(Colors.Black, .30 * ball), 0), new(A(Colors.Black, 0), 1) } }, null, new(x0, y0 + q0 * 1.28), q0 * 1.05, q0 * .16);
        c.DrawEllipse(new RadialGradientBrush { Center = new(.38, .30, RelativeUnit.Relative), GradientOrigin = new(.34, .24, RelativeUnit.Relative), RadiusX = new(.72, RelativeUnit.Relative), RadiusY = new(.72, RelativeUnit.Relative), GradientStops = { new(Colors.White, 0), new(Color.Parse("#E3E8E0"), .45), new(Color.Parse("#A9B3A4"), .85), new(Color.Parse("#87927F"), 1) } }, null, new(x0, y0), q0, q0);
        c.DrawEllipse(null, new Pen(new SolidColorBrush(A(s.Horizon, .95)), q0 * .045), new(x0, y0), q0 * .80, q0 * .80);
        Glow(c, x0, y0 + q0 * .55, q0 * .7, q0 * .4, s.Horizon, .5);
    }
    protected override void Words(DrawingContext c, double w, double h, double t)
    {
        var s = Sky.Current; var k = h * .185 * Ball(t) / 27;
        if (k > 0) using (c.PushOpacity(Soften(Part(t, 2.3, 3)))) using (c.PushTransform(Matrix.CreateTranslation(-15.5, -16.5) * Matrix.CreateScale(k, k) * Matrix.CreateTranslation(w / 2, h * .43))) Logo.Sign(c, new SolidColorBrush(s.Lamp), new SolidColorBrush(s.Horizon));
        Sign(c, w / 2, h * .78, Tall(w, h, .075), s.Ink, s.Lamp, Soften(Part(t, 3.2, 4.2)));
    }
}

/// <summary>First Xbox: something green boils in the dark, throws out arms of light, bursts, and the name stands in its glow.</summary>
sealed class CoreCurtain : Curtain
{
    public override double Seconds => 7.5;
    protected override double Leave => .7;
    const double Burst = 4.5;
    protected override void Paint(DrawingContext c, double w, double h, double t)
    {
        var s = Sky.Current; c.FillRectangle(Brushes.Black, new(0, 0, w, h));
        var (x0, y0) = (w / 2, h / 2); var grow = Soften(Part(t, 0, 3.4)); var burst = Part(t, Burst, Burst + .9); var hot = Mix(s.Lamp, Colors.White, .45);
        if (t < Burst + .5) using (c.PushOpacity(1 - Part(t, Burst + .1, Burst + .5)))
        {
            var beat = 1 + .05 * Math.Sin(t * 7) + .30 * Math.Pow(Part(t, 3.7, Burst), 2); var r0 = h * (.07 + .17 * grow) * beat;
            Glow(c, x0, y0, r0 * 4.2, r0 * 3.4, s.Horizon, .30 + .45 * grow);
            double Edge(double a, int layer) => r0 * (1 - layer * .24) * (1 + .13 * Math.Sin(a * 3 + t * (2.1 + layer)) + .09 * Math.Sin(a * 5 - t * 3.1 + layer * 2) + .05 * Math.Sin(a * 9 + t * 4.7));
            // Arms of light reach out, bend and fall back.
            for (var i = 0; i < 11; i++)
            {
                var life = (t * .55 + i * .37) % 1; var reach = r0 * (1 + 2.3 * grow * Math.Sin(Math.PI * life)); var a = i * 2.4 + Math.Floor(t * .55 + i * .37) * 1.7;
                Point P(double q) { var b = a + .7 * Math.Sin(q * 2.6 + t * 2 + i) * q; var r = r0 * .6 + (reach - r0 * .6) * q; return new(x0 + Math.Cos(b) * r, y0 + Math.Sin(b) * r * .9); }
                var path = Shape(Enumerable.Range(0, 17).Select(k => P(k / 16.0)), false); var light = Math.Sin(Math.PI * life) * grow;
                c.DrawGeometry(null, new Pen(new SolidColorBrush(A(s.Horizon, .45 * light)), h * .022, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), path);
                c.DrawGeometry(null, new Pen(new SolidColorBrush(A(hot, .85 * light)), h * .005, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), path);
                var tip = P(1); Glow(c, tip.X, tip.Y, h * .035, h * .035, hot, .8 * light);
            }
            for (var layer = 0; layer < 4; layer++)
                c.DrawGeometry(new RadialGradientBrush { GradientStops = { new(A(Mix(s.Horizon, hot, .25 + layer * .25), .75), 0), new(A(Mix(s.Horizon, Colors.Black, .45 - layer * .12), .85), 1) } }, new Pen(new SolidColorBrush(A(hot, .35 + .15 * layer)), h * .003), Shape(Enumerable.Range(0, 72).Select(k => k / 72.0 * 6.2832).Select(a => { var r = Edge(a, layer); return new Point(x0 + Math.Cos(a) * r, y0 + Math.Sin(a) * r); }), true));
            // Bubbles come up at its skin.
            for (var i = 0; i < 14; i++) { var life = (t * (.7 + i % 3 * .2) + i * .29) % 1; var a = i * 1.9; var r = Edge(a, 0) * (.55 + .55 * life); var size = r0 * .13 * Math.Sin(Math.PI * life); if (size > .3) c.DrawEllipse(new SolidColorBrush(A(hot, .35)), new Pen(new SolidColorBrush(A(Colors.White, .5)), h * .0016), new(x0 + Math.Cos(a) * r, y0 + Math.Sin(a) * r), size, size); }
        }
        if (burst > 0)
        {
            var calm = Soften(Part(t, Burst + .3, 6.2)); Glow(c, x0, y0, w * .55, h * .55, s.Horizon, .65 * Math.Min(1, burst * 4) * (1 - .25 * calm));
            Glow(c, x0, y0, w * .36, h * .10, s.Lamp, .55 * calm);
            var ring = Out(burst); if (ring < 1) for (var i = 0; i < 2; i++) c.DrawEllipse(null, new Pen(new SolidColorBrush(A(hot, .9 * (1 - ring))), h * .05 * (1 - ring) + 1), new(x0, y0), w * .7 * ring * (1 - i * .25), h * .7 * ring * (1 - i * .25));
            var random = new Random(9);
            for (var i = 0; i < 80; i++) { double a = random.NextDouble() * 6.283, v = .2 + random.NextDouble(), r = Out(Part(t, Burst, Burst + 1.6)) * v * w * .6, size = h / 260 * (1 - Part(t, Burst, Burst + 1.6)); if (size > .2) c.DrawEllipse(new SolidColorBrush(A(hot, .9)), null, new(x0 + Math.Cos(a) * r, y0 + Math.Sin(a) * r * .7), size, size); }
            // One bright moment, which fades in the time of a breath and does not flicker.
            c.FillRectangle(new SolidColorBrush(A(hot, .60 * Math.Pow(1 - Part(t, Burst, Burst + .8), 2))), new(0, 0, w, h));
        }
    }
    protected override void Words(DrawingContext c, double w, double h, double t) => Sign(c, w / 2, h / 2, Tall(w, h, .12) * (1.25 - .25 * Out(Part(t, Burst + .15, Burst + 1.3))), Sky.Current.Ink, Sky.Current.Lamp, Soften(Part(t, Burst + .15, Burst + .8)));
}
