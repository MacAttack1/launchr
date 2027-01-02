using Nightglass.Core.Performance;
namespace Nightglass.Core.Infrastructure;

public sealed class AppSettings
{
    /// <summary>Null until chosen. LAUNCHR then leaves Windows' own power settings alone.</summary>
    public PerformanceProfile? Profile { get; set; }
    public bool ReduceMotion { get; set; }
    public bool ShowPerformanceOverlay { get; set; }
    /// <summary>What the overlay shows. Null for what version 0.4.0 kept in <see cref="OverlayLevel"/>.</summary>
    public List<HudItem>? OverlayItems { get; set; }
    public bool? OverlayHorizontal { get; set; }
    /// <summary>1 to 4, from only the frame rate to everything, or 5 for the user's own MangoHud.conf.</summary>
    public int OverlayLevel { get; set; } = 3;
    public HudPlace OverlayPlace { get; set; } = HudPlace.TopLeft;
    public double OverlayScale { get; set; } = 1;
    public double OverlayOpacity { get; set; } = 0.5;
    /// <summary>The quick menu shows only the first part of its page on performance.</summary>
    public bool PerformanceBasic { get; set; }
    public double InterfaceScale { get; set; } = 1.0;
    /// <summary>Startup programs to run in Gaming Mode. Explorer normally starts these, and it is not running there.</summary>
    public List<string> GamingStartupApps { get; set; } = [];
    /// <summary>Two-letter interface language, or null to follow Windows.</summary>
    public string? Language { get; set; }
    /// <summary>The theme in use: the name of one that comes with LAUNCHR, or the number of one of the user's own.</summary>
    public string Sky { get; set; } = "Midwatch";
    /// <summary>True for the theme's background on Home, false for the game's picture, null for what the theme says.</summary>
    public bool? SceneOnHome { get; set; }
    public bool SetupDone { get; set; }
    /// <summary>Where setup continues if the device restarts halfway.</summary>
    public int SetupStep { get; set; }
    /// <summary>The version whose changes were last shown.</summary>
    public string? SeenVersion { get; set; }
    public bool Sounds { get; set; } = true;
    /// <summary>Music in the menus, for themes that have any.</summary>
    public bool Music { get; set; } = true;
    public int MusicVolume { get; set; } = 70;
    /// <summary>Music chosen for a theme instead of its own: "None", the name of a piece, or "file:" and a name in the music folder.</summary>
    public Dictionary<string, string> ThemeMusic { get; set; } = [];
    /// <summary>The name of the sound pack that a theme uses.</summary>
    public Dictionary<string, string> ThemeSounds { get; set; } = [];
    /// <summary>Packs from the device's ISO that were taken over already, so that they do not come back after the user removed them.</summary>
    public List<string> PacksTaken { get; set; } = [];
    /// <summary>The drive for new downloads, or null for the one Windows is on.</summary>
    public string? DownloadDrive { get; set; }
    public bool DownloadWhilePlaying { get; set; }
    public bool DownloadArtwork { get; set; } = true;
    public static AppSettings Load(string path) => JsonStore.Load(path, () => new AppSettings());
}
