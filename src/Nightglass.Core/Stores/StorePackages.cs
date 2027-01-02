namespace Nightglass.Core.Stores;

/// <summary>
/// Store programs that Windows' own package manager (winget) can install. Winget downloads each one from the store's
/// own address and checks its hash. The Xbox app is part of Windows 11, so it is not listed.
/// </summary>
public static class StorePackages
{
    public static readonly IReadOnlyDictionary<string, string> Winget = new Dictionary<string, string>
    {
        ["steam"] = "Valve.Steam", ["epic"] = "EpicGames.EpicGamesLauncher", ["gog"] = "GOG.Galaxy", ["ubisoft"] = "Ubisoft.Connect", ["ea"] = "ElectronicArts.EADesktop",
        ["battlenet"] = "Blizzard.BattleNet", ["amazon"] = "Amazon.Games", ["itch"] = "ItchIo.Itch", ["rockstar"] = "RockstarGames.Launcher"
    };

    /// <summary>
    /// The driver that lets Libre Hardware Monitor read the processor's own temperature sensor. It is signed, open source, and only
    /// installed when the user asks for it. Setup knows it by this name.
    /// </summary>
    public const string SensorDriver = "sensor-driver", SensorDriverPackage = "namazso.PawnIO";
    public const string Discord = "Discord.Discord";
    public static string RemoveArguments(string package) => $"uninstall --id {package} --exact --silent --disable-interactivity --accept-source-agreements";

    public static string Arguments(string package) =>
        $"install --id {package} --exact --source winget --silent --disable-interactivity --accept-package-agreements --accept-source-agreements";
}
