using Nightglass.Core.Music;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>Short interface sounds. The launcher program connects them to Windows; tests leave them silent.</summary>
public static class Sounds
{
    public const int Rate = 44100;
    public static bool On { get; set; } = true;
    public static Action<Cue>? Output { get; set; }
    public static void Play(Cue cue) { if (On) Output?.Invoke(cue); }
    /// <summary>Ends a long sound, such as the one at the start.</summary>
    public static Action? Hush { get; set; }
    /// <summary>The folder with the user's own sounds for the theme in use, or null.</summary>
    public static string? Pack { get; private set; }
    public static Action<string?>? PackChanged { get; set; }
    public static void Use(string? pack, bool again = false) { if (pack == Pack && !again) return; Pack = pack; PackChanged?.Invoke(pack); }

    /// <summary>Makes the sound as a WAV file. Struck glass: a clear tone with two quiet, faster-fading overtones.</summary>
    public static byte[] Wave(Cue cue)
    {
        var (notes, seconds, volume) = cue switch
        {
            Cue.Move => (new[] { (1318.5, 0.0) }, .07, .10), Cue.Select => ([(987.8, 0.0), (1480.0, .045)], .24, .16),
            Cue.Done => ([(784.0, 0.0), (1174.7, .09), (1568.0, .18)], .7, .15), Cue.Fail => ([(392.0, 0.0), (311.1, .11)], .4, .16),
            Cue.Back => ([(1174.7, 0.0), (784.0, .045)], .20, .13), _ => (new[] { (659.3, 0.0), (987.8, .06), (1318.5, .12) }, .5, .16)
        };
        var count = (int)(Rate * seconds);
        var made = new short[count];
        for (var i = 0; i < count; i++)
        {
            double t = (double)i / Rate, v = 0;
            foreach (var (f, start) in notes)
            {
                if (t < start) continue;
                var u = t - start;
                var fade = Math.Exp(-u * 5.5 / (seconds - start)) * Math.Min(1, u / .003);
                v += fade * (Math.Sin(2 * Math.PI * f * u) + .3 * Math.Exp(-u * 30) * Math.Sin(2 * Math.PI * f * 2.76 * u) + .12 * Math.Exp(-u * 60) * Math.Sin(2 * Math.PI * f * 5.4 * u));
            }
            made[i] = (short)(Math.Clamp(v * volume * Math.Min(1, (seconds - t) / .01), -1, 1) * short.MaxValue);
        }
        return File(made, Rate, 1);
    }

    /// <summary>True while the theme is the video store, which has sounds of its own.</summary>
    public static bool Store => Shop.Here;
    /// <summary>The sounds of No Late Fees: plain waves, and the noise of a tape that goes into its recorder.</summary>
    public static byte[] StoreWave(Cue cue)
    {
        var seconds = cue switch { Cue.Move => .06, Cue.Select => .15, Cue.Back => .11, Cue.Done => .26, Cue.Fail => .32, Cue.Open => 1.2, _ => .3 };
        var v = new double[(int)(Rate * seconds)];
        // Every tone and every noise dies away in a curve down to nothing, and may slide to another pitch.
        void Tone(double hz, double length, Func<double, double> wave, double loud, double? to = null, double at = 0)
        {
            double phase = 0; var begin = (int)(at * Rate);
            for (var i = 0; i < length * Rate && begin + i < v.Length; i++) { var k = i / (length * Rate); phase += hz * Math.Pow((to ?? hz) / hz, k) / Rate; v[begin + i] += wave(phase % 1) * loud * Math.Pow(.0001 / loud, k) * Math.Min(1, i / 60.0); }
        }
        void Noise(double length, double loud, double from, double to, double at = 0)
        {
            var random = new Random(3); double low = 0, band = 0; var begin = (int)(at * Rate);
            for (var i = 0; i < length * Rate && begin + i < v.Length; i++) { var k = i / (length * Rate); var f = 2 * Math.Sin(Math.PI * from * Math.Pow(to / from, k) / Rate); var high = random.NextDouble() * 2 - 1 - low - band; band += f * high; low += f * band; v[begin + i] += band * loud * Math.Pow(.0001 / loud, k) * Math.Min(1, i / 60.0); }
        }
        static double Triangle(double p) => 1 - 4 * Math.Abs(p - .5); static double Square(double p) => p < .5 ? 1 : -1; static double Saw(double p) => 2 * p - 1; static double Sine(double p) => Math.Sin(2 * Math.PI * p);
        switch (cue)
        {
            case Cue.Move: Tone(1200, .045, Triangle, .10); break;
            case Cue.Select: Tone(520, .06, Square, .07); Tone(780, .08, Square, .06, at: .05); break;
            case Cue.Back: Tone(420, .10, Triangle, .13, 260); break;
            case Cue.Done: Tone(880, .10, Square, .055); Tone(1175, .10, Square, .055, at: .06); Tone(1568, .12, Square, .055, at: .12); break;
            case Cue.Fail: Tone(150, .12, Saw, .09); Tone(120, .18, Saw, .09, at: .12); break;
            case Cue.Open: Noise(.10, .5, 200, 400); Tone(90, .18, Sine, .40, 50); Noise(.9, .11, 900, 2400, .25); break; // the clunk, then the motor
        }
        return File([.. v.Select((x, i) => (short)(Math.Clamp(x * Math.Min(1, (v.Length - i) / 200.0), -1, 1) * short.MaxValue))], Rate, 1);
    }

    /// <summary>A WAV file with sixteen bits.</summary>
    public static byte[] File(short[] samples, int rate, int channels)
    {
        var file = new MemoryStream(); using var w = new BinaryWriter(file); var bytes = samples.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate); w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16); w.Write("data"u8); w.Write(bytes);
        w.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes<short>(samples)); w.Flush();
        return file.ToArray();
    }
}
