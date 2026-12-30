using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>Short movements that answer what the user did. Off when motion is reduced or drawing has no GPU.</summary>
public static class Motion
{
    /// <summary>The user wants no movement.</summary>
    public static bool Still { get; set; }
    /// <summary>The processor draws everything, as in a virtual machine: movement stays, with fewer and coarser pictures.</summary>
    public static bool Thrifty { get; set; }
    /// <summary>Backgrounds come to rest after a while only where that saves a battery.</summary>
    public static bool OnBattery { get; set; }
    /// <summary>When the user last did something.</summary>
    public static long Touched { get; set; } = Environment.TickCount64;
    /// <summary>True on a battery when nobody has touched the device for a while.</summary>
    public static bool Resting => OnBattery && Environment.TickCount64 - Touched > 40_000;

    public static void Run(double from, double to, int milliseconds, Action<double> apply, ref DispatcherTimer? running)
    {
        running?.Stop();
        running = null;
        if (Still || Math.Abs(from - to) < .5) { apply(to); return; }
        var clock = Stopwatch.StartNew();
        var timer = running = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (_, _) =>
        {
            var t = Math.Min(1, clock.Elapsed.TotalMilliseconds / milliseconds);
            apply(from + (to - from) * (1 - Math.Pow(1 - t, 3)));
            if (t >= 1) timer.Stop();
        };
        timer.Start();
    }
}

/// <summary>A scroll area that glides to its target.</summary>
public sealed class Glide(bool horizontal)
{
    DispatcherTimer? _timer;
    double _target;
    public ScrollViewer View { get; } = new()
    {
        HorizontalScrollBarVisibility = horizontal ? Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden : Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = horizontal ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled : Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
        BringIntoViewOnFocusChange = false
    };
    public double Target => _target;
    public void To(double offset)
    {
        var limit = horizontal ? View.Extent.Width - View.Viewport.Width : View.Extent.Height - View.Viewport.Height;
        _target = Math.Clamp(offset, 0, Math.Max(0, limit));
        var from = horizontal ? View.Offset.X : View.Offset.Y;
        Motion.Run(from, _target, 220, v => View.Offset = horizontal ? new(v, 0) : new(0, v), ref _timer);
    }
}
