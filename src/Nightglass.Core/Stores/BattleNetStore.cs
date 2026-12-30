using Nightglass.Contracts;
namespace Nightglass.Core.Stores;

public sealed class BattleNetStore : IStoreProvider
{
    public string Id => "battlenet";
    public string DisplayName => "Battle.net";

    // Agent product code -> (code the client accepts for --exec="launch X", title).
    static readonly Dictionary<string, (string Code, string Title)> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["wow"] = ("WoW", "World of Warcraft"), ["wow_classic"] = ("WoWC", "World of Warcraft Classic"),
        ["fenris"] = ("Fen", "Diablo IV"), ["d3"] = ("D3", "Diablo III"), ["osi"] = ("OSI", "Diablo II: Resurrected"),
        ["anbs"] = ("ANBS", "Diablo Immortal"), ["pro"] = ("Pro", "Overwatch 2"), ["hsb"] = ("WTCG", "Hearthstone"),
        ["s1"] = ("S1", "StarCraft"), ["s2"] = ("S2", "StarCraft II"), ["hero"] = ("Hero", "Heroes of the Storm"),
        ["w3"] = ("W3", "Warcraft III: Reforged"), ["auks"] = ("AUKS", "Call of Duty"),
    };

    static string? Client(IStoreHost h) => StoreHelpers.CommandPath(
            h.RegistryValue(@"HKLM32\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Battle.net", "DisplayIcon")) is { } p && File.Exists(p) ? p : null;
    static string Database(IStoreHost h) => Path.Combine(h.ProgramData, "Battle.net", "Agent", "product.db");

    public bool IsPresent(IStoreHost host) => Client(host) is not null;
    public LaunchSpec? OpenClient(IStoreHost host) => StoreHelpers.Client(Client(host));

    public IEnumerable<StoreGame> FindInstalledGames(IStoreHost host)
    {
        if (Client(host) is not { } client || !File.Exists(Database(host))) yield break;
        var products = host.Try("Battle.net product.db", () => ReadProducts(File.ReadAllBytes(Database(host))).ToList());
        foreach (var (uid, product, path) in products ?? [])
        {
            if (uid is "agent" or "bna" || product is "agent" or "bna" || !Directory.Exists(path)) continue;
            var known = Known.TryGetValue(product, out var info) || Known.TryGetValue(uid, out info);
            // An unknown product still appears, but opens the client rather than guessing a launch code.
            yield return new(Id, uid, known ? info.Title : Path.GetFileName(path.TrimEnd('/', '\\')),
                new(LaunchKind.Executable, client, known ? $"--exec=\"launch {info.Code}\"" : "", Path.GetDirectoryName(client), path)) { InstallDirectory = path };
        }
    }

    /// <summary>product.db is protobuf: repeated install (1) { uid 1, product code 2, settings 3 { install path 1 } }.</summary>
    public static IEnumerable<(string Uid, string Product, string Path)> ReadProducts(byte[] data)
    {
        foreach (var install in ProtobufReader.Read(data).Where(f => f.Field == 1 && !f.Bytes.IsEmpty))
        {
            string uid = "", product = "", path = "";
            foreach (var f in ProtobufReader.Read(install.Bytes))
                if (f.Field == 1) uid = f.Bytes.Text();
                else if (f.Field == 2) product = f.Bytes.Text();
                else if (f.Field == 3) path = ProtobufReader.Read(f.Bytes).Where(s => s.Field == 1).Select(s => s.Bytes.Text()).FirstOrDefault() ?? "";
            if (uid != "" && path != "") yield return (uid, product, path);
        }
    }
}
