using System.Xml.Linq;
using Nightglass.Contracts;
namespace Nightglass.Core.Stores;

public sealed class GogStore : IStoreProvider
{
    public string Id => "gog";
    public string DisplayName => "GOG Galaxy";
    const string Games = @"HKLM32\SOFTWARE\GOG.com\Games";
    static string? Galaxy(IStoreHost h) => h.RegistryValue(@"HKLM32\SOFTWARE\GOG.com\GalaxyClient\paths", "client") is { } dir
        ? StoreHelpers.FirstFile(Path.Combine(dir, "GalaxyClient.exe")) : null;

    public bool IsPresent(IStoreHost host) => Galaxy(host) is not null || host.RegistrySubKeys(Games).Count > 0;
    public LaunchSpec? OpenClient(IStoreHost host) => StoreHelpers.Client(Galaxy(host));

    public IEnumerable<StoreGame> FindInstalledGames(IStoreHost host)
    {
        var galaxy = Galaxy(host);
        foreach (var id in host.RegistrySubKeys(Games))
        {
            string? V(string name) => host.RegistryValue($@"{Games}\{id}", name);
            if (V("dependsOn") is { Length: > 0 } || V("gameName") is not { } title || V("path") is not { } path || !Directory.Exists(path)) continue;
            // Galaxy tracks achievements and saves; offline installers work without it.
            var launch = galaxy is not null
                ? new LaunchSpec(LaunchKind.Executable, galaxy, $"/command=runGame /gameId={id} /path=\"{path}\"", Path.GetDirectoryName(galaxy), path)
                : V("exe") is { } exe ? new(LaunchKind.Executable, exe, V("launchParam") ?? "", V("workingDir") ?? path, path) : null;
            if (launch is not null) yield return new(Id, id, title, launch) { InstallDirectory = path };
        }
    }
}

public sealed class UbisoftStore : IStoreProvider
{
    public string Id => "ubisoft";
    public string DisplayName => "Ubisoft Connect";
    const string Root = @"HKLM32\SOFTWARE\Ubisoft\Launcher";
    const string Uninstall = @"HKLM32\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Uplay Install ";

    public bool IsPresent(IStoreHost host) => host.RegistryValue(Root, "InstallDir") is not null;
    public LaunchSpec? OpenClient(IStoreHost host) =>
        host.RegistryValue(Root, "InstallDir") is { } d ? StoreHelpers.Client(Path.Combine(d, "UbisoftConnect.exe")) : null;

    public IEnumerable<StoreGame> FindInstalledGames(IStoreHost host)
    {
        foreach (var id in host.RegistrySubKeys(Root + @"\Installs"))
        {
            if (host.RegistryValue($@"{Root}\Installs\{id}", "InstallDir") is not { } path || !Directory.Exists(path)) continue;
            var title = host.RegistryValue(Uninstall + id, "DisplayName") ?? Path.GetFileName(path.TrimEnd('/', '\\'));
            yield return new(Id, id, title, new(LaunchKind.Uri, $"uplay://launch/{id}/0", ProcessRoot: path)) { InstallDirectory = path };
        }
    }
}

public sealed class EaStore : IStoreProvider
{
    public string Id => "ea";
    public string DisplayName => "EA app";
    static readonly string[] Roots = [@"HKLM32\SOFTWARE\EA Games", @"HKLM64\SOFTWARE\EA Games", @"HKLM32\SOFTWARE\Origin Games"];
    static string? Desktop(IStoreHost h) => StoreHelpers.FirstFile(
        h.RegistryValue(@"HKLM64\SOFTWARE\Electronic Arts\EA Desktop", "DesktopAppPath"),
        h.RegistryValue(@"HKLM32\SOFTWARE\Electronic Arts\EA Desktop", "DesktopAppPath"));

    public bool IsPresent(IStoreHost host) => Desktop(host) is not null || Roots.Any(r => host.RegistrySubKeys(r).Count > 0);
    public LaunchSpec? OpenClient(IStoreHost host) => StoreHelpers.Client(Desktop(host));

    public IEnumerable<StoreGame> FindInstalledGames(IStoreHost host)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in Roots)
            foreach (var name in host.RegistrySubKeys(root))
            {
                var path = host.RegistryValue($@"{root}\{name}", "Install Dir") ?? host.RegistryValue($@"{root}\{name}", "InstallDir");
                if (path is null || !Directory.Exists(path) || !seen.Add(Path.TrimEndingDirectorySeparator(path))) continue;
                if (host.Try(path, () => ReadGame(host, root, name, path)) is { } game) yield return game;
            }
    }

    StoreGame? ReadGame(IStoreHost host, string root, string name, string path)
    {
        var file = Path.Combine(path, "__Installer", "installerdata.xml");
        if (!File.Exists(file)) return null; // without a content ID the EA app cannot be asked to start it
        var xml = XDocument.Load(file);
        var id = xml.Descendants("contentID").FirstOrDefault()?.Value;
        if (string.IsNullOrWhiteSpace(id)) return null;
        var titles = xml.Descendants("gameTitle").ToList();
        var title = titles.FirstOrDefault(t => (string?)t.Attribute("locale") == "en_US")?.Value ?? titles.FirstOrDefault()?.Value
            ?? host.RegistryValue($@"{root}\{name}", "DisplayName") ?? name;
        return new(Id, id, title, new(LaunchKind.Uri, $"origin2://game/launch?offerIds={Uri.EscapeDataString(id)}", ProcessRoot: path)) { InstallDirectory = path };
    }
}

public sealed class RockstarStore : IStoreProvider
{
    public string Id => "rockstar";
    public string DisplayName => "Rockstar Games";
    const string Root = @"HKLM32\SOFTWARE\Rockstar Games";
    static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase) { "Launcher", "Rockstar Games Social Club", "Rockstar Games Launcher", "Social Club" };
    static string? Launcher(IStoreHost h) => h.RegistryValue(Root + @"\Launcher", "InstallFolder") is { } d ? StoreHelpers.FirstFile(Path.Combine(d, "Launcher.exe")) : null;

    public bool IsPresent(IStoreHost host) => Launcher(host) is not null;
    public LaunchSpec? OpenClient(IStoreHost host) => StoreHelpers.Client(Launcher(host));

    public IEnumerable<StoreGame> FindInstalledGames(IStoreHost host)
    {
        if (Launcher(host) is not { } launcher) yield break;
        foreach (var name in host.RegistrySubKeys(Root).Where(n => !NotGames.Contains(n)))
            if (host.RegistryValue($@"{Root}\{name}", "InstallFolder") is { } path && Directory.Exists(path))
                yield return new(Id, name, name, new(LaunchKind.Executable, launcher, $"-launchTitleInFolder \"{path}\"", Path.GetDirectoryName(launcher), path)) { InstallDirectory = path };
    }
}
