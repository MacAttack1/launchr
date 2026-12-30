using System.Globalization;
namespace Nightglass.Core.Performance;

/// <summary>Turns the time each frame took into the numbers a player knows. Not safe for use from two threads at once.</summary>
public sealed class FrameStats
{
    const double KeepMs = 30000;
    readonly Queue<double> _times = new();
    double _sum;

    public void Add(double ms)
    {
        if (!(ms > 0) || double.IsInfinity(ms)) return;
        _times.Enqueue(ms); _sum += ms; Last = ms;
        while (_sum > KeepMs && _times.Count > 1) _sum -= _times.Dequeue();
    }
    public void Clear() { _times.Clear(); _sum = 0; }
    public bool Any => _times.Count > 0;
    /// <summary>The time of the newest frame, in milliseconds.</summary>
    public double Last { get; private set; }

    /// <summary>Frames in the last second, or null before the first frame.</summary>
    public double? Fps
    {
        get
        {
            double sum = 0; var n = 0;
            foreach (var t in _times.Reverse()) { sum += t; n++; if (sum >= 1000) break; }
            return n == 0 ? null : n * 1000 / sum;
        }
    }
    public double? Average => _times.Count == 0 ? null : _times.Count * 1000 / _sum;
    /// <summary>The frame rate that all but the slowest share of frames reach: 0.01 is the "1% low".</summary>
    public double? Low(double share)
    {
        if (_times.Count == 0) return null;
        var slowest = _times.OrderDescending().ToArray();
        return 1000 / slowest[Math.Min((int)(share * slowest.Length), slowest.Length - 1)];
    }
    public double[] Recent(int count) => [.. _times.Skip(Math.Max(0, _times.Count - count))];

    public void AddRange(IEnumerable<double> times) { foreach (var t in times) Add(t); }
}

/// <summary>One line of PresentMon's output: a program put a frame on the screen.</summary>
public readonly record struct FrameLine(int ProcessId, string Chain, double Ms);

/// <summary>
/// Reads PresentMon's table. Columns are found by their names, because their order differs between versions, and counted
/// from the right, because the first one is the program's file name, which may hold a comma.
/// </summary>
public sealed class PresentMonReader
{
    int _pid = -1, _chain = -1, _ms = -1;
    public bool Ready => _pid > 0 && _ms > 0;

    public FrameLine? Read(string line)
    {
        var cells = line.Split(',');
        if (!Ready)
        {
            int Find(string name) { var i = Array.FindIndex(cells, c => c.Trim().Equals(name, StringComparison.OrdinalIgnoreCase)); return i < 0 ? -1 : cells.Length - i; }
            (_pid, _chain, _ms) = (Find("ProcessID"), Find("SwapChainAddress"), Find("MsBetweenPresents"));
            return null;
        }
        if (cells.Length < Math.Max(_pid, _ms)) return null;
        return int.TryParse(cells[^_pid], NumberStyles.None, CultureInfo.InvariantCulture, out var pid) && double.TryParse(cells[^_ms], NumberStyles.Float, CultureInfo.InvariantCulture, out var ms) && ms > 0 && double.IsFinite(ms)
            ? new(pid, _chain > 0 && _chain <= cells.Length ? cells[^_chain] : "", ms) : null;
    }
}

/// <summary>Collects frames by program between two answers.</summary>
public sealed class FrameCollector
{
    const int Most = 4096;
    readonly Dictionary<int, List<FrameLine>> _frames = [];
    public void Add(FrameLine f)
    {
        lock (_frames)
        {
            if (!_frames.TryGetValue(f.ProcessId, out var list)) { if (_frames.Count >= 256) _frames.Clear(); _frames[f.ProcessId] = list = []; }
            if (list.Count >= Most) list.RemoveRange(0, Most / 2);
            list.Add(f);
        }
    }
    /// <summary>The frames of one program since the last call. A program that draws in several places counts by the busiest one.</summary>
    public double[] Take(int pid)
    {
        lock (_frames)
        {
            if (!_frames.Remove(pid, out var list)) return [];
            return [.. list.GroupBy(f => f.Chain).MaxBy(g => g.Count())!.Select(f => f.Ms)];
        }
    }
}

/// <summary>What the sensor program measured. Null for what this device does not report.</summary>
public sealed record SensorReading
{
    public double? CpuCelsius { get; init; }
    public double? CpuWatts { get; init; }
    public double? GpuCelsius { get; init; }
    public double? GpuWatts { get; init; }
    public double? GpuFanRpm { get; init; }
    /// <summary>True when the driver is there that the processor's own sensor needs.</summary>
    public bool Driver { get; init; }

    public string Write()
    {
        static string V(double? v) => v is { } n && double.IsFinite(n) ? n.ToString("0.#", CultureInfo.InvariantCulture) : "";
        return $"={V(CpuCelsius)};{V(CpuWatts)};{V(GpuCelsius)};{V(GpuWatts)};{V(GpuFanRpm)};{(Driver ? 1 : 0)}";
    }
    public static SensorReading? Read(string line)
    {
        if (line is not ['=', .. var rest] || rest.TrimEnd().Split(';') is not { Length: 6 } p) return null;
        static double? V(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : null;
        return new() { CpuCelsius = V(p[0]), CpuWatts = V(p[1]), GpuCelsius = V(p[2]), GpuWatts = V(p[3]), GpuFanRpm = V(p[4]), Driver = p[5] == "1" };
    }
}

/// <summary>Why there is or is not a frame rate.</summary>
public enum FeedState { Connecting, Ready, NoService, NoCounter }

/// <summary>
/// The conversation between the launcher and the service. The launcher writes a process id on a line of its own. The service
/// answers twice a second with that id and the milliseconds of each new frame, and once a second with a line of <see cref="SensorReading"/>.
/// A line that starts with "!" says that frames cannot be counted. Nothing else can be asked for.
/// </summary>
public static class FrameProtocol
{
    public const string Pipe = "nightglass-frames";
    public static string Answer(int pid, IEnumerable<double> times) => string.Join(' ', times.Select(t => t.ToString("0.###", CultureInfo.InvariantCulture)).Prepend(pid.ToString(CultureInfo.InvariantCulture)));
    public static (int ProcessId, double[] Times)? Read(string line)
    {
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var pid)) return null;
        return (pid, [.. parts.Skip(1).Select(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var t) ? t : 0).Where(t => t > 0)]);
    }
    public static int? ReadRequest(string line) => int.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out var pid) && pid > 0 ? pid : null;
}

/// <summary>Where the overlay gets a game's frames from.</summary>
public interface IFrameFeed
{
    /// <summary>Process id and milliseconds of each new frame. Raised on any thread.</summary>
    event Action<int, double[]>? Arrived;
    /// <summary>Temperatures and the like. Raised on any thread.</summary>
    event Action<SensorReading>? Sensed;
    FeedState State { get; }
    /// <param name="processId">0 for the sensors alone.</param>
    void Watch(int processId);
    void Stop();
}
