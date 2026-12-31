namespace Nightglass.Core.Infrastructure;

/// <summary>Every location LAUNCHR writes to. Nothing outside these folders is touched at run time.</summary>
public sealed class AppPaths(string userRoot)
{
    public static AppPaths ForCurrentUser() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nightglass"));

    public string Root { get; } = userRoot;
    public string BootState => Path.Combine(Root, "boot-state.json");
    public string Bindings => Path.Combine(Root, "bindings.json");
    public string Settings => Path.Combine(Root, "settings.json");
    public string Library => Path.Combine(Root, "library.json");
    public string Downloads => Path.Combine(Root, "downloads.json");
    public string Themes => Path.Combine(Root, "themes");
    public string Music => Path.Combine(Root, "music");
    public string Sounds => Path.Combine(Root, "sounds");
    /// <summary>Sound packs that the owner put into the ISO. The setup files stay in this folder.</summary>
    public static string DevicePacks => Machine.Linux ? "/var/lib/launchr/packs" : Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? "", "LaunchrSetup", "packs");
    public string Tools => Path.Combine(Root, "tools");
    public string PowerBackup => Path.Combine(Root, "power-backup.json");
    public string ArtCache => Path.Combine(Root, "art");
    public string Captures { get; } = Earlier(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Product.Id + " captures")) ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Product.Name + " captures");
    /// <summary>A folder from before the product was renamed stays in use, so that nobody has two.</summary>
    static string? Earlier(string folder) => Directory.Exists(folder) ? folder : null;
    public string Logs => Path.Combine(Root, "logs");
}
