using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>
/// A painted night view for games that come without artwork. The title decides colours and motif, so each game always
/// looks the same, and a library without artwork still looks finished.
/// </summary>
public static class NightScene
{
    public readonly record struct Palette(Color High, Color Low, Color Glow, Color Land);
    static Color C(string s) => Color.Parse(s);
    static readonly Palette[] Palettes =
    [
        new(C("#0B1038"), C("#6A3F97"), C("#FF9A78"), C("#130B2E")), new(C("#04202B"), C("#14727A"), C("#B4F7D2"), C("#03151D")),
        new(C("#1D0A22"), C("#A23A4C"), C("#FFC27D"), C("#19081A")), new(C("#0A1628"), C("#3F6B98"), C("#F0F4FA"), C("#07111F")),
        new(C("#1F1322"), C("#BC7040"), C("#FFE3A0"), C("#1C1014")), new(C("#160932"), C("#8C359F"), C("#FFA3D2"), C("#100722")),
        new(C("#06211E"), C("#358A62"), C("#EFF7B5"), C("#041511")), new(C("#0C1C36"), C("#5496BA"), C("#DDF8FF"), C("#09172A")),
    ];

    static uint Hash(string seed) { uint h = 2166136261; foreach (var ch in seed) h = (h ^ ch) * 16777619; h ^= h >> 15; h *= 2246822519; return h ^ (h >> 13); }
    public static Palette For(string seed) => Palettes[Hash(seed) % (uint)Palettes.Length];

    static readonly Dictionary<(string, int, int), RenderTargetBitmap> Cache = [];
    static readonly Queue<(string, int, int)> Order = new();

    public static Bitmap Get(string seed, int width, int height)
    {
        var key = (seed, width, height);
        if (Cache.TryGetValue(key, out var hit)) return hit;
        var bitmap = new RenderTargetBitmap(new PixelSize(width, height));
        using (var c = bitmap.CreateDrawingContext()) Paint(c, width, height, Hash(seed), For(seed));
        Cache[key] = bitmap; Order.Enqueue(key);
        if (Order.Count > 200) Cache.Remove(Order.Dequeue());
        return bitmap;
    }

    static IBrush Fade(Color top, Color bottom) => new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(top, 0), new(bottom, 1) } };
    static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    static Color Alpha(Color c, double a) => Color.FromArgb((byte)(255 * a), c.R, c.G, c.B);

    static void Paint(DrawingContext c, double w, double h, uint hash, Palette p)
    {
        var random = new Random((int)(hash & 0x7FFFFFFF));
        double R(double a, double b) => a + random.NextDouble() * (b - a);
        var unit = Math.Min(w, h);
        var motif = hash / 8 % 6;
        var horizon = h * (motif is 1 or 2 ? .66 : .72);
        void Shape(IBrush fill, IEnumerable<Point> points) => c.DrawGeometry(fill, null, new PolylineGeometry(points, true));

        c.FillRectangle(new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(p.High, 0), new(Mix(p.High, p.Low, .55), .45), new(p.Low, .68), new(Mix(p.Low, p.Glow, .7), .76) } }, new(0, 0, w, h));
        for (var i = 0; i < 70; i++)
        {
            var (x, y) = (R(0, w), R(0, horizon * .8));
            var size = unit * R(.0015, .0045);
            c.DrawEllipse(new SolidColorBrush(Alpha(Colors.White, R(.25, .9) * (1 - y / h))), null, new(x, y), size, size);
        }

        // The light every scene is built around.
        var (mx, my, mr) = (w * R(.3, .72), h * R(.24, .4), unit * R(.13, .2));
        c.DrawEllipse(new RadialGradientBrush { GradientStops = { new(Alpha(p.Glow, .55), 0), new(Alpha(p.Glow, .16), .45), new(Alpha(p.Glow, 0), 1) } }, null, new(mx, my), mr * 3.6, mr * 3.6);
        c.DrawEllipse(new LinearGradientBrush { StartPoint = new(.2, 0, RelativeUnit.Relative), EndPoint = new(.8, 1, RelativeUnit.Relative), GradientStops = { new(Mix(p.Glow, Colors.White, .45), 0), new(p.Glow, 1) } }, null, new(mx, my), mr, mr);

        void Ridge(double at, double rough, double depth)
        {
            var points = new List<Point> { new(0, h) };
            var steps = Math.Max(7, (int)(w / unit * 7));
            for (var i = 0; i <= steps; i++) points.Add(new(w * i / steps, at - (i % 2 == 0 ? R(.35, 1) : R(0, .4)) * rough));
            points.Add(new(w, h));
            Shape(Fade(Mix(p.Land, p.Low, depth), Mix(p.Land, p.Low, depth * .35)), points);
        }
        void Swell(double at, double amplitude, double length, double depth)
        {
            var phase = R(0, 6);
            var points = new List<Point> { new(0, h) };
            for (var i = 0; i <= 48; i++) points.Add(new(w * i / 48, at + Math.Sin(i / 48.0 * w / length * 6.28 + phase) * amplitude));
            points.Add(new(w, h));
            Shape(Fade(Mix(p.Land, p.Low, depth), p.Land), points);
        }
        void Glitter()
        {
            for (var i = 0; i < 16; i++)
            {
                var t = i / 16.0;
                var half = unit * (.03 + t * .16) * R(.5, 1);
                c.FillRectangle(new SolidColorBrush(Alpha(p.Glow, .75 * (1 - t))), new(mx - half + R(-.02, .02) * unit, horizon + unit * .02 + (h - horizon) * t, half * 2, unit * .008), 2);
            }
        }

        switch (motif)
        {
            case 0: // mountains
                Ridge(horizon, unit * .34, .55); Ridge(h * .82, unit * .26, .28); Ridge(h * .95, unit * .16, .06);
                break;
            case 1: // open sea with a boat
            {
                c.FillRectangle(Fade(Mix(p.Low, p.Land, .35), p.Land), new(0, horizon, w, h - horizon)); Glitter();
                var (bx, by, s) = (w * R(.2, .8), horizon + unit * .05, unit * .11);
                var dark = new SolidColorBrush(p.Land);
                Shape(dark, [new(bx - s, by), new(bx + s, by), new(bx + s * .65, by + s * .38), new(bx - s * .65, by + s * .38)]);
                Shape(dark, [new(bx - s * .08, by - s * .1), new(bx - s * .08, by - s * 1.9), new(bx - s * .85, by - s * .1)]);
                Shape(dark, [new(bx + s * .08, by - s * .1), new(bx + s * .08, by - s * 1.6), new(bx + s * .8, by - s * .1)]);
                Swell(h * .9, unit * .014, unit * .5, .1);
                break;
            }
            case 2: // lighthouse
            {
                c.FillRectangle(Fade(Mix(p.Low, p.Land, .35), p.Land), new(0, horizon, w, h - horizon)); Glitter();
                var left = mx > w / 2;
                var (x, foot, s) = (left ? w * .24 : w * .76, h * .86, unit * .055);
                var top = h * .36;
                var way = left ? 1 : -1;
                Shape(new LinearGradientBrush { StartPoint = new(left ? 0 : 1, .5, RelativeUnit.Relative), EndPoint = new(left ? 1 : 0, .5, RelativeUnit.Relative), GradientStops = { new(Alpha(p.Glow, .7), 0), new(Alpha(p.Glow, 0), 1) } },
                    [new(x, top), new(x + way * w, top - unit * .22), new(x + way * w, top + unit * .1)]);
                var dark = new SolidColorBrush(p.Land);
                Shape(dark, [new(x - s * .7, top + s), new(x + s * .7, top + s), new(x + s * 1.25, foot), new(x - s * 1.25, foot)]);
                c.FillRectangle(dark, new(x - s, top + s * .6, s * 2, s * .4)); c.FillRectangle(new SolidColorBrush(Mix(p.Glow, Colors.White, .5)), new(x - s * .45, top - s * .5, s * .9, s * 1.1));
                Shape(dark, [new(x - s * .7, top - s * .5), new(x, top - s * 1.3), new(x + s * .7, top - s * .5)]);
                c.DrawEllipse(dark, null, new(x, h * 1.0), unit * .5, h * .17);
                break;
            }
            case 3: // city
                foreach (var (at, depth, tall) in new[] { (h * .9, .5, .5), (h, .14, .38) })
                    for (double x = -unit * .05; x < w;)
                    {
                        var (bw, bh) = (unit * R(.09, .2), unit * R(.4, 1) * tall + h * .1);
                        c.FillRectangle(Fade(Mix(p.Land, p.Low, depth), p.Land), new(x, at - bh, bw, h));
                        if (depth < .3) for (var i = 0; i < 9; i++) c.FillRectangle(new SolidColorBrush(Alpha(p.Glow, R(.3, .9))), new(x + bw * (.16 + .26 * (i % 3)), at - bh + unit * (.04 + .05 * (i / 3)) + (random.Next(3) == 0 ? h : 0), bw * .12, unit * .016));
                        x += bw + unit * R(0, .03);
                    }
                break;
            case 4: // pines
                Ridge(horizon, unit * .16, .5);
                foreach (var (at, depth, size) in new[] { (h * .9, .3, .26), (h * 1.03, .04, .42) })
                    for (double x = R(-.1, 0) * unit; x < w + unit * .1; x += unit * size * R(.28, .5))
                    {
                        var s = unit * size * R(.75, 1.15);
                        var fill = new SolidColorBrush(Mix(p.Land, p.Low, depth));
                        for (var i = 0; i < 3; i++) Shape(fill, [new(x, at - s * (1 - i * .24)), new(x + s * (.13 + i * .07), at - s * (.56 - i * .24)), new(x - s * (.13 + i * .07), at - s * (.56 - i * .24))]);
                        c.FillRectangle(fill, new(x - s * .22, at - s * .1, s * .44, h));
                    }
                break;
            default: // ringed world over dunes
                using (c.PushTransform(Matrix.CreateScale(1, .26) * Matrix.CreateRotation(-.35) * Matrix.CreateTranslation(mx, my)))
                    c.DrawEllipse(null, new Pen(new SolidColorBrush(Alpha(Mix(p.Glow, Colors.White, .4), .85)), mr * .13), new(0, 0), mr * 1.75, mr * 1.75);
                Swell(h * .76, unit * .05, unit * 1.3, .55); Swell(h * .86, unit * .045, unit * .95, .25); Swell(h * .95, unit * .03, unit * 1.1, .05);
                break;
        }
    }
}
