using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
namespace Nightglass.Platform.Windows;

/// <summary>
/// Load, clock, memory and temperature from the sources Task Manager uses: Windows' performance counters and the graphics
/// kernel's own report. All of it works without administrator rights and without a driver.
/// </summary>
sealed partial class Counters
{
    internal readonly record struct Reading(double? Gpu, double? CpuMhz, double? Vram, double? Celsius, double? Fan, double? Device);

    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern uint PdhOpenQuery(string? source, nint user, out nint query);
    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounter(nint query, string path, nint user, out nint counter);
    [DllImport("pdh")] static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(nint counter, uint format, ref uint size, out uint count, nint buffer);
    readonly nint _query, _load, _clock, _memory, _zones;
    readonly Lock _gate = new();
    bool _noSensors;

    public Counters()
    {
        if (PdhOpenQuery(null, 0, out _query) != 0) { _query = 0; return; }
        nint Add(string path) => PdhAddEnglishCounter(_query, path, 0, out var c) == 0 ? c : 0;
        _load = Add(@"\GPU Engine(*engtype_3D)\Utilization Percentage");
        _clock = Add(@"\Processor Information(_Total)\Actual Frequency");
        _zones = Add(@"\Thermal Zone Information(*)\High Precision Temperature");
        _memory = Add(@"\GPU Adapter Memory(*)\Dedicated Usage");
    }

    public Reading Read()
    {
        lock (_gate)
        {
            var counted = _query != 0 && PdhCollectQueryData(_query) == 0; // the graphics driver answers even where Windows' counters are broken
            List<(string Name, double Value)> Of(nint counter) => counted ? Values(counter) : [];
            var load = Of(_load);
            var memory = Of(_memory);
            // With two graphics chips, the one that holds the most is the one at work.
            var busiest = memory.Count > 0 ? memory.MaxBy(m => m.Value) : default;
            var (celsius, fan) = Sensors(busiest.Name is { } name && Luid().Match(name) is { Success: true } m ? (Convert.ToInt32(m.Groups[1].Value, 16), Convert.ToUInt32(m.Groups[2].Value, 16)) : null);
            return new(load.Count > 0 ? Math.Clamp(load.Sum(v => v.Value), 0, 100) : null, Of(_clock) is [var clock, ..] && clock.Value > 0 ? clock.Value : null, memory.Count > 0 ? busiest.Value : null, celsius, fan, Device(Of(_zones)));
        }
    }

    readonly Dictionary<string, double> _zoneBefore = [];
    readonly HashSet<string> _zoneAlive = [];
    /// <summary>The warmest zone, in Celsius. Many desktop boards report one number for ever, so a zone counts once it has moved.</summary>
    double? Device(List<(string Name, double Value)> zones)
    {
        double? warmest = null;
        foreach (var (name, tenths) in zones) // tenths of a kelvin
        {
            var celsius = tenths / 10 - 273.15;
            if (celsius is < 10 or > 125) continue;
            if (_zoneBefore.TryGetValue(name, out var before) && Math.Abs(before - celsius) > .05) _zoneAlive.Add(name);
            _zoneBefore[name] = celsius;
            if (_zoneAlive.Contains(name) && !(warmest > celsius)) warmest = celsius;
        }
        return warmest;
    }

    static List<(string Name, double Value)> Values(nint counter)
    {
        var found = new List<(string, double)>();
        uint size = 0;
        if (counter == 0) return found;
        PdhGetFormattedCounterArray(counter, 0x200, ref size, out _, 0);
        if (size == 0) return found;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(counter, 0x200, ref size, out var count, buffer) != 0) return found;
            // items are { name pointer, status, double }: 24 bytes on 64-bit
            for (var i = 0; i < count; i++) if (Marshal.ReadInt32(buffer, i * 24 + 8) is 0 or 1) found.Add((Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, i * 24)) ?? "", BitConverter.Int64BitsToDouble(Marshal.ReadInt64(buffer, i * 24 + 16))));
            return found;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
    [GeneratedRegex("luid_0x([0-9a-f]+)_0x([0-9a-f]+)", RegexOptions.IgnoreCase)] private static partial Regex Luid();

    // ---- Graphics temperature and fan ----
    [StructLayout(LayoutKind.Sequential)] struct ADAPTER { public uint handle, luidLow; public int luidHigh; public uint sources; public int precise; }
    [StructLayout(LayoutKind.Sequential)] struct ENUM { public uint count; public nint adapters; }
    [StructLayout(LayoutKind.Sequential)] struct QUERY { public uint handle; public int type; public nint data; public uint size; }
    [StructLayout(LayoutKind.Sequential)] struct PERFDATA { public uint index; public ulong memory, memoryMax, memoryMaxOver, bandwidth, pcie; public uint fan, power, temperature; public byte powerOverride; }
    [DllImport("gdi32")] static extern int D3DKMTEnumAdapters2(ref ENUM e);
    [DllImport("gdi32")] static extern int D3DKMTQueryAdapterInfo(ref QUERY q);
    [DllImport("gdi32")] static extern int D3DKMTCloseAdapter(ref uint handle);

    (double? Celsius, double? Fan) Sensors((int High, uint Low)? wanted)
    {
        if (_noSensors) return default;
        var width = Marshal.SizeOf<ADAPTER>();
        var list = Marshal.AllocHGlobal(width * 32);
        var data = Marshal.AllocHGlobal(Marshal.SizeOf<PERFDATA>());
        try
        {
            var e = new ENUM { count = 32, adapters = list };
            if (D3DKMTEnumAdapters2(ref e) != 0) { _noSensors = true; return default; }
            (double? Celsius, double? Fan) best = default;
            var sure = false;
            for (var i = 0; i < e.count; i++)
            {
                var a = Marshal.PtrToStructure<ADAPTER>(list + i * width);
                Marshal.StructureToPtr(new PERFDATA(), data, false);
                var q = new QUERY { handle = a.handle, type = 62, data = data, size = (uint)Marshal.SizeOf<PERFDATA>() };
                if (!sure && D3DKMTQueryAdapterInfo(ref q) == 0 && Marshal.PtrToStructure<PERFDATA>(data) is { temperature: > 0 and < 1500 } p) // tenths of a degree
                {
                    sure = wanted == (a.luidHigh, a.luidLow);
                    if (sure || best.Celsius is null) best = (p.temperature / 10.0, p.fan > 0 ? p.fan : null);
                }
                D3DKMTCloseAdapter(ref a.handle);
            }
            return best;
        }
        catch (EntryPointNotFoundException) { _noSensors = true; return default; }
        finally { Marshal.FreeHGlobal(list); Marshal.FreeHGlobal(data); }
    }

    // ---- Battery ----
    [DllImport("powrprof")] static extern uint CallNtPowerInformation(int level, nint input, uint inputSize, byte[] output, uint outputSize);
    /// <summary>What the battery gives or takes, in watts. Null when it rests or does not say.</summary>
    public static double? BatteryWatts()
    {
        var state = new byte[32]; // SYSTEM_BATTERY_STATE: the rate, in milliwatts, is at 16
        if (CallNtPowerInformation(5, 0, 0, state, 32) != 0) return null;
        var rate = Math.Abs((long)BitConverter.ToInt32(state, 16));
        return rate is > 0 and < 500_000 ? rate / 1000.0 : null;
    }
}
