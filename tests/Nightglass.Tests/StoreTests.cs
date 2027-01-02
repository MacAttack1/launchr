using System.Text;
using Microsoft.Data.Sqlite;
using Nightglass.Contracts;
using Nightglass.Core.Library;
using Nightglass.Core.Stores;
namespace Nightglass.Tests;

sealed class FakeHost(TempDir dir) : IStoreHost
{
    public Dictionary<string, Dictionary<string, string>> Registry = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Messages = [];
    public string ProgramData => dir.Folder("pd");
    public string LocalAppData => dir.Folder("local");
    public string RoamingAppData => dir.Folder("roaming");
    public IReadOnlyList<string> DriveRoots => [dir.Folder("drive")];
    public IReadOnlyList<string> RegistrySubKeys(string key) => Registry.Keys.Where(k => k.StartsWith(key + "\\", StringComparison.OrdinalIgnoreCase)).Select(k => k[(key.Length + 1)..].Split('\\')[0]).Distinct().ToList();
    public string? RegistryValue(string key, string name) => Registry.TryGetValue(key, out var v) ? v.GetValueOrDefault(name) : null;
    public void Log(string m) => Messages.Add(m);
    public void Reg(string key, params (string, string)[] values) => Registry[key] = values.ToDictionary(v => v.Item1, v => v.Item2);
}

/// <summary>Fixtures follow the file layouts each store writes. They are samples, not proof against live clients.</summary>
public sealed class StoreTests : IDisposable
{
    readonly TempDir _d = new();
    readonly FakeHost _h;
    public StoreTests() => _h = new(_d);
    public void Dispose() => _d.Dispose();
    List<StoreGame> Find(IStoreProvider p) => [.. p.FindInstalledGames(_h)];

    [Fact] public void Steam()
    {
        var root = _d.Folder("steam"); var second = _d.Folder("games2");
        _h.Reg(@"HKCU\Software\Valve\Steam", ("SteamPath", root));
        _d.Write("steam/steamapps/libraryfolders.vdf", $$"""
            "libraryfolders" { "0" { "path" "{{root}}" } "1" { "path" "{{second}}" "apps" { "620" "1" } } }
            """);
        _d.Write("steam/steamapps/appmanifest_10.acf", """ "AppState" { "appid" "10" "name" "Half \"Quoted\" Game" "StateFlags" "4" "installdir" "HQ" } """);
        _d.Write("steam/steamapps/appmanifest_228980.acf", """ "AppState" { "appid" "228980" "name" "Redist" "StateFlags" "4" } """);
        _d.Write("steam/steamapps/appmanifest_11.acf", "\"AppState\" { broken");
        _d.Write("games2/steamapps/appmanifest_620.acf", """ "AppState" { "appid" "620" "name" "Portal 2" "StateFlags" "1026" "installdir" "Portal 2" "BytesToDownload" "200" "BytesDownloaded" "50" } """);
        _d.Write("steam/appcache/librarycache/620/abcdef/library_600x900.jpg", "x");
        _d.Write("steam/userdata/1/config/localconfig.vdf", """ "UserLocalConfigStore" { "Software" { "Valve" { "Steam" { "apps" { "620" { "LastPlayed" "1700000000" "Playtime" "90" } } } } } } """);
        _d.Write("steam/userdata/1/config/librarycache/achievement_progress.json", """{"nVersion":2,"mapCache":[[620,{"appid":620,"unlocked":12,"total":51,"percentage":23.5}],[1,{"unlocked":0,"total":0}]]}""");
        var games = Find(new SteamStore());
        Assert.Equal(new AchievementCount(12, 51), games.Single(g => g.GameId == "620").Achievements);
        _d.Write("steam/userdata/1/config/librarycache/620.json", """[["descriptions",{"version":1,"data":"x"}],["achievements",{"version":2,"data":{"nTotal":4,"nAchieved":1,"vecHighlight":[{"strID":"A","strName":"Wake Up Call","strDescription":"Survive","bAchieved":true,"rtUnlocked":1700000000,"strImage":"https://a.example/1.jpg"}],"vecUnachieved":[{"strID":"B","strName":"Later","strDescription":"","bAchieved":false,"rtUnlocked":0,"bHidden":false},{"strID":"C","strName":"Secret","bHidden":true}]}}]]""");
        Assert.Equal([("Wake Up Call", true), ("Later", false)], SteamAchievements.Read(_h, "620").Select(a => (a.Name, a.Reached))); Assert.Empty(SteamAchievements.Read(_h, "621")); Assert.Empty(SteamAchievements.Read(_h, "../620"));
        Assert.Equal(["Half \"Quoted\" Game", "Portal 2"], games.Select(g => g.Title).Order());
        var portal = games.Single(g => g.GameId == "620");
        Assert.Equal((InstallState.Downloading, 0.25), (portal.State, portal.DownloadProgress));
        Assert.Equal(TimeSpan.FromMinutes(90), portal.Playtime);
        Assert.NotNull(portal.CoverPath);
        Assert.EndsWith("steam.exe", portal.Launch.Target); Assert.Equal("-silent -nobigpicture -applaunch 620", portal.Launch.Arguments);
        Assert.Single(_h.Messages); // the damaged manifest is reported and does not hide the rest
    }

    [Fact] public void Epic()
    {
        _d.Write("pd/Epic/EpicGamesLauncher/Data/Manifests/a.item", """{"AppName":"Fox","DisplayName":"Fox Game","CatalogNamespace":"ns","CatalogItemId":"it","MainGameAppName":"Fox","InstallLocation":"C:\\Fox","AppCategories":["public","games"],"bIsIncompleteInstall":false}""");
        _d.Write("pd/Epic/EpicGamesLauncher/Data/Manifests/b.item", """{"AppName":"FoxDlc","DisplayName":"Fox DLC","MainGameAppName":"Fox","AppCategories":["addons"]}""");
        _d.Write("pd/Epic/EpicGamesLauncher/Data/Catalog/catcache.bin", Convert.ToBase64String("""[{"id":"it","description":"A fox.","keyImages":[{"type":"DieselGameBoxTall","url":"https://e/x.jpg"}]}]"""u8));
        var g = Assert.Single(Find(new EpicStore()));
        Assert.Equal("com.epicgames.launcher://apps/ns%3Ait%3AFox?action=launch&silent=true", g.Launch.Target);
        Assert.Equal(("A fox.", "https://e/x.jpg"), (g.Description, g.CoverUrl));
    }

    [Fact] public void Gog_with_and_without_galaxy()
    {
        var game = _d.Folder("gog");
        _h.Reg(@"HKLM32\SOFTWARE\GOG.com\Games\1", ("gameName", "Old Game"), ("path", game), ("exe", "C:\\old.exe"), ("workingDir", game));
        _h.Reg(@"HKLM32\SOFTWARE\GOG.com\Games\2", ("gameName", "Old DLC"), ("path", game), ("dependsOn", "1"));
        Assert.Equal("C:\\old.exe", Assert.Single(Find(new GogStore())).Launch.Target);
        _d.Write("galaxy/GalaxyClient.exe", "");
        _h.Reg(@"HKLM32\SOFTWARE\GOG.com\GalaxyClient\paths", ("client", _d.Folder("galaxy")));
        var both = Assert.Single(Find(new GogStore())); Assert.Equal("C:\\old.exe", both.Launch.Target); Assert.Contains("/gameId=1", both.StoreLaunch!.Arguments); // Galaxy is a choice, not a need
    }

    [Fact] public void Ubisoft_ea_and_rockstar()
    {
        var u = _d.Folder("ubi/Game A"); var e = _d.Folder("ea/Game B"); var r = _d.Folder("rs/Game C");
        _h.Reg(@"HKLM32\SOFTWARE\Ubisoft\Launcher\Installs\42", ("InstallDir", u));
        _h.Reg(@"HKLM32\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Uplay Install 42", ("DisplayName", "Assassin A"));
        var ubi = Assert.Single(Find(new UbisoftStore()));
        Assert.Equal(("Assassin A", "uplay://launch/42/0"), (ubi.Title, ubi.Launch.Target));

        _h.Reg(@"HKLM64\SOFTWARE\EA Games\Game B", ("Install Dir", e));
        _d.Write("ea/Game B/__Installer/installerdata.xml", """<DiPManifest><contentIDs><contentID>1038812</contentID></contentIDs><gameTitles><gameTitle locale="de_DE">Spiel</gameTitle><gameTitle locale="en_US">Game B™</gameTitle></gameTitles></DiPManifest>""");
        var ea = Assert.Single(Find(new EaStore()));
        Assert.Equal(("Game B™", "origin2://game/launch?offerIds=1038812"), (ea.Title, ea.Launch.Target));

        _d.Write("rsl/Launcher.exe", "");
        _h.Reg(@"HKLM32\SOFTWARE\Rockstar Games\Launcher", ("InstallFolder", _d.Folder("rsl")));
        _h.Reg(@"HKLM32\SOFTWARE\Rockstar Games\Game C", ("InstallFolder", r));
        Assert.Equal("Game C", Assert.Single(Find(new RockstarStore())).Title);
    }

    [Fact] public void Battle_net()
    {
        static byte[] F(int field, byte[] b) => [(byte)(field << 3 | 2), (byte)b.Length, .. b];
        static byte[] S(int field, string s) => F(field, Encoding.UTF8.GetBytes(s));
        byte[] Install(string uid, string code, string path) => F(1, [.. S(1, uid), .. S(2, code), .. F(3, S(1, path)), 0x28, 0x01]);
        var d4 = _d.Folder("bn/Diablo IV"); var other = _d.Folder("bn/Mystery");
        File.WriteAllBytes(_d.File("pd/Battle.net/Agent/product.db"), [.. Install("fenris", "fenris", d4), .. Install("zzz", "zzz", other), .. Install("agent", "agent", d4)]);
        _d.Write("bnc/Battle.net.exe", "");
        _h.Reg(@"HKLM32\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Battle.net", ("DisplayIcon", $"\"{_d.File("bnc/Battle.net.exe")}\",0"));
        var games = Find(new BattleNetStore());
        Assert.Equal(["Diablo IV", "Mystery"], games.Select(g => g.Title));
        Assert.Equal("--exec=\"launch Fen\"", games[0].Launch.Arguments); Assert.Equal("", games[1].Launch.Arguments);
    }

    [Fact] public void Amazon_and_itch()
    {
        var path = _d.Folder("az/G");
        Sql(_d.File("local/Amazon Games/Data/Games/Sql/GameInstallInfo.sqlite"), $"CREATE TABLE DbSet(Id TEXT, ProductTitle TEXT, InstallDirectory TEXT, Installed INT); INSERT INTO DbSet VALUES('a1','Az Game','{path}',1),('a2','Gone','{path}',0);");
        Assert.Equal("amazon-games://play/a1", Assert.Single(Find(new AmazonStore())).Launch.Target);
        Sql(_d.File("roaming/itch/db/butler.db"), """
            CREATE TABLE games(id INT, title TEXT, short_text TEXT, cover_url TEXT); CREATE TABLE install_locations(id TEXT, path TEXT);
            CREATE TABLE caves(id TEXT, game_id INT, install_location_id TEXT, install_folder_name TEXT, seconds_run INT, last_touched_at TEXT);
            INSERT INTO games VALUES(1,'Tiny','Small.',NULL); INSERT INTO install_locations VALUES('l','/x'); INSERT INTO caves VALUES('c1',1,'l','tiny',120,'2026-01-02T03:04:05Z');
            """);
        var g = Assert.Single(Find(new ItchStore()));
        Assert.Equal((TimeSpan.FromMinutes(2), 2026), (g.Playtime, g.LastPlayed!.Value.Year));
    }
    static void Sql(string file, string sql) { using var c = new SqliteConnection($"Data Source={file};Pooling=False"); c.Open(); using var q = c.CreateCommand(); q.CommandText = sql; q.ExecuteNonQuery(); }

    [Fact] public void Xbox()
    {
        File.WriteAllBytes(_d.File("drive/.GamingRoot"), [.. "RGBX"u8, 1, 0, 0, 0, .. Encoding.Unicode.GetBytes("XboxGames\0")]);
        _d.Write("drive/XboxGames/Halo/Content/MicrosoftGame.config", """<Game><ShellVisuals DefaultDisplayName="Halo X" Square150x150Logo="Logo.png"/></Game>""");
        _d.Write("drive/XboxGames/Halo/Content/Logo.png", "x");
        _d.Write("drive/XboxGames/Halo/Content/appxmanifest.xml", """<Package xmlns="u"><Identity Name="Microsoft.Halo" Publisher="CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US"/><Applications><Application Id="Game"/></Applications></Package>""");
        var g = Assert.Single(Find(new XboxStore()));
        Assert.Equal("Microsoft.Halo_8wekyb3d8bbwe!Game", g.Launch.Target); // the real, well-known Microsoft publisher ID
        Assert.NotNull(g.CoverPath);
    }

    [Fact] public void Missing_stores_are_quiet() { foreach (var p in StoreRegistry.BuiltIn()) { Assert.False(p.IsPresent(_h)); Assert.Empty(Find(p)); } Assert.Empty(_h.Messages); }
}

public class LibraryTests
{
    sealed class P(string id, params StoreGame[] g) : IStoreProvider
    {
        public string Id => id; public string DisplayName => id; public bool IsPresent(IStoreHost h) => true;
        public IEnumerable<StoreGame> FindInstalledGames(IStoreHost h) => g.Length == 0 ? throw new IOException("locked") : g; public LaunchSpec? OpenClient(IStoreHost h) => null;
    }
    static StoreGame G(string store, string title) => new(store, "7", title, new(LaunchKind.Uri, store + "://x"));

    [Fact] public void Merges_stores_keeps_choices_and_survives_a_failing_store()
    {
        using var d = new TempDir(); var host = new FakeHost(d); var file = d.File("lib.json");
        IStoreProvider[] stores = [new P("steam", G("steam", "Pokémon’s Game™"), G("steam", "Doom")), new P("bad"), new P("epic", G("epic", "POKEMONS GAME"), G("epic", "Doom Remastered"))];
        var lib = new GameLibrary(file); lib.Refresh(stores, host);
        Assert.Equal(3, lib.Games.Count); Assert.Single(host.Messages);
        var merged = lib.Games.Single(g => g.Sources.Count == 2);
        lib.Update(merged.Key, r => { r.PreferredStore = "epic"; r.Favorite = true; });
        lib.RecordSession(merged.Key, 60, DateTimeOffset.UnixEpoch);
        lib.AddManual("My Tool", "/x/y.exe");
        var again = new GameLibrary(file); again.Refresh(stores, host);
        merged = again.Games.Single(g => g.Sources.Count == 2);
        Assert.Equal(("epic", true, 60d), (merged.Preferred.StoreId, merged.Record.Favorite, merged.Playtime.TotalSeconds));
        Assert.Contains(again.Games, g => g.Title == "My Tool");
        Assert.False(merged.AcceptsArguments);
        Assert.Equal("Doom", GameSearch.Find(again.Games, "do").First().Title);
        Assert.Empty(GameSearch.Find(again.Games, "oom"));
    }

    [Fact] public void Steam_gets_the_users_arguments()
    {
        var g = new Game("k", "T", [new("steam", "7", "T", new(LaunchKind.Executable, "steam.exe", "-applaunch 7"))], new() { LaunchArguments = "-novid -w 1280" });
        Assert.Equal("-applaunch 7 -novid -w 1280", g.EffectiveLaunch.Arguments);
    }

    [Fact] public void Session_tracker()
    {
        var t = DateTimeOffset.UnixEpoch; var s = new GameSessionTracker(t);
        Assert.Equal(GameSessionTracker.Status.Waiting, s.Observe(false, t.AddSeconds(60)));
        s.Observe(true, t.AddSeconds(70)); s.Observe(false, t.AddSeconds(73)); s.Observe(true, t.AddSeconds(75)); // game's own launcher hands over
        Assert.Equal(GameSessionTracker.Status.Running, s.Observe(true, t.AddSeconds(170)));
        Assert.Equal(GameSessionTracker.Status.Ended, s.Observe(false, t.AddSeconds(180)));
        Assert.Equal(100, s.Played.TotalSeconds);
        Assert.Equal(GameSessionTracker.Status.NeverStarted, new GameSessionTracker(t).Observe(false, t.AddMinutes(4)));
    }
}
