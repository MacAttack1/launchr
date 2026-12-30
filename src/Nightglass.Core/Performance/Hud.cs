using System.Globalization;
using Nightglass.Core.Device;
namespace Nightglass.Core.Performance;

public enum HudPlace { TopLeft, TopCenter, TopRight, MiddleLeft, MiddleRight, BottomLeft, BottomCenter, BottomRight }

/// <summary>What can be chosen for the overlay, in the order in which it is drawn.</summary>
public enum HudItem { Time, Gpu, GpuTemperature, GpuWatts, GpuFan, Cpu, CpuTemperature, CpuWatts, CpuClock, Vram, Ram, Battery, BatteryDetails, Fps, FrameTime, Average, Lows, Graph }

/// <summary>
/// What the performance overlay shows and how it looks. Names, presets and colours follow MangoHud, the overlay of Linux
/// players, and <see cref="Parse"/> reads MangoHud's own configuration files. MangoHud itself does not run on Windows.
/// </summary>
public sealed record HudConfig
{
    public bool Hidden { get; init; }
    public bool Horizontal { get; init; }
    public bool Fps { get; init; }
    /// <summary>Only the number, without its unit.</summary>
    public bool FpsOnly { get; init; }
    public bool FrameTime { get; init; }
    public bool Graph { get; init; }
    public bool Lows { get; init; }
    public bool Average { get; init; }
    public bool Gpu { get; init; }
    public bool GpuTemperature { get; init; }
    public bool GpuFan { get; init; }
    public bool GpuWatts { get; init; }
    public bool Vram { get; init; }
    public bool Cpu { get; init; }
    public bool CpuClock { get; init; }
    public bool CpuTemperature { get; init; }
    public bool CpuWatts { get; init; }
    public bool Ram { get; init; }
    public bool Battery { get; init; }
    public bool BatteryWatts { get; init; }
    public bool BatteryTime { get; init; }
    public bool Time { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = [];

    public HudPlace Place { get; init; } = HudPlace.TopLeft;
    /// <summary>1 is MangoHud's usual text size, 24.</summary>
    public double Scale { get; init; } = 1;
    public double Opacity { get; init; } = 0.5;
    public double Corners { get; init; } = 8;
    public string GpuText { get; init; } = "GPU";
    public string CpuText { get; init; } = "CPU";
    public string GpuColour { get; init; } = "2E9762";
    public string CpuColour { get; init; } = "2E97CB";
    public string VramColour { get; init; } = "AD64C1";
    public string RamColour { get; init; } = "C26693";
    public string FpsColour { get; init; } = "EB5B5B";
    public string GraphColour { get; init; } = "00FF00";
    public string BatteryColour { get; init; } = "FF9078";
    public string TextColour { get; init; } = "FFFFFF";
    public string BackColour { get; init; } = "020202";

    /// <summary>Steam Deck players know these four steps from its performance slider.</summary>
    public static HudConfig Preset(int level) => level switch
    {
        <= 0 => new() { Hidden = true },
        1 => new() { Fps = true, FpsOnly = true },
        2 => new() { Horizontal = true, Fps = true, FrameTime = true, Graph = true, Gpu = true, Cpu = true, Ram = true, Battery = true },
        3 => new() { Fps = true, FrameTime = true, Graph = true, Gpu = true, GpuTemperature = true, Vram = true, Cpu = true, CpuTemperature = true, Ram = true, Battery = true },
        _ => new() { Fps = true, FrameTime = true, Graph = true, Lows = true, Average = true, Gpu = true, GpuTemperature = true, GpuFan = true, GpuWatts = true, Vram = true, Cpu = true, CpuTemperature = true, CpuWatts = true, CpuClock = true, Ram = true, Battery = true, BatteryWatts = true, BatteryTime = true, Time = true }
    };

    static readonly Dictionary<HudItem, (Func<HudConfig, bool> Get, Func<HudConfig, HudConfig> Set)> Switches = new()
    {
        [HudItem.Time] = (c => c.Time, c => c with { Time = true }), [HudItem.Gpu] = (c => c.Gpu, c => c with { Gpu = true }), [HudItem.GpuTemperature] = (c => c.GpuTemperature, c => c with { GpuTemperature = true }),
        [HudItem.GpuWatts] = (c => c.GpuWatts, c => c with { GpuWatts = true }), [HudItem.GpuFan] = (c => c.GpuFan, c => c with { GpuFan = true }), [HudItem.Cpu] = (c => c.Cpu, c => c with { Cpu = true }),
        [HudItem.CpuTemperature] = (c => c.CpuTemperature, c => c with { CpuTemperature = true }), [HudItem.CpuWatts] = (c => c.CpuWatts, c => c with { CpuWatts = true }), [HudItem.CpuClock] = (c => c.CpuClock, c => c with { CpuClock = true }),
        [HudItem.Vram] = (c => c.Vram, c => c with { Vram = true }), [HudItem.Ram] = (c => c.Ram, c => c with { Ram = true }), [HudItem.Battery] = (c => c.Battery, c => c with { Battery = true }),
        [HudItem.BatteryDetails] = (c => c.BatteryWatts || c.BatteryTime, c => c with { BatteryWatts = true, BatteryTime = true }), [HudItem.Fps] = (c => c.Fps, c => c with { Fps = true }), [HudItem.FrameTime] = (c => c.FrameTime, c => c with { FrameTime = true }),
        [HudItem.Average] = (c => c.Average, c => c with { Average = true }), [HudItem.Lows] = (c => c.Lows, c => c with { Lows = true }), [HudItem.Graph] = (c => c.Graph, c => c with { Graph = true })
    };
    /// <summary>The user's own choice of items. The frame rate alone is drawn as one large number.</summary>
    public static HudConfig Of(IEnumerable<HudItem> items)
    {
        var all = items.Distinct().ToList();
        return all.Aggregate(new HudConfig { Hidden = all.Count == 0, FpsOnly = all is [HudItem.Fps] }, (c, i) => Switches[i].Set(c));
    }
    public IEnumerable<HudItem> Items => Enum.GetValues<HudItem>().Where(i => Switches[i].Get(this));

    /// <summary>Reads a MangoHud.conf. Settings that Nightglass has no answer to are skipped, so any file works.</summary>
    public static HudConfig Parse(string text)
    {
        var pairs = new List<(string Key, string? Value)>();
        foreach (var raw in text.Split('\n').Take(2000))
        {
            var line = raw.Split('#')[0].Trim().TrimStart('\uFEFF');
            if (line.Length == 0) continue;
            var at = line.IndexOf('=');
            pairs.Add(at < 0 ? (line.ToLowerInvariant(), null) : (line[..at].Trim().ToLowerInvariant(), line[(at + 1)..].Trim()));
        }
        var c = new HudConfig { Fps = true, FrameTime = true, Graph = true, Gpu = true, Cpu = true }; // MangoHud's own start
        foreach (var (k, v) in pairs) if (k == "preset" && int.TryParse(v?.Split(',')[0], out var p) && p >= 0) c = Preset(p);
        foreach (var (k, v) in pairs)
        {
            var on = v != "0";
            double? Number() => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : null;
            string Colour(string before) => v is { Length: 6 } && v.All(char.IsAsciiHexDigit) ? v.ToUpperInvariant() : before;
            string Word(string before) => string.IsNullOrEmpty(v) ? before : v[..Math.Min(v.Length, 24)];
            c = k switch
            {
                "no_display" => c with { Hidden = on },
                "full" when on => Preset(4),
                "horizontal" => c with { Horizontal = on },
                "fps" => c with { Fps = on },
                "fps_only" => on ? Preset(1) with { Place = c.Place, Scale = c.Scale, Opacity = c.Opacity } : c,
                "frametime" => c with { FrameTime = on },
                "frame_timing" => c with { Graph = on },
                "fps_metrics" => c with { Lows = on && (v is null || v.Contains("0.01") || v.Contains("0.001")), Average = on && (v is null || v.Contains("avg", StringComparison.OrdinalIgnoreCase)) },
                "gpu_stats" => c with { Gpu = on },
                "gpu_temp" => c with { GpuTemperature = on },
                "gpu_power" => c with { GpuWatts = on },
                "cpu_temp" => c with { CpuTemperature = on },
                "cpu_power" => c with { CpuWatts = on },
                "gpu_fan" => c with { GpuFan = on },
                "vram" => c with { Vram = on },
                "cpu_stats" => c with { Cpu = on },
                "cpu_mhz" => c with { CpuClock = on },
                "ram" => c with { Ram = on },
                "battery" => c with { Battery = on },
                "battery_watt" => c with { BatteryWatts = on },
                "battery_time" => c with { BatteryTime = on },
                "time" => c with { Time = on },
                "custom_text" or "custom_text_center" when !string.IsNullOrEmpty(v) && c.Notes.Count < 4 => c with { Notes = [.. c.Notes, v[..Math.Min(v.Length, 60)]] },
                "position" => c with { Place = Places(v) ?? c.Place },
                "font_size" when Number() is { } n => c with { Scale = Math.Clamp(n / 24, 0.4, 3) },
                "font_scale" when Number() is { } n => c with { Scale = Math.Clamp(c.Scale * n, 0.4, 3) },
                "background_alpha" when Number() is { } n => c with { Opacity = Math.Clamp(n, 0, 1) },
                "round_corners" when Number() is { } n => c with { Corners = Math.Clamp(n, 0, 30) },
                "gpu_text" => c with { GpuText = Word(c.GpuText) },
                "cpu_text" => c with { CpuText = Word(c.CpuText) },
                "gpu_color" => c with { GpuColour = Colour(c.GpuColour) },
                "cpu_color" => c with { CpuColour = Colour(c.CpuColour) },
                "vram_color" => c with { VramColour = Colour(c.VramColour) },
                "ram_color" => c with { RamColour = Colour(c.RamColour) },
                "engine_color" => c with { FpsColour = Colour(c.FpsColour) },
                "frametime_color" => c with { GraphColour = Colour(c.GraphColour) },
                "battery_color" => c with { BatteryColour = Colour(c.BatteryColour) },
                "text_color" => c with { TextColour = Colour(c.TextColour) },
                "background_color" => c with { BackColour = Colour(c.BackColour) },
                _ => c
            };
        }
        return c;
    }
    static HudPlace? Places(string? v) => v?.ToLowerInvariant() switch
    {
        "top-left" => HudPlace.TopLeft, "top-center" => HudPlace.TopCenter, "top-right" => HudPlace.TopRight, "middle-left" => HudPlace.MiddleLeft, "middle-right" => HudPlace.MiddleRight,
        "bottom-left" => HudPlace.BottomLeft, "bottom-center" => HudPlace.BottomCenter, "bottom-right" => HudPlace.BottomRight, _ => null
    };

    /// <summary>The user's own file, where MangoHud's Windows ports look for it too.</summary>
    public static string UserFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MangoHud", "MangoHud.conf");
}

public readonly record struct HudCell(string Number, string Unit);
public sealed record HudRow(string Label, string Colour, params HudCell[] Cells);

public static class Hud
{
    static string N(double v, string format = "0") => v.ToString(format, CultureInfo.CurrentCulture);

    /// <summary>The lines to draw. A value the device does not report is left out, and so is a line without any value.</summary>
    public static IReadOnlyList<HudRow> Rows(HudConfig c, PerformanceSample s, FrameStats frames, BatteryInfo? battery, DateTime now)
    {
        var rows = new List<HudRow>();
        void Add(string label, string colour, params HudCell?[] cells) { var given = cells.OfType<HudCell>().ToArray(); if (given.Length > 0) rows.Add(new(label, colour, given)); }
        static HudCell? Cell(bool wanted, double? v, string unit, string format = "0") => wanted && v is { } n ? new(N(n, format), unit) : null;

        if (c.Time) Add("", c.TextColour, new HudCell(now.ToString("t"), ""));
        Add(c.GpuText, c.GpuColour, Cell(c.Gpu, s.GpuPercent, "%"), Cell(c.GpuTemperature, s.GpuCelsius, "°C"), Cell(c.GpuWatts, s.GpuWatts, "W"), Cell(c.GpuFan, s.GpuFanRpm, "RPM"));
        Add(c.CpuText, c.CpuColour, Cell(c.Cpu, s.CpuPercent, "%"), Cell(c.CpuTemperature, s.CpuCelsius, "°C"), Cell(c.CpuWatts, s.CpuWatts, "W"), Cell(c.CpuClock, s.CpuMhz, "MHz"));
        if (c.CpuTemperature && s.CpuCelsius is null) Add("SYS", c.CpuColour, Cell(true, s.DeviceCelsius, "°C")); // not the processor's own sensor, and not called so
        if (c.Vram) Add("VRAM", c.VramColour, Cell(true, s.VramUsedGb, "GiB", "0.0"));
        if (c.Ram) Add("RAM", c.RamColour, Cell(true, s.MemoryUsedGb, "GiB", "0.0"));
        if (battery is { } b && (c.Battery || c.BatteryWatts || c.BatteryTime))
            Add("BATT", c.BatteryColour, Cell(c.Battery, b.Percent, "%"), Cell(c.BatteryWatts, b.Watts, "W", "0.0"), c.BatteryTime && b.Remaining is { } r ? new HudCell($"{(int)r.TotalHours}:{r.Minutes:00}", "h") : null);
        // A dash says that the frame rate is chosen and that nothing has been counted yet.
        if (c.Fps) Add(c.FpsOnly ? "" : "FPS", c.FpsColour, new HudCell(frames.Fps is { } fps ? N(fps) : "–", ""), Cell(c.FrameTime && !c.FpsOnly && frames.Any, frames.Last, "ms", "0.0"));
        else if (c.FrameTime && frames.Any) Add("FPS", c.FpsColour, Cell(true, frames.Last, "ms", "0.0"));
        if (c.Average) Add("AVG", c.FpsColour, Cell(true, frames.Average, "FPS"));
        if (c.Lows) { Add("1%", c.FpsColour, Cell(true, frames.Low(.01), "FPS")); Add("0.1%", c.FpsColour, Cell(true, frames.Low(.001), "FPS")); }
        foreach (var note in c.Notes) Add("", c.TextColour, new HudCell(note, ""));
        return rows;
    }
}
