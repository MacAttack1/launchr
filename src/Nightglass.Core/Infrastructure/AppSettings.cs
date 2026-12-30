using Nightglass.Core.Performance;
namespace Nightglass.Core.Infrastructure;

public sealed class AppSettings
{
    /// <summary>Null until chosen. Nightglass then leaves Windows' own power settings alone.</summary>
    public PerformanceProfile? Profile { get; set; }
    public bool ReduceMotion { get; set; }
    public bool ShowPerformanceOverlay { get; set; }
    public double InterfaceScale { get; set; } = 1.0;
    /// <summary>Startup programs to run in Gaming Mode. Explorer normally starts these, and it is not running there.</summary>
    public List<string> GamingStartupApps { get; set; } = [];
    /// <summary>Two-letter interface language, or null to follow Windows.</summary>
    public string? Language { get; set; }
    /// <summary>Colour theme of the interface.</summary>
    public string Sky { get; set; } = "Midwatch";
    public bool SetupDone { get; set; }
    /// <summary>Where setup continues if the device restarts halfway.</summary>
    public int SetupStep { get; set; }
    /// <summary>The version whose changes were last shown.</summary>
    public string? SeenVersion { get; set; }
    public bool Sounds { get; set; } = true;
    /// <summary>The drive for new downloads, or null for the one Windows is on.</summary>
    public string? DownloadDrive { get; set; }
    public bool DownloadWhilePlaying { get; set; }
    public bool DownloadArtwork { get; set; } = true;
    public static AppSettings Load(string path) => JsonStore.Load(path, () => new AppSettings());
}
