namespace Nightglass.Core.Infrastructure;

/// <summary>Every location Nightglass writes to. Nothing outside these folders is touched at run time.</summary>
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
    public string Tools => Path.Combine(Root, "tools");
    public string PowerBackup => Path.Combine(Root, "power-backup.json");
    public string ArtCache => Path.Combine(Root, "art");
    public string Captures => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Nightglass captures");
    public string Logs => Path.Combine(Root, "logs");
}
