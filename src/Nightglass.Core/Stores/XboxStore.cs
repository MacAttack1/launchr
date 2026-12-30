using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Nightglass.Contracts;
namespace Nightglass.Core.Stores;

/// <summary>
/// Xbox app and Game Pass titles. Each drive that holds games has a .GamingRoot file naming the folder.
/// Older Store games outside that folder are not listed.
/// </summary>
public sealed class XboxStore : IStoreProvider
{
    public string Id => "xbox";
    public string DisplayName => "Xbox";

    public bool IsPresent(IStoreHost host) => host.DriveRoots.Any(d => File.Exists(Path.Combine(d, ".GamingRoot")))
        || host.RegistrySubKeys(@"HKLM64\SOFTWARE\Microsoft\GamingServices").Count > 0;
    public LaunchSpec? OpenClient(IStoreHost host) => new(LaunchKind.PackagedApp, "Microsoft.GamingApp_8wekyb3d8bbwe!Microsoft.Xbox.App");

    public IEnumerable<StoreGame> FindInstalledGames(IStoreHost host)
    {
        foreach (var drive in host.DriveRoots)
        {
            var marker = Path.Combine(drive, ".GamingRoot");
            if (!File.Exists(marker) || host.Try(marker, () => GamingFolder(File.ReadAllBytes(marker))) is not { } folder) continue;
            var root = Path.Combine(drive, folder);
            if (!Directory.Exists(root)) continue;
            foreach (var game in Directory.EnumerateDirectories(root))
                if (host.Try(game, () => ReadGame(Path.Combine(game, "Content"))) is { } found) yield return found;
        }
    }

    /// <summary>Format: "RGBX", a 32-bit count, then a null-terminated UTF-16 relative path.</summary>
    public static string? GamingFolder(byte[] data)
    {
        if (data.Length < 10 || Encoding.ASCII.GetString(data, 0, 4) != "RGBX") return null;
        var path = Encoding.Unicode.GetString(data, 8, (data.Length - 8) & ~1).Split('\0')[0].Trim('\\');
        return path.Length == 0 || path.Contains("..") || path.Contains(':') ? null : path;
    }

    StoreGame? ReadGame(string content)
    {
        var configFile = Path.Combine(content, "MicrosoftGame.config");
        var manifestFile = StoreHelpers.FirstFile(Path.Combine(content, "appxmanifest.xml"), Path.Combine(content, "AppxManifest.xml"));
        if (!File.Exists(configFile) || manifestFile is null) return null;
        var config = XDocument.Load(configFile).Root!;
        var manifest = XDocument.Load(manifestFile).Root!;
        XElement? M(string name) => manifest.Descendants().FirstOrDefault(e => e.Name.LocalName == name);
        var identity = M("Identity");
        var appId = (string?)M("Application")?.Attribute("Id");
        if ((string?)identity?.Attribute("Name") is not { } name || (string?)identity.Attribute("Publisher") is not { } publisher || appId is null) return null;
        var visuals = config.Element("ShellVisuals");
        var title = (string?)visuals?.Attribute("DefaultDisplayName") ?? M("DisplayName")?.Value ?? name;
        if (title.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) title = name;
        string? Image(string attribute) => (string?)visuals?.Attribute(attribute) is { } p ? StoreHelpers.FirstFile(Path.Combine(content, p.Replace('\\', Path.DirectorySeparatorChar))) : null;
        var aumid = $"{name}_{PublisherHash(publisher)}!{appId}";
        return new(Id, name, title, new(LaunchKind.PackagedApp, aumid, ProcessRoot: content))
        {
            InstallDirectory = content,
            CoverPath = Image("Square480x480Logo") ?? Image("Square150x150Logo"),
            BackgroundPath = Image("SplashScreenImage"),
        };
    }

    /// <summary>The 13-character publisher ID in package family names: SHA-256, first 64 bits, base 32.</summary>
    public static string PublisherHash(string publisher)
    {
        const string alphabet = "0123456789abcdefghjkmnpqrstvwxyz";
        var hash = SHA256.HashData(Encoding.Unicode.GetBytes(publisher));
        var bits = string.Concat(hash.Take(8).Select(b => Convert.ToString(b, 2).PadLeft(8, '0'))) + "0";
        return string.Concat(Enumerable.Range(0, 13).Select(i => alphabet[Convert.ToInt32(bits.Substring(i * 5, 5), 2)]));
    }
}
