using Nightglass.Core.Performance;
namespace Nightglass.Core.Device;

/// <param name="Watts">What the battery gives or takes right now.</param>
public sealed record BatteryInfo(int Percent, bool Charging, TimeSpan? Remaining, double? Watts = null);
public sealed record DisplayModeInfo(int Width, int Height, int RefreshRate) { public override string ToString() => $"{Width} × {Height}, {RefreshRate} Hz"; }
public enum RadioKind { WiFi, Bluetooth }
public sealed record WifiNetwork(string Name, int Bars, bool Secured, bool Connected);
public sealed record BluetoothDevice(string Id, string Name, bool Paired, bool Connected = false);
/// <summary>Null for what the device or its driver does not report. The two lines on the processor come from the service, because Windows does not give them to every program.</summary>
public sealed record PerformanceSample(double CpuPercent, double? GpuPercent, double MemoryUsedGb, double MemoryTotalGb)
{
    public double? CpuMhz { get; init; }
    public double? GpuCelsius { get; init; }
    public double? GpuFanRpm { get; init; }
    public double? GpuWatts { get; init; }
    public double? CpuCelsius { get; init; }
    public double? CpuWatts { get; init; }
    /// <summary>Of a sensor on the main board, which many laptops and handhelds report to every program.</summary>
    public double? DeviceCelsius { get; init; }
    public double? VramUsedGb { get; init; }
}
public sealed record StartupApp(string Name, string Command);
public sealed record DeviceSummary(string Model, string Processor, string Graphics, string Memory, string Windows, string Storage);

/// <summary>
/// Device controls behind the quick menu and settings. A null value or empty list means this device does
/// not have the feature, and the interface leaves that control out instead of showing a dead one.
/// </summary>
public interface ISystemControls
{
    BatteryInfo? Battery { get; }
    int? Volume { get; set; }
    bool Muted { get; set; }
    int? Brightness { get; set; }

    DisplayModeInfo? CurrentDisplayMode { get; }
    IReadOnlyList<DisplayModeInfo> DisplayModes { get; }
    bool SetDisplayMode(DisplayModeInfo mode);

    /// <summary>True when a network connection reaches the internet, as far as Windows knows.</summary>
    bool Online { get; }
    Task<bool?> GetRadioAsync(RadioKind kind);
    Task<bool> SetRadioAsync(RadioKind kind, bool on);
    Task<IReadOnlyList<WifiNetwork>> ScanWifiAsync();
    /// <summary>Null on success, otherwise the reason to show.</summary>
    Task<string?> ConnectWifiAsync(string name, string? password);
    Task<IReadOnlyList<BluetoothDevice>> FindBluetoothAsync();
    Task<string?> PairBluetoothAsync(string id);
    /// <summary>Devices that are paired already. Quick, because nothing is searched for.</summary>
    Task<IReadOnlyList<BluetoothDevice>> PairedBluetoothAsync() => Task.FromResult<IReadOnlyList<BluetoothDevice>>([]);
    /// <summary>Null on success, otherwise the reason to show.</summary>
    Task<string?> ForgetBluetoothAsync(string id) => Task.FromResult<string?>(null);

    PerformanceProfile? ActiveProfile { get; }
    /// <summary>True when the profiles are the device's own power modes, which set its watts and fan. Known after <see cref="LookAtPower"/>.</summary>
    bool HasDeviceModes => false;
    /// <summary>What the device may draw with this profile, where the maker says so.</summary>
    int? Watts(PerformanceProfile profile) => null;
    /// <summary>Reads which mode the device is in now, because its own buttons or programs may have changed it. Can take a moment.</summary>
    void LookAtPower() { }
    /// <summary>Buttons that only this device has: as a binding names them, and as they are printed on it.</summary>
    IReadOnlyList<(string Button, string Name)> ExtraButtons => [];
    bool ApplyProfile(PerformanceProfile profile);
    /// <summary>What the graphics driver and the screen are set to. With a setting, that is changed first. Null when nothing could be read.</summary>
    Task<GraphicsState?> GraphicsAsync(GraphicsSetting? change = null, int value = 0) => Task.FromResult<GraphicsState?>(null);
    /// <summary>Music or a film in another program. Null when there is none.</summary>
    Task<MediaNow?> PlayingAsync() => Task.FromResult<MediaNow?>(null);
    Task MediaAsync(MediaStep step) => Task.CompletedTask;
    /// <summary>Puts a file or folder into the Recycle Bin. On a drive without one it is deleted. False when Windows refused.</summary>
    bool Recycle(string path) => false;
    /// <summary>Puts back the power settings that were in place before LAUNCHR changed them.</summary>
    bool RestoreOriginalPower();
    PerformanceSample Sample();

    /// <summary>Path of the saved image.</summary>
    Task<string> CaptureScreenAsync();
    /// <summary>Writes the logs and what Windows noted about crashes into one file. Returns its path. Nothing is sent.</summary>
    Task<string> SaveReportAsync(string folder) => throw new NotSupportedException();
    DeviceSummary Describe();
    IReadOnlyList<StartupApp> StartupApps { get; }
}
