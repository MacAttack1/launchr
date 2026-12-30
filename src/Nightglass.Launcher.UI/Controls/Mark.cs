using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>
/// The product's sign and its name, drawn from the same 45 degree cuts. The sign is an L at the moment of a launch: its stem
/// has just left its foot. The drawings are in a square of 32, with the letters' feet at 31.
/// </summary>
public static class Logo
{
    public static readonly Geometry Stem = StreamGeometry.Parse("M5 9.5L13.5 1V14.5L5 23Z"), Foot = StreamGeometry.Parse("M5 26.5L13.5 18V22.5H28L19.5 31H5Z");
    static readonly Geometry[] Letters =
    [
        StreamGeometry.Parse("F0M0 31V16.1L6.6 9.5H19.5V31H13.8V24.9H5.7V31ZM5.7 19.2H13.8V15.2H7.9L5.7 17.4Z"), // A
        StreamGeometry.Parse("M0 9.5H5.7V25.3H11.6L13.8 23.1V9.5H19.5V24.4L12.9 31H0Z"), // U
        StreamGeometry.Parse("M0 31V9.5H6.3L13.8 22.1V9.5H19.5V31H13.2L5.7 18.4V31Z"), // N
        StreamGeometry.Parse("M6.6 9.5H19.5L13.8 15.2H7.9L5.7 17.4V25.3H19.5L13.8 31H0V16.1Z"), // C
        StreamGeometry.Parse("M0 9.5H5.7V17.4H13.8V9.5H19.5V31H13.8V23.1H5.7V31H0Z"), // H
        StreamGeometry.Parse("F0M0 9.5H19.5V18.8L14.9 23.4L19.5 28V31H13.8V29.9L8.8 24.9H5.7V31H0ZM5.7 14.8V19.9H11.6L13.8 17.7V14.8Z"), // R
    ];
    const double First = 30.5, Pitch = 23.1;
    /// <summary>The width of the whole name in the same units.</summary>
    public const double Width = First + Pitch * 6 - 3.6 + .5;

    /// <param name="letter">For each letter how far below its place it is and how visible.</param>
    public static void Name(DrawingContext c, IBrush ink, Func<int, (double Down, double Light)>? letter = null)
    {
        for (var i = 0; i < Letters.Length; i++)
        {
            var (down, light) = letter?.Invoke(i) ?? (0, 1);
            if (light <= 0) continue;
            using (c.PushOpacity(light)) using (c.PushTransform(Matrix.CreateTranslation(First + i * Pitch, down))) c.DrawGeometry(ink, null, Letters[i]);
        }
    }
    public static void Sign(DrawingContext c, IBrush ink, IBrush lamp) { c.DrawGeometry(ink, null, Stem); c.DrawGeometry(lamp, null, Foot); }
}

/// <summary>The sign, or with <paramref name="name"/> the sign as the first letter of the whole name.</summary>
public sealed class Mark : Control
{
    readonly double _height; readonly bool _name;
    public Mark(double height, bool name = false)
    {
        (_height, _name) = (height, name);
        Height = height; Width = name ? height * Logo.Width / 32 : height; VerticalAlignment = VerticalAlignment.Center;
        if (name) Avalonia.Automation.AutomationProperties.SetName(this, Product.Name);
    }
    // Pages are built again after every change of theme, so an old one must not stay known to the theme.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); Sky.Changed += InvalidateVisual; }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); Sky.Changed -= InvalidateVisual; }
    public override void Render(DrawingContext c)
    {
        IBrush ink = new SolidColorBrush(Sky.Current.Ink), lamp = new SolidColorBrush(Sky.Current.Lamp);
        using (c.PushTransform(Matrix.CreateScale(_height / 32, _height / 32))) { Logo.Sign(c, ink, lamp); if (_name) Logo.Name(c, ink); }
    }
}

/// <summary>
/// What is seen while the launcher starts. The L is put together, shakes, and its stem takes off. The view follows it past
/// the stars until it comes to rest and the other letters of the name join it.
/// </summary>
public sealed class LaunchCurtain : Control
{
    /// <summary>In seconds. With reduced motion the finished name is shown for a shorter time.</summary>
    public const double Length = 4.2, Leave = .5;
    readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(Motion.Thrifty ? 40 : 15) };
    readonly Stopwatch _clock = new();
    readonly TaskCompletionSource _done = new();
    double _left = double.NaN;
    /// <summary>For pictures of one moment.</summary>
    public double? At { get; init; }

    public LaunchCurtain() { ClipToBounds = true; IsHitTestVisible = false; _timer.Tick += (_, _) => Tick(); }
    double Now => At ?? _clock.Elapsed.TotalSeconds;

    public Task PlayAsync() { _clock.Start(); if (!Motion.Still) _timer.Start(); else DispatcherTimer.RunOnce(Finish, TimeSpan.FromSeconds(1.4)); return _done.Task; }
    /// <summary>Any button ends it early.</summary>
    public void Skip() { if (double.IsNaN(_left) && Now > .3) { if (Motion.Still) Finish(); else _left = Now; } }
    void Finish() { _timer.Stop(); _done.TrySetResult(); }
    void Tick()
    {
        if (double.IsNaN(_left) && Now >= Length) _left = Now;
        if (!double.IsNaN(_left)) { var gone = (Now - _left) / Leave; Opacity = 1 - Math.Clamp(gone, 0, 1); if (gone >= 1) { Finish(); return; } }
        InvalidateVisual();
    }

    static double Part(double t, double from, double to) => Math.Clamp((t - from) / (to - from), 0, 1);
    static double Out(double x) => 1 - Math.Pow(1 - x, 3);
    static double InOut(double x) => x < .5 ? 4 * x * x * x : 1 - Math.Pow(-2 * x + 2, 3) / 2;
    static Color A(Color c, double a) => Color.FromArgb((byte)(255 * Math.Clamp(a, 0, 1)), c.R, c.G, c.B);

    public override void Render(DrawingContext c)
    {
        var (w, h, s, t) = (Bounds.Width, Bounds.Height, Sky.Current, Motion.Still && At is null ? Length : Now);
        if (w < 1 || h < 1) return;
        IBrush ink = new SolidColorBrush(s.Ink), lamp = new SolidColorBrush(s.Lamp);
        c.FillRectangle(new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(s.High, 0), new(s.Deep, 1) } }, new(0, 0, w, h));

        // How fast the stem flies: nothing, then quickly, then slowly to rest.
        double charge = Part(t, .95, 1.55), flight = Part(t, 1.55, 2.75), speed = Math.Sin(Math.PI * Math.Pow(flight, .7));
        double passed = InOut(flight) * 9; // screens of sky that went by
        var glow = .25 + .45 * charge * (1 - flight) + .35 * speed;
        c.DrawEllipse(new RadialGradientBrush { GradientStops = { new(A(s.Horizon, glow), 0), new(A(s.Horizon, 0), 1) } }, null, new(w / 2, h * (.62 + .5 * InOut(flight) * (1 - Part(t, 2.4, 3)))), w * .6, h * .7);
        var random = new Random(17);
        for (var i = 0; i < 90; i++)
        {
            var near = .25 + random.NextDouble() * .75; var x = random.NextDouble() * w; var y = (random.NextDouble() + passed * near * .5 + t * .01) % 1.0 * (h * 1.3) - h * .15;
            var streak = 1.5 + speed * h * .20 * near; var thick = Math.Max(1, h / 700 * (.7 + near));
            c.DrawRectangle(new SolidColorBrush(A(s.Ink, (.10 + .5 * near) * Part(t, 0, .5))), null, new Rect(x, y - streak, thick, streak), thick / 2, thick / 2);
        }

        // The sign alone is large and in the middle. It makes room for the name when it has landed.
        var settle = InOut(Part(t, 2.45, 3.05));
        var most = Math.Min(h * .16, w * .72 / Logo.Width * 32) / 32; // so that the name fits a narrow screen
        var scale = most * (1.9 - .9 * settle);
        var middle = 16.5 + (Logo.Width / 2 - 16.5) * settle;
        using (c.PushTransform(Matrix.CreateTranslation(-middle, -17) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(w / 2, h * .5)))
        {
            // The foot stays on the ground and falls back out of the picture, then waits where the stem comes to rest.
            var (foot, back) = (Out(Part(t, .1, .55)), Out(Part(t, 2.25, 2.75)));
            var fall = flight <= 0 ? 0 : back > 0 ? (1 - back) * 60 : Math.Pow(Part(t, 1.55, 2.0), 2) * 90;
            if (flight <= 0 || back > 0 || fall < 89) using (c.PushOpacity(foot)) using (c.PushTransform(Matrix.CreateTranslation((1 - foot) * -22, fall))) c.DrawGeometry(lamp, null, Logo.Foot);

            var land = Out(Part(t, .45, .85));
            var shake = charge * (1 - Part(t, 1.7, 2.1)) * .35;
            var (dx, dy) = (Math.Sin(t * 91) * shake, Math.Cos(t * 77) * shake * .6);
            // Closed before the launch, open after it.
            var gap = 3.5 * (1 - Out(Part(t, 1.5, 1.75)));
            var lead = -5 * speed; // it runs a little ahead of the view
            if (speed > .02 || charge > 0 && flight < 1)
            {
                var burn = Math.Max(speed, charge * .35); var flick = 1 + .12 * Math.Sin(t * 60);
                for (var i = 0; i < 3; i++)
                {
                    double at = 5 + i * 2.83, long_ = (12 + 26 * burn) * burn * flick * (i == 1 ? 1.25 : .8), top = 23 - i * 2.83 + gap + lead + .6;
                    c.DrawGeometry(new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(A(Colors.White, .95 * burn), 0), new(A(s.Lamp, .9 * burn), .22), new(A(s.Horizon, .5 * burn), .6), new(A(s.Horizon, 0), 1) } }, null,
                        new PolylineGeometry([new(at, top), new(at + 2.83, top - 2.83), new(at + 2.83, top - 2.83 + long_), new(at, top + long_)], true));
                }
            }
            using (c.PushOpacity(land)) using (c.PushTransform(Matrix.CreateTranslation(dx, (1 - land) * -14 + gap + lead + dy))) c.DrawGeometry(ink, null, Logo.Stem);
            Logo.Name(c, ink, i => (14 * (1 - Out(Part(t, 2.7 + i * .07, 3.1 + i * .07))), Part(t, 2.7 + i * .07, 2.95 + i * .07)));
        }
    }
}
