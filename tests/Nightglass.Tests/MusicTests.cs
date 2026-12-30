using Nightglass.Core.Music;
using Nightglass.Core.Themes;
namespace Nightglass.Tests;

public sealed class MusicTests
{
    public static TheoryData<Tune> Tunes => [.. Enum.GetValues<Tune>().Where(t => t != Tune.None)];

    [Theory, MemberData(nameof(Tunes))] public void Every_piece_is_quiet_never_too_loud_and_runs_round_without_a_seam(Tune tune)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var m = Composer.Compose(tune);
        if (Environment.GetEnvironmentVariable("NIGHTGLASS_MUSIC") is { } folder) { File.WriteAllText(Path.Combine(folder, tune + ".ms"), $"{tune} {clock.ElapsedMilliseconds}\n"); File.WriteAllBytes(Path.Combine(folder, tune + ".raw"), System.Runtime.InteropServices.MemoryMarshal.AsBytes<short>(m).ToArray()); }
        Assert.InRange(m.Length / 2.0 / Composer.Rate, 60, 120);
        double Loud(int from, int count) => Math.Sqrt(m.Skip(from).Take(count).Average(x => (double)x * x)) / short.MaxValue;
        Assert.InRange(Loud(0, m.Length), .03, .08); Assert.True(m.Max(x => Math.Abs((int)x)) < short.MaxValue * .75);
        // Nowhere silent for five seconds, and nowhere much louder than the rest.
        for (var i = 0; i + Composer.Rate * 10 <= m.Length; i += Composer.Rate * 10) Assert.InRange(Loud(i, Composer.Rate * 10), .008, .16);
        // The step from the last sample to the first is no larger than steps elsewhere.
        for (var side = 0; side < 2; side++) { var most = 0; for (var i = side; i + 2 < m.Length; i += 2) most = Math.Max(most, Math.Abs(m[i + 2] - m[i])); Assert.True(Math.Abs(m[side] - m[m.Length - 2 + side]) <= most); }
        Assert.Contains(Enumerable.Range(0, 9999), i => m[i * 2] != m[i * 2 + 1]); // left and right differ
    }
}
