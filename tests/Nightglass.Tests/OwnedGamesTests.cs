using System.Text;
using Microsoft.Data.Sqlite;
using Nightglass.Contracts;
using Nightglass.Core.Input;
using Nightglass.Core.Library;
using Nightglass.Core.Stores;
using Nightglass.Core.Windows;
namespace Nightglass.Tests;

/// <summary>The Steam files are written here after the community's description of them, not taken from a real account.</summary>
public sealed class OwnedGamesTests : IDisposable
{
    readonly TempDir _d = new();
    readonly FakeHost _h;
    public OwnedGamesTests() => _h = new(_d);
    public void Dispose() => _d.Dispose();

    // Binary KeyValues. Values are nested tuples, text or numbers.
    static void Kv(BinaryWriter w, IEnumerable<(string, object)> node, List<string>? names)
    {
        foreach (var (key, value) in node)
        {
            w.Write((byte)(value switch { string => 1, int => 2, ulong => 7, _ => 0 }));
            if (names is null) Z(w, key); else { if (!names.Contains(key)) names.Add(key); w.Write(names.IndexOf(key)); }
            switch (value) { case string s: Z(w, s); break; case int i: w.Write(i); break; case ulong u: w.Write(u); break; default: Kv(w, (IEnumerable<(string, object)>)value, names); break; }
        }
        w.Write((byte)8);
    }
    static void Z(BinaryWriter w, string s) { w.Write(Encoding.UTF8.GetBytes(s)); w.Write((byte)0); }
    static byte[] Bytes(Action<BinaryWriter> f) { var m = new MemoryStream(); using (var w = new BinaryWriter(m)) f(w); return m.ToArray(); }
    static (string, object)[] App(string name, string type, string os = "windows") => [("appinfo", new (string, object)[] { ("appid", 1), ("common", new (string, object)[] { ("name", name), ("type", type), ("oslist", os), ("big", 5UL),
        ("library_assets_full", new (string, object)[] { ("library_capsule", new (string, object)[] { ("image", new (string, object)[] { ("english", "abc/library_600x900.jpg") }) }) }) }) })];
    static readonly (uint Id, (string, object)[] Info)[] Apps = [(620, App("Portal Two", "Game")), (621, App("Portal Two Soundtrack", "Music")), (700, App("Not Mine", "game")), (701, App("Mac Only", "game", "macos")), (10, App("Here Already", "game"))];

    static byte[] Licences(params int[] ids) => Bytes(w =>
    {
        w.Write(0x06565528u); w.Write(1u);
        w.Write(77u); w.Write(new byte[20]); w.Write(5u); w.Write(9UL);
        Kv(w, [("77", new (string, object)[] { ("packageid", 77), ("appids", ids.Select((id, i) => (i.ToString(), (object)id)).ToArray()) })], null);
        w.Write(uint.MaxValue);
    });
    static byte[] One(uint magic) => Bytes(w =>
    {
        var names = magic == 0x07564429 ? new List<string>() : null;
        w.Write(magic); w.Write(1u);
        if (names is not null) w.Write(0L);
        foreach (var (id, info) in Apps)
        {
            var body = Bytes(b => { b.Write(2u); b.Write(0u); b.Write(0UL); b.Write(new byte[20]); b.Write(1u); if (magic >= 0x07564428) b.Write(new byte[20]); Kv(b, info, names); });
            w.Write(id); w.Write((uint)body.Length); w.Write(body);
        }
        w.Write(0u);
        if (names is null) return;
        var table = w.BaseStream.Position;
        w.Write((uint)names.Count); foreach (var n in names) Z(w, n);
        w.BaseStream.Position = 8; w.Write(table);
    });
    static byte[] Part(int from, int count) => Bytes(w =>
    {
        var names = new List<string>();
        var bodies = Apps.Skip(from).Take(count).Select(a => (a.Id, Data: Bytes(b => { b.Write(new byte[20]); Kv(b, a.Info, names); }))).ToList();
        var offset = 0;
        var index = Bytes(b => { foreach (var (id, data) in bodies) { b.Write(id); b.Write(offset); b.Write(data.Length); b.Write(30); b.Write(new byte[30]); offset += data.Length; } });
        var table = Bytes(b => { foreach (var n in names) Z(b, n); });
        w.Write(0x0756442Au); w.Write(1u); w.Write(0u); w.Write(256u); w.Write(bodies.Count); w.Write(index.Length); w.Write(names.Count); w.Write(table.Length); w.Write(offset); w.Write(0u); w.Write(0u);
        w.Write(index); w.Write(table); foreach (var (_, data) in bodies) w.Write(data);
    });
    void Put(string file, byte[] data) { _d.Write(file, ""); File.WriteAllBytes(Path.Combine(_d.Folder(Path.GetDirectoryName(file)!), Path.GetFileName(file)), data); }

    SteamStore SignedIn()
    {
        _h.Reg(@"HKCU\Software\Valve\Steam", ("SteamPath", _d.Folder("steam")));
        _d.Write("steam/steam.exe", "");
        _d.Write("steam/config/loginusers.vdf", """ "users" { "7656" { "AccountName" "x" "MostRecent" "1" } } """);
        _d.Write("steam/steamapps/appmanifest_10.acf", """ "AppState" { "appid" "10" "name" "Here Already" "StateFlags" "4" "installdir" "H" } """);
        return new();
    }

    [Theory] [InlineData(0x07564427u)] [InlineData(0x07564428u)] [InlineData(0x07564429u)] [InlineData(0x0756442Au)]
    public void Steam_lists_owned_games_in_every_layout(uint magic)
    {
        var steam = SignedIn();
        Put("steam/appcache/packageinfo.vdf", Licences(620, 621, 701, 10));
        if (magic == 0x0756442A) { Put("steam/appcache/appinfo/appinfo_00.vdf", Part(0, 2)); Put("steam/appcache/appinfo/appinfo_01.vdf", Part(2, 3)); }
        else Put("steam/appcache/appinfo.vdf", One(magic));
        var library = new GameLibrary(Path.Combine(_d.Folder("x"), "lib.json"));
        Assert.True(library.Refresh([steam], _h));
        Assert.Empty(_h.Messages);
        Assert.Equal([("Here Already", true), ("Portal Two", false)], library.Games.Select(g => (g.Title, g.Installed)));
        var portal = library.Games[1].Preferred;
        Assert.Contains("steam://install/620", portal.Launch.Arguments);
        Assert.Equal("https://shared.steamstatic.com/store_item_assets/steam/apps/620/abc/library_600x900.jpg", portal.CoverUrl);
        Assert.False(library.Refresh([steam], _h)); // nothing changed, so nothing is drawn again
        // Downloaded in the background, Steam has no picture of the game on this PC. The addresses must stay.
        _d.Write("steam/steamapps/appmanifest_620.acf", """ "AppState" { "appid" "620" "name" "Portal Two" "StateFlags" "4" "installdir" "P" } """);
        library.Refresh([steam], _h); var here = library.Games[1];
        Assert.Equal((true, null, portal.CoverUrl, portal.BackgroundUrl), (here.Installed, here.CoverPath, here.CoverUrl, here.BackgroundUrl));
        Assert.Null(steam.WriteList(_h));
    }

    [Fact] public void Steam_is_asked_to_write_its_list_only_when_that_helps()
    {
        _h.Reg(@"HKCU\Software\Valve\Steam", ("SteamPath", _d.Folder("steam"))); _d.Write("steam/steam.exe", "");
        Assert.Null(new SteamStore().WriteList(_h)); // nobody signed in
        var steam = SignedIn();
        Assert.Equal("-shutdown", steam.WriteList(_h)!.Value.Quit.Arguments);
        _d.Write("steam/steamapps/appmanifest_11.acf", """ "AppState" { "appid" "11" "name" "Coming" "StateFlags" "1026" "BytesToDownload" "9" "BytesDownloaded" "1" } """);
        Assert.Null(steam.WriteList(_h)); // a download would be interrupted
        Assert.DoesNotContain("gamepadui", steam.OpenClient(_h)!.Arguments);
        Assert.Contains("-nobigpicture", steam.OpenClient(_h)!.Arguments);
    }

    [Fact] public void A_damaged_list_hides_nothing_else()
    {
        var steam = SignedIn();
        Put("steam/appcache/packageinfo.vdf", Licences(620)[..60]);
        var library = new GameLibrary(Path.Combine(_d.Folder("x"), "lib.json"));
        library.Refresh([steam], _h);
        Assert.Equal("Here Already", Assert.Single(library.Games).Title);
        Assert.Contains(_h.Messages, m => m.Contains("ends early"));
        Put("steam/appcache/packageinfo.vdf", Licences(620)); Put("steam/appcache/appinfo.vdf", One(0x07564429)[..200]);
        library.Refresh([steam], _h); Assert.Single(library.Games);
    }

    [Fact] public void Epic_and_gog_list_owned_games()
    {
        _d.Write("pd/Epic/EpicGamesLauncher/Data/Catalog/catcache.bin", Convert.ToBase64String("""
            [{"id":"it","namespace":"ns","title":"Fox Game","categories":[{"path":"games"},{"path":"applications"}],"releaseInfo":[{"appId":"Fox"}]},
             {"id":"d","namespace":"ns","title":"Fox Hat","mainGameItem":{"id":"it"},"categories":[{"path":"games"}],"releaseInfo":[{"appId":"Hat"}]},
             {"id":"e","namespace":"ue","title":"Rocks","categories":[{"path":"assets"}],"releaseInfo":[{"appId":"Rocks"}]}]
            """u8));
        var fox = Assert.Single(new EpicStore().FindOwnedGames(_h));
        Assert.Equal(("Fox Game", "com.epicgames.launcher://apps/ns%3Ait%3AFox?action=install"), (fox.Title, fox.Launch.Target));

        _d.Write("galaxy/GalaxyClient.exe", "");
        _h.Reg(@"HKLM32\SOFTWARE\GOG.com\GalaxyClient\paths", ("client", _d.Folder("galaxy")));
        using (var db = new SqliteConnection($"Data Source={Path.Combine(_d.Folder("pd/GOG.com/Galaxy/storage"), "galaxy-2.0.db")};Pooling=False"))
        {
            db.Open(); using var c = db.CreateCommand();
            c.CommandText = """
                CREATE TABLE ProductPurchaseDates(gameReleaseKey TEXT); CREATE TABLE GamePieceTypes(id INTEGER, type TEXT); CREATE TABLE GamePieces(releaseKey TEXT, gamePieceTypeId INTEGER, value TEXT);
                INSERT INTO GamePieceTypes VALUES (1,'title'),(2,'dlcs'),(3,'originalImages'),(4,'meta');
                INSERT INTO ProductPurchaseDates VALUES ('gog_1'),('gog_2'),('steam_9');
                INSERT INTO GamePieces VALUES ('gog_1',1,'{"title":"Old Castle"}'),('gog_1',2,'{"dlcs":["gog_2"]}'),('gog_1',3,'{"verticalCover":"https://g/x.webp"}'),('gog_2',1,'{"title":"Old Castle Extra"}'),('steam_9',1,'{"title":"Other"}'),('gog_1',4,'broken');
                """;
            c.ExecuteNonQuery();
        }
        var castle = Assert.Single(new GogStore().FindOwnedGames(_h));
        Assert.Equal(("1", "Old Castle", "goggalaxy://openGameView/1", "https://g/x.webp"), (castle.GameId, castle.Title, castle.Launch.Target, castle.CoverUrl));
    }

    static StoreGame G(string store, InstallState state) => new(store, "1", "Same", new(LaunchKind.Uri, store + "://x")) { State = state };
    [Fact] public void An_installed_copy_is_started_even_when_another_store_was_chosen()
    {
        var g = new Game("same", "Same", [G("steam", InstallState.NotInstalled), G("epic", InstallState.Installed)], new() { PreferredStore = "steam" });
        Assert.Equal("epic", g.Preferred.StoreId);
        g = new Game("same", "Same", [G("steam", InstallState.NotInstalled), G("epic", InstallState.NotInstalled)], new() { PreferredStore = "epic", LaunchArguments = "-x" });
        Assert.Equal(("epic", ""), (g.Preferred.StoreId, g.EffectiveLaunch.Arguments));
    }
}

public class WindowTests
{
    static readonly Box Area = new(10, 70, 1260, 660);
    static WindowFact W(nint id, Box b, bool store = true, bool ours = false, bool owned = false, bool resizable = true, bool max = false, bool min = false) => new(id, ours, store, owned, resizable, max, min, b);

    [Fact] public void A_late_window_is_placed_and_brought_forward_once()
    {
        var a = new WindowArranger([1, 2]);
        var launcher = W(1, new(0, 0, 1280, 800), store: false, ours: true); var tool = W(2, new(0, 0, 300, 300), store: false);
        Assert.Empty(a.Arrange([launcher, tool], Area, true)); Assert.Equal(0, a.Showing);
        var step = Assert.Single(a.Arrange([launcher, W(3, new(0, 0, 1280, 800)), tool], Area, true));
        Assert.Equal((3, Area, true), ((int)step.Id, step.Place, step.Raise)); Assert.Equal(1, a.Showing);
        Assert.Empty(a.Arrange([W(3, Area), launcher, tool], Area, false));
        Assert.Empty(a.Arrange([W(3, Area), launcher, tool], Area, false));
        Assert.True(Assert.Single(a.Arrange([launcher, W(3, Area), tool], Area, true)).Raise); // the launcher's frame was clicked
    }

    [Fact] public void Fixed_windows_and_dialogs_keep_their_size()
    {
        var a = new WindowArranger([]);
        var steps = a.Arrange([W(5, new(0, 0, 400, 200), owned: true), W(4, new(0, 0, 700, 440), resizable: false)], Area, true);
        Assert.Equal([4, 5], steps.Select(s => (int)s.Id)); // the dialog last, so it ends in front
        Assert.Equal(new Box(290, 180, 700, 440), steps[0].Place); Assert.Equal((400, 200), (steps[1].Place!.Value.Width, steps[1].Place!.Value.Height));
        // One that claims to be resizable but is not ends up in the middle.
        a = new([]); a.Arrange([W(6, new(0, 0, 700, 440))], Area, true);
        Assert.Equal(new Box(290, 180, 700, 440), Assert.Single(a.Arrange([W(6, new(10, 70, 700, 440))], Area, false)).Place);
        Assert.Empty(a.Arrange([W(6, new(290, 180, 700, 440))], Area, false));
    }

    [Fact] public void Maximised_windows_are_restored_and_minimised_ones_respected()
    {
        var a = new WindowArranger([7]);
        Assert.True(Assert.Single(a.Arrange([W(7, new(-32000, -32000, 160, 28), min: true)], Area, true)).Restore); // open before, and minimised by us
        a.Arrange([W(7, Area)], Area, false);
        var step = Assert.Single(a.Arrange([W(7, new(0, 0, 1280, 800), max: true)], Area, false)); Assert.Equal((true, Area), (step.Restore, step.Place));
        Assert.Empty(a.Arrange([W(7, new(-32000, -32000, 160, 28), min: true)], Area, true)); Assert.Equal(0, a.Showing);
        var smaller = Area with { Height = 350 };
        a.Arrange([W(7, Area)], Area, false); Assert.Equal(smaller, Assert.Single(a.Arrange([W(7, Area)], smaller, false)).Place); // the keyboard opened
        Assert.Null(Assert.Single(new WindowArranger([]).Arrange([W(9, new(0, 0, 10, 10))], null, true)).Place); // before a game only the order changes
    }

    [Fact] public void Stick_moves_slowly_near_the_middle_and_does_not_jump()
    {
        var p = new StickPointer();
        Assert.Equal((0, 0, 0), p.Move(.1, .1, .1, .016, 1080));
        int slow = 0, fast = 0;
        for (var i = 0; i < 60; i++) slow += p.Move(.3, 0, 0, 1 / 60.0, 1080).X;
        for (var i = 0; i < 60; i++) fast += p.Move(1, 0, 0, 1 / 60.0, 1080).X;
        Assert.InRange(slow, 15, 60); Assert.InRange(fast, 1200, 1600);
        Assert.True(p.Move(0, 1, 0, 1 / 60.0, 1080).Y < 0); // up on the stick is up on the screen
        Assert.InRange(p.Move(1, 0, 0, 30, 1080).X, 1, 160);
        Assert.True(p.Move(0, 0, 1, 1 / 60.0, 1080).Wheel > 0);
    }
}
