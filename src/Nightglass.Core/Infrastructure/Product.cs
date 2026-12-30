namespace Nightglass.Core.Infrastructure;

/// <summary>The name and home of this product. Anything shown to people takes the name from here.</summary>
public static class Product
{
    public const string Name = "LAUNCHR";
    /// <summary>
    /// The name of its program files, folders and service. The product was called Nightglass up to 0.6.0, and an installed
    /// Nightglass only accepts an update whose programs still have these names. Settings and libraries stay where they are, too.
    /// </summary>
    public const string Id = "Nightglass";
    /// <summary>
    /// Where releases come from: asked in this order, and only downloads from these repositories' releases are accepted. There
    /// are two because the repository can be renamed. When there is no release, devices are told so. Never put a token here.
    /// </summary>
    public static readonly IReadOnlyList<string> Repositories = ["MacAttack1/LAUNCHR", "MacAttack1/nightglass"];
    public static string UpdateFeed(string repository) => $"https://api.github.com/repos/{repository}/releases/latest";
    public static Version Version { get; } = Trim(typeof(Product).Assembly.GetName().Version!);
    public static Version Trim(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}
