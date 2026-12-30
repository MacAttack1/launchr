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

    /// <summary>A WAV file with sixteen bits.</summary>
    public static byte[] File(short[] samples, int rate, int channels)
    {
        var file = new MemoryStream(); using var w = new BinaryWriter(file); var bytes = samples.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate); w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16); w.Write("data"u8); w.Write(bytes);
        w.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes<short>(samples)); w.Flush();
        return file.ToArray();
    }
}
