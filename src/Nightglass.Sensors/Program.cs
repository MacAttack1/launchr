using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.PawnIo;
using Nightglass.Core.Performance;

// Reads temperatures, fans and power with Libre Hardware Monitor and writes one line a second. The service starts it while an
// overlay is open. It is a program of its own because it calls into graphics drivers: if one of them fails, only this ends.
Computer? computer = null;
bool? driver = null;
while (true)
{
    if (PawnIo.IsInstalled != driver) // also when it was installed or removed a moment ago
    {
        driver = PawnIo.IsInstalled;
        computer?.Close();
        computer = new() { IsCpuEnabled = true, IsGpuEnabled = true };
        try { computer.Open(); } catch (Exception e) { Console.Error.WriteLine("Sensors: " + e.Message); }
    }
    var cpus = new List<IHardware>(); var gpus = new List<IHardware>();
    foreach (var h in computer!.Hardware)
        try { h.Update(); (h.HardwareType == HardwareType.Cpu ? cpus : gpus).Add(h); } catch (Exception e) { Console.Error.WriteLine($"{h.Name}: {e.Message}"); }
    // With two graphics chips, the one that holds the most is the one at work.
    var gpu = gpus.MaxBy(g => g.Sensors.Where(s => s.SensorType == SensorType.SmallData && s.Name.Contains("Memory Used")).Max(s => s.Value) ?? 0);
    var reading = new SensorReading
    {
        CpuCelsius = Of(cpus, SensorType.Temperature, "CPU Package", "Core (Tctl/Tdie)", "Core (Tdie)", "Core (Tctl)", "Core Max", ""),
        CpuWatts = Of(cpus, SensorType.Power, "CPU Package", "Package"),
        GpuCelsius = Of(gpu, SensorType.Temperature, "GPU Core", "GPU Hot Spot", ""),
        GpuWatts = Of(gpu, SensorType.Power, "GPU Package", "GPU Total", "GPU Power", "GPU Core"),
        GpuFanRpm = Of(gpu, SensorType.Fan, "GPU Fan", ""),
        Driver = driver == true
    };
    try { Console.WriteLine(reading.Write()); } catch (IOException) { return; } // nobody listens any more
    Thread.Sleep(1000);
}

// The first of these names that has a value. An empty name takes any.
static double? Of(object? from, SensorType type, params string[] names)
{
    var all = (from switch { IHardware h => [h], IEnumerable<IHardware> many => many, _ => [] }).SelectMany(h => h.Sensors).Where(s => s.SensorType == type && s.Value is > 0 and < 5000 && !(type == SensorType.Temperature && (s.Value > 150 || s.Name.Contains("Distance")))).ToList();
    return names.Select(n => all.FirstOrDefault(s => n.Length == 0 || s.Name.Equals(n, StringComparison.OrdinalIgnoreCase))?.Value).FirstOrDefault(v => v is not null);
}
