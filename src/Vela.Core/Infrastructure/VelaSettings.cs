using Vela.Core.Performance;
namespace Vela.Core.Infrastructure;

public sealed class VelaSettings
{
    /// <summary>Null until chosen. Vela then leaves Windows' own power settings alone.</summary>
    public PerformanceProfile? Profile { get; set; }
    public bool ReduceMotion { get; set; }
    public bool ShowPerformanceOverlay { get; set; }
    public double InterfaceScale { get; set; } = 1.0;
    /// <summary>Startup programs to run in Gaming Mode. Explorer normally starts these, and it is not running there.</summary>
    public List<string> GamingStartupApps { get; set; } = [];
    public bool DownloadArtwork { get; set; } = true;
    public static VelaSettings Load(string path) => JsonStore.Load(path, () => new VelaSettings());
}
