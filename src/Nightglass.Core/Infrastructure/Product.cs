namespace Nightglass.Core.Infrastructure;

/// <summary>The name and home of this product. Anything shown to people takes the name from here.</summary>
public static class Product
{
    public const string Name = "Nightglass";
    /// <summary>
    /// Where releases come from. To move updates elsewhere, change this one line: only downloads from this repository's
    /// releases are accepted. While it is private, devices are told that no updates are published. Never put a token here.
    /// </summary>
    public const string Repository = "MacAttack1/nightglass";
    public const string UpdateFeed = $"https://api.github.com/repos/{Repository}/releases/latest";
    public static Version Version { get; } = Trim(typeof(Product).Assembly.GetName().Version!);
    public static Version Trim(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}
