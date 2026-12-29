namespace Vela.Core.Infrastructure;

/// <summary>Every location Vela writes to. Nothing outside these folders is touched at run time.</summary>
public sealed class VelaPaths(string userRoot)
{
    public static VelaPaths ForCurrentUser() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Vela"));

    public string Root { get; } = userRoot;
    public string BootState => Path.Combine(Root, "boot-state.json");
    public string Bindings => Path.Combine(Root, "bindings.json");
    public string Settings => Path.Combine(Root, "settings.json");
    public string Library => Path.Combine(Root, "library.json");
    public string PowerBackup => Path.Combine(Root, "power-backup.json");
    public string ArtCache => Path.Combine(Root, "art");
    public string Captures => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Vela captures");
    public string Logs => Path.Combine(Root, "logs");
}
