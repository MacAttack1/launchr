using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>A point in space. X to the right, Y down, Z away from the viewer.</summary>
public readonly record struct Point3(double X, double Y, double Z)
{
    public static Point3 operator +(Point3 a, Point3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Point3 operator -(Point3 a, Point3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Point3 operator *(Point3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public Point3 Cross(Point3 o) => new(Y * o.Z - Z * o.Y, Z * o.X - X * o.Z, X * o.Y - Y * o.X);
    public double Dot(Point3 o) => X * o.X + Y * o.Y + Z * o.Z;
    public Point3 Unit() { var l = Math.Sqrt(Dot(this)); return l < 1e-9 ? this : this * (1 / l); }
    public Point3 TurnX(double a) { var (s, c) = Math.SinCos(a); return new(X, Y * c - Z * s, Y * s + Z * c); }
    public Point3 TurnY(double a) { var (s, c) = Math.SinCos(a); return new(X * c + Z * s, Y, -X * s + Z * c); }
    public Point3 TurnZ(double a) { var (s, c) = Math.SinCos(a); return new(X * c - Y * s, X * s + Y * c, Z); }
}

/// <summary>Draws a few solid shapes of coloured glass: the faces behind first, then the ones in front, with bright edges.</summary>
public sealed class Glass3D(DrawingContext c, Point middle, double unit)
{
    const double Eye = 5;
    static readonly Point3 Light = new Point3(-.45, -.75, -.5).Unit();

    public Point Flat(Point3 p) { var s = unit * Eye / (Eye + p.Z); return new(middle.X + p.X * s, middle.Y + p.Y * s); }

    static Color Mix(Color a, Color b, double t) { t = Math.Clamp(t, 0, 1); return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t)); }
    static Color A(Color c, double alpha) => Color.FromArgb((byte)(255 * Math.Clamp(alpha, 0, 1)), c.R, c.G, c.B);

    /// <param name="solid">0 for clear glass, 1 for glass that nothing can be seen through.</param>
    public void Draw(IReadOnlyList<Point3> corners, int[][] faces, Color colour, double solid, double shine)
    {
        var heart = corners.Aggregate((a, b) => a + b) * (1.0 / corners.Count);
        var all = faces.Select(f =>
        {
            var normal = (corners[f[1]] - corners[f[0]]).Cross(corners[f[2]] - corners[f[0]]).Unit();
            var centre = f.Select(i => corners[i]).Aggregate((a, b) => a + b) * (1.0 / f.Length);
            if (normal.Dot(centre - heart) < 0) normal *= -1;
            return (Face: f, Normal: normal, Front: normal.Dot(centre - new Point3(0, 0, -Eye)) < 0, Lit: Math.Max(0, normal.Dot(Light)));
        }).OrderBy(f => f.Front);
        foreach (var (face, _, front, lit) in all)
        {
            var g = new StreamGeometry();
            using (var d = g.Open()) { d.BeginFigure(Flat(corners[face[0]]), true); foreach (var i in face.Skip(1)) d.LineTo(Flat(corners[i])); d.EndFigure(true); }
            var body = Mix(Mix(colour, Colors.Black, .6), Mix(colour, Colors.White, .3), .12 + lit * .85);
            var alpha = (front ? .34 : .22) + solid * .5 + lit * .12;
            var fill = new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(1, 1, RelativeUnit.Relative), GradientStops = { new(A(Mix(body, Colors.White, .12 + shine * .2), alpha), 0), new(A(body, alpha * .75), .45), new(A(Mix(body, Colors.Black, .35), alpha), 1) } };
            c.DrawGeometry(fill, new Pen(new SolidColorBrush(A(Mix(colour, Colors.White, front ? .55 : .2), front ? .5 + shine * .4 : .2)), Math.Max(.7, unit * (front ? .008 : .005)), lineJoin: PenLineJoin.Round), g);
        }
    }

    static readonly int[][] BoxFaces = [[0, 1, 2, 3], [4, 5, 6, 7], [0, 1, 5, 4], [1, 2, 6, 5], [2, 3, 7, 6], [3, 0, 4, 7]];
    /// <summary>A block, and on its near side a sign.</summary>
    public void Block(Point3 at, double size, Func<Point3, Point3> turn, Color colour, double solid, double shine, Geometry? sign, Color ink)
    {
        Point3 Corner(double x, double y, double z) => at + turn(new Point3(x, y, z) * (size / 2));
        Point3[] k = [Corner(-1, -1, -1), Corner(1, -1, -1), Corner(1, 1, -1), Corner(-1, 1, -1), Corner(-1, -1, 1), Corner(1, -1, 1), Corner(1, 1, 1), Corner(-1, 1, 1)];
        Draw(k, BoxFaces, colour, solid, shine);
        if (sign is null) return;
        // The sign lies on the front of the block and turns with it. Icons are 24 units wide.
        Point o = Flat(Corner(-.5, -.5, -1)), r = Flat(Corner(.5, -.5, -1)), d = Flat(Corner(-.5, .5, -1));
        if ((r.X - o.X) * (d.Y - o.Y) - (r.Y - o.Y) * (d.X - o.X) <= 0) return; // seen from behind
        using (c.PushTransform(new Matrix((r.X - o.X) / 24, (r.Y - o.Y) / 24, (d.X - o.X) / 24, (d.Y - o.Y) / 24, o.X, o.Y)))
            c.DrawGeometry(null, new Pen(new SolidColorBrush(ink), 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), sign);
    }

    /// <summary>A rod with six sides that points away from the middle of a ring.</summary>
    public void Rod(double angle, double from, double to, double thick, double roll, double tilt, Color colour, double shine)
    {
        var corners = new Point3[12];
        for (var i = 0; i < 6; i++)
        {
            var (s, co) = Math.SinCos(roll + i * Math.PI / 3);
            corners[i] = new Point3(from, co * thick * .8, s * thick * .8).TurnZ(angle).TurnX(tilt);
            corners[i + 6] = new Point3(to, co * thick, s * thick).TurnZ(angle).TurnX(tilt);
        }
        int[][] faces = [[0, 1, 2, 3, 4, 5], [6, 7, 8, 9, 10, 11], .. Enumerable.Range(0, 6).Select(i => new[] { i, (i + 1) % 6, (i + 1) % 6 + 6, i + 6 })];
        Draw(corners, faces, colour, .32, shine);
    }
}

/// <summary>
/// A ring of glass blocks, one for each choice. The chosen one lies at the right, next to its words, faces the viewer and
/// is lit. Choosing the next one turns the ring, and each block rolls over once on its way.
/// </summary>
public sealed class BlockRing : Control
{
    readonly Avalonia.Threading.DispatcherTimer _timer = new(Avalonia.Threading.DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
    Geometry[] _signs = [];
    double _at, _goal, _time;
    long _last, _woken;

    public BlockRing() { ClipToBounds = false; _timer.Tick += (_, _) => Move(); IsHitTestVisible = false; }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); _timer.Stop(); }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); Wake(); }

    /// <summary>Which block is chosen once the ring has come to rest.</summary>
    public int Chosen => _signs.Length == 0 ? 0 : (int)((Math.Round(_goal) % _signs.Length + _signs.Length) % _signs.Length);
    public int Count => _signs.Length;

    public void Show(IEnumerable<string> signs, int at) { _signs = [.. signs.Select(Icon.Shape)]; _goal = _at = at; if (!Motion.Still) _at = at - 1.2; Wake(); InvalidateVisual(); }
    public void Turn(int steps) { _goal += steps; if (Motion.Still) _at = _goal; Wake(); InvalidateVisual(); }
    public void Wake() { _woken = Environment.TickCount64; if (Motion.Still || _timer.IsEnabled || TopLevel.GetTopLevel(this) is null) return; _last = _woken; _timer.Interval = TimeSpan.FromMilliseconds(Motion.Thrifty ? 40 : 16); _timer.Start(); }

    void Move()
    {
        var now = Environment.TickCount64;
        if (Motion.Still || Motion.OnBattery && now - _woken > 45000) { _timer.Stop(); return; } // a device that lies on the table saves its power
        var dt = (now - _last) / 1000.0; _last = now;
        _time += dt;
        _at += (_goal - _at) * (1 - Math.Exp(-dt * 9));
        if (Math.Abs(_goal - _at) < .0005) _at = _goal;
        InvalidateVisual();
    }

    public override void Render(DrawingContext c)
    {
        var (w, h, n) = (Bounds.Width, Bounds.Height, _signs.Length);
        if (n == 0 || w < 1) return;
        var s = Sky.Current;
        // With few choices the blocks would lie far apart, so they take places on a ring of at least five.
        var places = Math.Max(n, 5);
        var size = Math.Min(.46, 2.6 / places);
        var space = new Glass3D(c, new(w * .5, h * .5), h * .36);
        var clear = Color.FromRgb((byte)((s.Ink.R + s.Horizon.R) / 2), (byte)((s.Ink.G + s.Horizon.G) / 2), (byte)((s.Ink.B + s.Horizon.B) / 2));
        var blocks = new List<(double Far, Action Draw)>();
        for (var i = 0; i < n; i++)
        {
            var off = i - _at;
            off -= Math.Round(off / n) * n; // the shortest way around
            if (n < places && Math.Abs(off) > places / 2.0) continue;
            var near = Math.Max(0, 1 - Math.Abs(off)); // 1 for the chosen one
            var angle = off * 2 * Math.PI / places;
            var at = new Point3(Math.Cos(angle), Math.Sin(angle), 0).TurnY(-.32) + new Point3(near * .10, 0, -near * .35);
            var k = i;
            var roll = off * Math.PI / 2; // one side further with every step
            Point3 Turned(Point3 p)
            {
                var idle = (1 - near) * 1.0;
                return p.TurnX(roll * 1.0 + idle * (_time * .35 + k)).TurnY(idle * (.5 + .4 * Math.Sin(_time * .4 + k * 1.7)) - near * .16 * Math.Sin(_time * .8)).TurnZ(idle * .25 * Math.Sin(_time * .3 + k));
            }
            var sign = _signs[i];
            blocks.Add((at.Z, () => space.Block(at, size * (1 + near * .28), Turned, near > .02 ? Blend(clear, s.Lamp, near) : clear, near * .75, near, sign, Color.FromArgb((byte)(110 + 145 * near), 255, 255, 255))));
        }
        foreach (var (_, draw) in blocks.OrderByDescending(b => b.Far)) draw();
    }
    static Color Blend(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
}
