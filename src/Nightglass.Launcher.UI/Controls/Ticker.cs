using Avalonia.Controls;
using Avalonia.Threading;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>
/// A beat for movement, in step with the pictures of the screen. An ordinary timer of Windows comes up to 15 ms late, so a
/// movement that is drawn by it shows some pictures twice and leaves others out.
/// </summary>
public sealed class Ticker
{
    /// <summary>The window whose pictures give the beat. Without one, or while it is hidden, a timer does.</summary>
    public static TopLevel? Stage { get; set; }

    readonly DispatcherTimer _timer;
    TimeSpan _interval;
    bool _on, _asked;
    long _last;

    public Ticker(DispatcherPriority priority) { _timer = new(priority); _timer.Tick += (_, _) => ByTimer(); }
    public event EventHandler? Tick;
    public bool IsEnabled => _on;
    /// <summary>The shortest time between two beats.</summary>
    public TimeSpan Interval { get => _interval; set { _interval = value; if (!InStep) _timer.Interval = value; } }

    static bool InStep => Stage is { IsVisible: true } && !Motion.Thrifty;
    static readonly TimeSpan Watch = TimeSpan.FromMilliseconds(120);

    public void Start()
    {
        if (_on) return;
        _on = true; _last = 0;
        // The timer also runs beside the screen, slower, in case no pictures come any more.
        _timer.Interval = InStep ? Watch : _interval;
        _timer.Start();
        Ask();
    }
    public void Stop() { _on = false; _timer.Stop(); }

    void Ask()
    {
        if (!_on || _asked || !InStep) return;
        _asked = true;
        Stage!.RequestAnimationFrame(_ =>
        {
            _asked = false;
            if (!_on) return;
            // A little early counts as well, or every second picture would be missed by a hair.
            if (System.Diagnostics.Stopwatch.GetElapsedTime(_last) >= _interval * .72) Beat();
            Ask();
        });
    }
    void ByTimer()
    {
        if (!InStep) { if (_timer.Interval != _interval) _timer.Interval = _interval; Beat(); return; }
        if (_timer.Interval != Watch) _timer.Interval = Watch;
        if (System.Diagnostics.Stopwatch.GetElapsedTime(_last) >= Watch) Beat();
        Ask();
    }
    void Beat() { _last = System.Diagnostics.Stopwatch.GetTimestamp(); Tick?.Invoke(this, EventArgs.Empty); }
}
