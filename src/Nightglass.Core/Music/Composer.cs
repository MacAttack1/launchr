using Nightglass.Core.Themes;
namespace Nightglass.Core.Music;

/// <summary>
/// Quiet music for the menus, written for LAUNCHR and made by calculation, so no recording comes with the program. Each
/// piece has the mood of a theme or of the console that a layout reminds of, and none of them quotes a melody. The end runs into the beginning.
/// </summary>
public static class Composer
{
    public const int Rate = 32000;

    /// <summary>Sixteen bits, left and right in turn.</summary>
    public static short[] Compose(Tune tune, CancellationToken stop = default)
    {
        var s = tune switch
        {
            Tune.Depths => Depths(stop), Tune.Ribbon => Ribbon(stop), Tune.Tide => Tide(stop), Tune.Glimmer => Glimmer(stop),
            Tune.Lounge => Lounge(stop), Tune.Sunroom => Sunroom(stop), Tune.Reactor => Reactor(stop),
            Tune.Neon => Neon(stop), Tune.Coin => Coin(stop), Tune.Trail => Trail(stop), Tune.Lamplight => Lamplight(stop), Tune.Checkout => Checkout(stop), _ => new Studio(1, 1, stop)
        };
        return s.Finish();
    }

    // PS2: a dark, wide room. A low hum, wind, and glass that is touched now and then.
    static Studio Depths(CancellationToken stop)
    {
        var s = new Studio(96, 21, stop) { Room = .55, Tail = .9 };
        foreach (var (at, note) in new[] { (0.0, 26), (24, 26), (48, 24), (72, 22) })
        {
            s.Pad(at, 30, note, .30, 0, .25, 6, 9); s.Pad(at + 3, 27, note + 7, .13, -.3, .2, 7, 9);
            s.Pad(at + 6, 22, note + 24, .07, .5, .35, 8, 9); s.Pad(at + 9, 18, note + 31, .05, -.6, .35, 7, 8);
        }
        s.Wind(.16, 240, 900, 32, -.4); s.Wind(.07, 1400, 3200, 19.2, .5);
        int[] scale = [62, 65, 69, 72, 74, 77, 81, 84, 88];
        for (var t = 2.0; t < 94; t += 2.4 + s.Chance() * 3.4)
        {
            var n = scale[(int)(s.Chance() * scale.Length)];
            s.Glass(t, n, .055 + s.Chance() * .05, s.Chance() * 1.6 - .8, 5.5);
            if (s.Chance() > .6) s.Glass(t + .32, n + (s.Chance() > .5 ? 7 : 5), .035, s.Chance() * 1.6 - .8, 5);
        }
        foreach (var at in new[] { 11.0, 35, 59, 83 }) s.Swell(at, 7, .20, 90, 700);
        return s;
    }

    // PS3: slow strings that breathe, and a harp far away.
    static Studio Ribbon(CancellationToken stop)
    {
        var s = new Studio(80, 33, stop) { Room = .42, Tail = .86 };
        int[][] chords = [[41, 57, 60, 64, 67], [45, 55, 60, 64, 71], [38, 57, 60, 65, 69], [46, 57, 62, 65, 69], [43, 58, 62, 65, 69], [48, 55, 60, 64, 67], [41, 57, 60, 64, 72], [48, 58, 62, 65, 67]];
        for (var i = 0; i < 8; i++)
        {
            var at = i * 10.0;
            for (var k = 0; k < chords[i].Length; k++) s.Pad(at - 1 + k * .25, 13, chords[i][k], k == 0 ? .16 : .085, k == 0 ? 0 : (k - 2.5) * .4, .45, 3.6, 4.2);
            for (var k = 0; k < 6; k++) s.Pluck(at + 2.5 + k * .62, chords[i][1 + k % 4] + (k > 3 ? 24 : 12), .055 - k * .004, -.5 + k * .2, 2.6);
        }
        s.Wind(.018, 2500, 5000, 20, 0);
        return s;
    }

    // PS4: floating, with soft keys that go up and down like water.
    static Studio Tide(CancellationToken stop)
    {
        var s = new Studio(76.8, 45, stop) { Room = .38, Tail = .84 };
        int[][] chords = [[39, 58, 62, 65, 67], [36, 58, 60, 63, 67], [44, 55, 60, 63, 70], [46, 56, 60, 63, 65]];
        const double beat = .8;
        for (var bar = 0; bar < 16; bar++)
        {
            var (at, c) = (bar * 6 * beat, chords[bar / 2 % 4]);
            if (bar % 2 == 0)
            {
                for (var k = 1; k < 5; k++) s.Pad(at - .8, 11.6, c[k], .075, (k - 2.5) * .45, .3, 2.6, 3);
                s.Pad(at - .3, 10.4, c[0], .19, 0, .12, 1.2, 2.6);
            }
            int[] wave = [1, 3, 4, 3, 2, 4];
            for (var k = 0; k < 6; k++) if ((bar * 5 + k * 3) % 7 != 0) s.Keys(at + k * beat + s.Chance() * .02, c[wave[(k + bar) % 6]] + 12, .075 + (k == 0 ? .025 : 0), -.45 + k * .18, 2.2);
            if (bar % 4 == 3) s.Glass(at + 2.4, c[4] + 24, .03, .6, 3.5);
        }
        return s;
    }

    // PS5: air, and single notes with room between them.
    static Studio Glimmer(CancellationToken stop)
    {
        var s = new Studio(88, 57, stop) { Room = .5, Tail = .88 };
        int[][] chords = [[38, 57, 61, 64, 69], [40, 56, 59, 64, 68], [35, 57, 61, 62, 66], [43, 57, 59, 62, 66]];
        for (var i = 0; i < 8; i++)
        {
            var (at, c) = (i * 11.0, chords[i % 4]);
            for (var k = 1; k < 5; k++) s.Pad(at - 2 + k * .4, 15, c[k], .06, (k - 2.5) * .5, .22, 5, 5.5);
            s.Pad(at - 1, 13, c[0], .17, 0, .1, 3, 5);
            double[] when = i % 2 == 0 ? [1, 2.6, 5.4, 7.0] : [1, 4.2, 5.0, 8.4];
            for (var k = 0; k < when.Length; k++) s.Keys(at + when[k], c[1 + (k * 3 + i) % 4] + (k == 2 ? 24 : 12), .10 - k * .012, k % 2 == 0 ? -.3 : .35, 4.2);
        }
        s.Wind(.022, 3000, 6500, 22, .2);
        return s;
    }

    // Xbox Series: calm and tidy, a low beat like breathing.
    static Studio Lounge(CancellationToken stop)
    {
        var s = new Studio(72, 69, stop) { Room = .3, Tail = .8 };
        int[][] chords = [[45, 57, 60, 64, 67], [41, 57, 60, 65, 67], [48, 55, 60, 64, 71], [43, 55, 59, 62, 69]];
        for (var bar = 0; bar < 24; bar++)
        {
            var (at, c) = (bar * 3.0, chords[bar / 2 % 4]);
            if (bar % 2 == 0) for (var k = 1; k < 5; k++) s.Pad(at - .5, 7.4, c[k], .07, (k - 2.5) * .4, .28, 1.6, 2);
            s.Pad(at, 1.5, c[0] - 12, .22, 0, .08, .08, .9); s.Pad(at + 1.5, 1.2, c[0] - 12, .13, 0, .08, .1, .8);
            for (var k = 0; k < 8; k++) if ((bar * 3 + k * 5) % 8 < 3) s.Pluck(at + k * .375, c[1 + (bar + k) % 4] + 12, .06, k % 2 == 0 ? -.6 : .6, .9);
        }
        return s;
    }

    // Xbox 360: a bright room, light wood and warm chords.
    static Studio Sunroom(CancellationToken stop)
    {
        var s = new Studio(64, 81, stop) { Room = .28, Tail = .78 };
        int[][] chords = [[43, 59, 62, 66, 69], [40, 59, 62, 67, 71], [48, 60, 62, 67, 71], [50, 57, 62, 66, 69]];
        const double step = .25;
        for (var bar = 0; bar < 16; bar++)
        {
            var (at, c) = (bar * 4.0, chords[bar % 4]);
            for (var k = 1; k < 5; k++) s.Pad(at - .3, 4.9, c[k], .065, (k - 2.5) * .4, .4, 1, 1.4);
            s.Pad(at, 2.4, c[0], .17, 0, .15, .05, 1.2); s.Pad(at + 2.5, 1.4, c[0] + (bar % 2 == 0 ? 7 : 0), .11, 0, .15, .05, .8);
            for (var k = 0; k < 16; k++)
            {
                if ((k * 5 + bar * 2) % 8 < 3) s.Pluck(at + k * step, c[1 + (k + bar) % 4] + 12, .085, Math.Sin(k * 1.3) * .6, .55);
                if (k % 4 == 2) s.Shaker(at + k * step, .020, k % 8 == 2 ? -.3 : .3);
            }
            if (bar % 4 == 2) { s.Glass(at + 1, c[4] + 12, .035, .4, 2.5); s.Glass(at + 1.5, c[3] + 12, .03, -.4, 2.5); }
        }
        return s;
    }

    // Night Drive: a pulse that does not stop, wide chords and a pattern that runs above them.
    static Studio Neon(CancellationToken stop)
    {
        const double beat = 60 / 90.0; // 90 beats a minute, 28 bars
        var s = new Studio(28 * 4 * beat, 104, stop) { Room = .34, Tail = .82 };
        int[][] chords = [[45, 57, 60, 64, 71], [41, 57, 60, 65, 69], [48, 55, 60, 64, 71], [43, 55, 59, 62, 69]];
        for (var bar = 0; bar < 28; bar++)
        {
            var (at, c) = (bar * 4 * beat, chords[bar / 2 % 4]);
            if (bar % 2 == 0) for (var k = 1; k < 5; k++) s.Pad(at - .3, 8 * beat + 1, c[k], .075, (k - 2.5) * .45, .62, .9, 1.4);
            for (var k = 0; k < 8; k++) s.Pad(at + k * beat / 2, .30, c[0] - (k % 4 == 3 ? 0 : 12), .24, 0, .45, .012, .16);
            for (var k = 0; k < 4; k++) { s.Drum(at + k * beat, k % 2 == 0 ? .30 : .20); s.Shaker(at + (k + .5) * beat, .020, k % 2 == 0 ? .35 : -.35); }
            if (bar % 14 < 2) continue; // the pattern takes a breath
            int[] run = [1, 2, 3, 4, 3, 2, 4, 3];
            for (var k = 0; k < 16; k++) s.Pluck(at + k * beat / 4, c[run[(k + bar) % 8]] + (k % 8 > 5 ? 24 : 12), .050 + (k % 4 == 0 ? .018 : 0), Math.Sin(k * .8) * .7, .42);
        }
        return s;
    }

    // Arcade: four plain waves, as the small chips had. Soft, because it runs for hours.
    static Studio Coin(CancellationToken stop)
    {
        const double step = .14;
        var s = new Studio(28 * 16 * step, 115, stop) { Room = .16, Tail = .66 };
        int[][] chords = [[48, 60, 64, 67], [45, 57, 60, 64], [41, 57, 60, 65], [43, 59, 62, 67]];
        int[] tune = [2, 0, 3, 2, 0, 1, 0, 2, 3, 0, 1, 0, 2, 0, 0, 0];
        for (var bar = 0; bar < 28; bar++)
        {
            var (at, c) = (bar * 16 * step, chords[bar % 4]); var part = bar / 4 % 7;
            for (var k = 0; k < 16; k++)
            {
                if (k % 4 is 0 or 2) s.Chip(at + k * step, step * 1.5, c[0] - 12 + (k % 8 == 6 ? 7 : 0), .10, 0, 4);
                s.Chip(at + k * step, step * .7, c[1 + k % 3] + 12, .026, k % 2 == 0 ? -.5 : .5, 8);
                if (part is not (0 or 4) && tune[(k + bar % 2 * 3) % 16] is > 0 and var n) s.Chip(at + k * step, step * 1.8, c[n] + (part > 4 && k > 7 ? 24 : 12), .060, .1, 2);
                if (k % 8 == 4) s.Shaker(at + k * step, .034, .1); else if (k % 2 == 0) s.Shaker(at + k * step, .012, -.2);
            }
        }
        return s;
    }

    // Overworld: a walk in three-four time.
    static Studio Trail(CancellationToken stop)
    {
        const double beat = .5;
        var s = new Studio(48 * 3 * beat, 126, stop) { Room = .26, Tail = .76 };
        int[][] chords = [[50, 62, 66, 69], [43, 59, 62, 67], [47, 62, 66, 71], [45, 61, 64, 69]];
        int[] tune = [81, 78, 74, 76, 79, 83, 81, 78, 71, 73, 76, 69, 74, 78, 81, 83, 79, 76, 78, 74, 71, 73, 69, 74];
        for (var bar = 0; bar < 48; bar++)
        {
            var (at, c) = (bar * 3 * beat, chords[bar / 2 % 4]);
            s.Pad(at, 1.3, c[0], .15, 0, .2, .03, .7);
            for (var k = 1; k < 6; k++) s.Pluck(at + k * beat / 2, c[1 + (k * 2 + bar) % 3] + (k == 3 ? 12 : 0), .085, k % 2 == 0 ? -.45 : .45, .9);
            if (bar % 2 == 0) for (var k = 1; k < 4; k++) s.Pad(at - .2, 3.5, c[k], .040, (k - 2) * .5, .25, .8, 1.2);
            if (bar % 16 < 4) continue;
            var note = tune[(bar * 2 / 3 + bar) % tune.Length]; note = c.Skip(1).SelectMany(n => new[] { n, n + 12, n + 24 }).MinBy(n => Math.Abs(n - note)); // on the chord
            s.Flute(at, bar % 4 == 3 ? 1.4 : .9, note, .070, .15); if (bar % 4 != 3) s.Flute(at + 2 * beat, .5, note + (bar % 3 == 0 ? 2 : -2), .055, .15);
        }
        return s;
    }

    // Game Room: a piano that somebody plays for themselves, and rain on the window.
    static Studio Lamplight(CancellationToken stop)
    {
        const double beat = .82;
        var s = new Studio(24 * 4 * beat, 137, stop) { Room = .24, Tail = .74 };
        int[][] chords = [[41, 57, 60, 64, 67], [46, 57, 62, 65, 69], [43, 58, 62, 65, 69], [36, 58, 62, 64, 69], [45, 60, 64, 67, 71], [38, 60, 64, 65, 69]];
        for (var bar = 0; bar < 24; bar++)
        {
            var (at, c) = (bar * 4 * beat, chords[bar % 6]);
            s.Keys(at, c[0], .19, -.2, 3.4); s.Keys(at + 2 * beat + .02, c[0] + 7, .10, -.2, 2.6);
            for (var k = 1; k < 5; k++) { s.Keys(at + beat + k * .018, c[k], .060, -.3 + k * .15, 2.6); if (bar % 2 == 0) s.Keys(at + 2.66 * beat + k * .015, c[k], .042, -.3 + k * .15, 2); }
            for (var k = 0; k < 4; k++) if ((bar * 3 + k * 5) % 7 < 4) s.Keys(at + (k + (k % 2 == 0 ? 0 : .66)) * beat + s.Chance() * .03, c[1 + (k * 3 + bar) % 4] + 12, .080 - k * .008, .3, 2.8);
        }
        s.Wind(.012, 5200, 6800, 26, -.3); s.Wind(.012, 4200, 6000, 39, .4);
        for (var t = .5; t < 24 * 4 * beat - 1; t += .10 + s.Chance() * .32) s.Shaker(t, .003 + s.Chance() * .006, s.Chance() * 1.6 - .8);
        return s;
    }

    // No Late Fees: what the loudspeakers of a video store play in the evening. Electric piano, a round bass, a light beat.
    static Studio Checkout(CancellationToken stop)
    {
        const double beat = 60 / 96.0; // 32 bars
        var s = new Studio(32 * 4 * beat, 148, stop) { Room = .22, Tail = .72 };
        int[][] chords = [[41, 57, 60, 64, 67], [40, 55, 59, 62, 67], [38, 57, 60, 65, 69], [43, 55, 59, 65, 69], [45, 55, 60, 64, 71], [38, 54, 60, 64, 69], [43, 57, 60, 65, 69], [48, 55, 59, 64, 67]];
        int[] tune = [76, 0, 79, 76, 74, 0, 72, 0, 74, 76, 0, 71, 72, 0, 69, 0];
        for (var bar = 0; bar < 32; bar++)
        {
            var (at, c) = (bar * 4 * beat, chords[bar % 8]);
            foreach (var (when, up, loud) in new[] { (0.0, 0, .22), (1.5, 0, .13), (2.0, 7, .15), (3.5, bar % 2 == 0 ? 5 : 2, .12) }) s.Pad(at + when * beat, .52, c[0] - (c[0] > 43 ? 12 : 0) + up, loud, 0, .22, .015, .22);
            foreach (var when in bar % 2 == 0 ? new[] { 0.0, 1.5, 2.75 } : [.5, 2.0]) for (var k = 1; k < 5; k++) s.Keys(at + when * beat + k * .006, c[k], .058, -.35 + k * .14, 1.5);
            if (bar % 2 == 0) for (var k = 1; k < 5; k++) s.Pad(at - .2, 8 * beat, c[k], .030, (k - 2.5) * .5, .25, 1, 1.4);
            s.Drum(at, .22); s.Drum(at + 2.5 * beat, .15);
            for (var k = 0; k < 8; k++) s.Shaker(at + k * beat / 2, k % 4 == 2 ? .034 : .012, k % 2 == 0 ? .2 : -.2);
            if (bar % 16 < 4 || bar % 4 == 3) continue; // the tune lets the chords speak
            for (var k = 0; k < 4; k++)
            {
                var note = tune[(k + bar * 4) % tune.Length]; if (note == 0) continue;
                note = c.Skip(1).SelectMany(n => new[] { n, n + 12, n + 24 }).MinBy(n => Math.Abs(n - note)); // on the chord
                if (bar % 16 < 10) s.Flute(at + (k + (k % 2 == 1 ? .5 : 0)) * beat, .62, note, .046, .25); else s.Glass(at + (k + (k % 2 == 1 ? .5 : 0)) * beat, note, .060, -.25, 1.6);
            }
        }
        return s;
    }

    // First Xbox: a machine that is awake. Hum, distant metal and signals.
    static Studio Reactor(CancellationToken stop)
    {
        var s = new Studio(84, 93, stop) { Room = .48, Tail = .88 };
        s.Hum(28, .30, 1.75); s.Hum(35, .10, 2.625);
        foreach (var (at, a, b) in new[] { (0.0, 52, 59), (21, 53, 59), (42, 52, 58), (63, 50, 57) }) { s.Pad(at, 24, a, .075, -.5, .5, 7, 8); s.Pad(at + 4, 20, b, .06, .5, .5, 6, 8); s.Pad(at + 2, 22, a - 12, .10, 0, .3, 6, 8); }
        s.Wind(.10, 300, 1500, 14, .3); s.Wind(.05, 1800, 4200, 28, -.5);
        for (var t = 4.0; t < 82; t += 5 + s.Chance() * 5) { var pan = s.Chance() * 1.6 - .8; for (var k = 0; k < 4; k++) s.Ping(t + k * .42, 88, .05 * Math.Pow(.55, k), pan * (k % 2 == 0 ? 1 : -1)); }
        for (var t = 8.0; t < 80; t += 9 + s.Chance() * 7) s.Metal(t, 40 + s.Chance() * 12, .09, s.Chance() - .5);
        foreach (var at in new[] { 16.0, 37, 58, 79 }) s.Swell(at, 5, .22, 70, 1200);
        return s;
    }
}

/// <summary>A round tape: what sounds beyond its end is heard at its beginning.</summary>
sealed class Studio(double seconds, int seed, CancellationToken stop)
{
    const int R = Composer.Rate, Size = 2048;
    readonly int _n = (int)(seconds * R);
    readonly float[] _l = new float[(int)(seconds * R)], _r = new float[(int)(seconds * R)];
    readonly Random _random = new(seed);
    static readonly Dictionary<int, float[]> Tables = [];
    public double Room { get; init; } = .3;
    public double Tail { get; init; } = .8;

    public double Chance() => _random.NextDouble();
    static double Hz(double note) => 440 * Math.Pow(2, (note - 69) / 12);
    int At(double t) => (int)(((long)(t * R) % _n + _n) % _n);
    static (float, float) Pan(double p) => ((float)Math.Cos((p + 1) * Math.PI / 4), (float)Math.Sin((p + 1) * Math.PI / 4));

    /// <summary>One wave with overtones that are weaker the higher they are.</summary>
    static float[] Table(double bright, double hz)
    {
        var top = Math.Clamp((int)(R * .42 / hz), 1, 24);
        var key = (int)(bright * 100) * 100 + top;
        lock (Tables)
        {
            if (Tables.TryGetValue(key, out var ready)) return ready;
            var t = new float[Size + 1];
            for (var h = 1; h <= top; h++) { var g = Math.Pow(h, -1.1) * Math.Exp(-(h - 1) * (1 - bright) * .9); for (var i = 0; i <= Size; i++) t[i] += (float)(g * Math.Sin(2 * Math.PI * h * i / Size + h * h * .7)); }
            return Tables[key] = t;
        }
    }
    static double Ease(double x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }

    /// <summary>Several voices that are not quite in tune with each other, like a group of strings.</summary>
    public void Pad(double at, double length, double note, double loud, double pan, double bright, double rise, double fall)
    {
        stop.ThrowIfCancellationRequested();
        var (count, begin, hz) = ((int)(length * R), At(at), Hz(note));
        if (note < 50) loud *= .65; // small speakers cannot play it, and large ones would drone
        var table = Table(bright, hz);
        for (var v = 0; v < 3; v++)
        {
            var (l, r) = Pan(Math.Clamp(pan + (v - 1) * .45, -1, 1));
            var step = hz * Math.Pow(2, (v - 1) * (note < 50 ? 2 : 5.5) / 1200) // low tones that differ would throb
                 * Size / R;
            var (phase, sway, wide) = (Chance() * Size, .12 + Chance() * .15, Chance() * 6);
            float gain = 0, change = 0;
            for (int i = 0, p = begin; i < count; i++)
            {
                if (i % 64 == 0) // the loudness is only looked at now and then, and slides in between
                {
                    var t = (double)i / R;
                    var g = (float)(loud * .5 * Ease(t / rise) * Ease((length - t) / fall) * (.82 + .18 * Math.Sin(t * sway * 6.28 + wide)));
                    change = (g - gain) / 64;
                }
                gain += change;
                var k = (int)phase; var s = (table[k] + (table[k + 1] - table[k]) * (float)(phase - k)) * gain;
                _l[p] += s * l; _r[p] += s * r;
                phase += step; if (phase >= Size) phase -= Size;
                if (++p == _n) p = 0;
            }
        }
    }

    void Struck(double at, double length, double loud, double pan, double soft, params (double Hz, double Loud, double Fade)[] parts)
    {
        stop.ThrowIfCancellationRequested();
        var (count, begin) = ((int)(length * R), At(at)); var (l, r) = Pan(pan);
        foreach (var (hz, g, fade) in parts)
        {
            if (hz > R * .45) continue;
            // A turning pointer gives a sine without calling one for every sample.
            var (ss, cc) = Math.SinCos(2 * Math.PI * hz / R); double x = 1, y = 0, fall = Math.Exp(-1 / (fade * R)), e = loud * g * 1.8;
            for (int i = 0, p = begin; i < count && e > 2e-6; i++)
            {
                (x, y) = (x * cc - y * ss, x * ss + y * cc); e *= fall;
                var s = (float)(y * e * Math.Min(1, i / (soft * R)) * Math.Min(1, (count - i) / (.02 * R)));
                _l[p] += s * l; _r[p] += s * r;
                if (++p == _n) p = 0;
            }
        }
    }
    public void Glass(double at, double note, double loud, double pan, double length) { var f = Hz(note); Struck(at, length, loud, pan, .004, (f, 1, length / 4), (f * 1.003, .6, length / 4), (f * 2.756, .35, length / 9), (f * 5.404, .12, length / 22)); }
    public void Pluck(double at, double note, double loud, double pan, double length) { var f = Hz(note); Struck(at, length, loud, pan, .003, (f, 1, length / 4), (f * 2, .35, length / 7), (f * 3, .16, length / 11), (f * 4, .10, length / 16)); }
    public void Keys(double at, double note, double loud, double pan, double length) { var f = Hz(note); Struck(at, length, loud, pan, .006, (f, 1, length / 4), (f * 2.001, .28, length / 6), (f * 3.003, .10, length / 9), (f * 4.01, .05, length / 14), (f * 14, .03, .05)); }
    public void Ping(double at, double note, double loud, double pan) { var f = Hz(note); Struck(at, .5, loud, pan, .004, (f, 1, .09), (f * 1.5, .3, .05)); }
    public void Metal(double at, double note, double loud, double pan) { var f = Hz(note); Struck(at, 6, loud, pan, .02, (f, 1, 1.6), (f * 1.41, .7, 1.3), (f * 2.23, .5, 1.0), (f * 3.67, .3, .7), (f * 5.13, .2, .4)); }

    /// <summary>A soft drum: a low tone that falls.</summary>
    public void Drum(double at, double loud)
    {
        var (begin, phase) = (At(at), 0.0);
        for (int i = 0, p = begin; i < R * .28; i++) { var t = (double)i / R; phase += 2 * Math.PI * (52 + 70 * Math.Exp(-t * 38)) / R; var s = (float)(loud * Math.Sin(phase) * Math.Exp(-t * 13) * Math.Min(1, t / .003)); _l[p] += s; _r[p] += s; if (++p == _n) p = 0; }
    }
    /// <summary>A pulse wave as from an early sound chip, without the overtones that would hiss. The pulse lasts one part in <paramref name="duty"/>.</summary>
    public void Chip(double at, double length, double note, double loud, double pan, int duty)
    {
        stop.ThrowIfCancellationRequested();
        var hz = Hz(note); var (l, r) = Pan(pan); var top = Math.Clamp((int)(R * .20 / hz), 1, 11); var count = (int)(length * R);
        for (var h = 1; h <= top; h++)
        {
            var g = loud * .8 * Math.Sin(Math.PI * h / duty) / h * Math.Exp(-h * .10); if (Math.Abs(g) < 1e-5) continue;
            var (ss, cc) = Math.SinCos(2 * Math.PI * hz * h / R); double x = 1, y = 0;
            for (int i = 0, p = At(at); i < count; i++) { (x, y) = (x * cc - y * ss, x * ss + y * cc); var s = (float)(y * g * Math.Min(1, i / (.004 * R)) * Math.Min(1, (count - i) / (.02 * R)) * Math.Exp(-2.2 * i / count)); _l[p] += s * l; _r[p] += s * r; if (++p == _n) p = 0; }
        }
    }
    /// <summary>A tone that is blown, with a little breath and a slow tremble.</summary>
    public void Flute(double at, double length, double note, double loud, double pan)
    {
        stop.ThrowIfCancellationRequested();
        var (hz, count, phase) = (Hz(note), (int)(length * R), 0.0); var (l, r) = Pan(pan);
        for (int i = 0, p = At(at); i < count; i++)
        {
            var t = (double)i / R; phase += 2 * Math.PI * hz * (1 + .004 * Math.Min(1, t * 2) * Math.Sin(t * 32)) / R;
            var s = (float)(loud * (Math.Sin(phase) + .22 * Math.Sin(2 * phase) + .10 * Math.Sin(3 * phase)) * Ease(t / .07) * Ease((length - t) / .16));
            _l[p] += s * l; _r[p] += s * r; if (++p == _n) p = 0;
        }
    }

    /// <summary>A low tone that beats. The number of beats fits the length, so that the tape has no seam.</summary>
    public void Hum(double note, double loud, double beats)
    {
        var turns = Math.Round(Hz(note) * seconds) * 2 * Math.PI / _n; var slow = Math.Round(beats * seconds) * 2 * Math.PI / _n;
        for (var i = 0; i < _n; i++) { var s = (float)(loud * (.6 + .4 * Math.Sin(i * slow)) * (Math.Sin(i * turns) + .3 * Math.Sin(i * turns * 2) + .12 * Math.Sin(i * turns * 3)) * .6); _l[i] += s * .72f; _r[i] += s * .7f; }
    }

    void Noise(int begin, int count, Func<double, double> hz, Func<double, double> loud, double pan)
    {
        stop.ThrowIfCancellationRequested();
        var (l, r) = Pan(pan); double low = 0, band = 0, f = 0, g = 0;
        for (int i = -R / 4, p = ((begin - R / 4) % _n + _n) % _n; i < count; i++)
        {
            if (i % 32 == 0 || i == 0) { var t = Math.Max(0, (double)i / R); f = 2 * Math.Sin(Math.PI * Math.Min(hz(t), R * .16) / R); g = loud(t); }
            var high = _random.NextDouble() * 2 - 1 - low - .5 * band; band += f * high; low += f * band; // a filter that lets one region through
            if (i >= 0) { var s = (float)(band * g); _l[p] += s * l; _r[p] += s * r; }
            if (++p == _n) p = 0;
        }
    }
    /// <summary>Air that moves between two pitches. It comes and goes, and is silent where the tape begins.</summary>
    public void Wind(double loud, double from, double to, double period, double pan)
    {
        var turns = Math.Max(1, Math.Round(seconds / period));
        Noise(0, _n, t => from + (to - from) * (.5 - .5 * Math.Cos(t / seconds * turns * 6.283)), t => loud * Math.Pow(Math.Sin(t / seconds * turns * Math.PI), 2), pan);
    }
    public void Swell(double at, double length, double loud, double from, double to) => Noise(At(at), (int)(length * R), t => from + (to - from) * Math.Pow(t / length, 2), t => loud * Math.Pow(Math.Sin(Math.Pow(t / length, 1.6) * Math.PI), 2), 0);
    public void Shaker(double at, double loud, double pan) => Noise(At(at), (int)(.12 * R), _ => 5000, t => loud * Math.Min(1, t / .02) * Math.Exp(-t * 35), pan);

    /// <summary>A large room, then an even loudness.</summary>
    public short[] Finish()
    {
        var (wl, wr) = (new float[_n], new float[_n]);
        int[] combs = [1213, 1367, 1511, 1637, 1789, 1931], passes = [401, 149];
        foreach (var (dry, wet, shift) in new[] { (_l, wl, 0), (_r, wr, 23) })
        {
            foreach (var c in combs)
            {
                stop.ThrowIfCancellationRequested();
                var line = new float[c + shift]; float soft = 0; var k = 0; var feed = (float)Tail;
                // Twice around: the first time only fills the room with what the end left behind.
                for (var i = Math.Max(0, _n - R * 6) - _n; i < _n; i++) { var x = line[k]; soft += (x - soft) * .55f; line[k] = dry[i < 0 ? i + _n : i] + soft * feed; if (i >= 0) wet[i] += x / 6; if (++k == line.Length) k = 0; }
            }
            foreach (var a in passes)
            {
                var line = new float[a + shift]; var k = 0; var copy = (float[])wet.Clone();
                for (var i = -R; i < _n; i++) { var x = copy[(i + _n) % _n]; var d = line[k]; var y = d - .6f * x; line[k] = x + .6f * y; if (i >= 0) wet[i] = y; if (++k == line.Length) k = 0; }
            }
        }
        double sum = 0, peak = 1e-9;
        for (var i = 0; i < _n; i++) { _l[i] += (float)(wl[i] * Room * 2); _r[i] += (float)(wr[i] * Room * 2); sum += _l[i] * _l[i] + _r[i] * _r[i]; peak = Math.Max(peak, Math.Max(Math.Abs(_l[i]), Math.Abs(_r[i]))); }
        var gain = Math.Min(.07 / Math.Max(1e-9, Math.Sqrt(sum / (2 * _n))), .7 / peak) * short.MaxValue;
        var made = new short[_n * 2];
        for (var i = 0; i < _n; i++) { made[i * 2] = (short)(_l[i] * gain); made[i * 2 + 1] = (short)(_r[i] * gain); }
        return made;
    }
}
