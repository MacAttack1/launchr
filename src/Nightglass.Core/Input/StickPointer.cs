namespace Nightglass.Core.Input;

/// <summary>Turns stick positions into pointer and wheel movement: slow near the middle for aiming, fast at the edge.</summary>
public sealed class StickPointer
{
    const double Dead = .16;
    double _x, _y, _wheel;

    /// <param name="height">Height of the screen in pixels, so that a 4K screen is crossed in the same time.</param>
    public (int X, int Y, int Wheel) Move(double lx, double ly, double ry, double seconds, int height)
    {
        seconds = Math.Clamp(seconds, 0, .1); // after a stall the pointer must not jump
        var size = Math.Min(1, Math.Sqrt(lx * lx + ly * ly));
        if (size > Dead)
        {
            var push = (size - Dead) / (1 - Dead);
            var speed = height * (.12 * push + 1.25 * push * push * push) * seconds / size;
            _x += lx * speed; _y -= ly * speed;
        }
        else _x = _y = 0;
        if (Math.Abs(ry) > .25) _wheel += ry * Math.Abs(ry) * 1500 * seconds; else _wheel = 0;
        var step = ((int)_x, (int)_y, (int)_wheel);
        _x -= step.Item1; _y -= step.Item2; _wheel -= step.Item3;
        return step;
    }
}
