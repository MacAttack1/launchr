using System.Text.Json;
using Microsoft.Data.Sqlite;
using Nightglass.Contracts;
namespace Nightglass.Core.Stores;

static class ReadOnlyDb
{
    public static List<T> Query<T>(string file, string sql, Func<SqliteDataReader, T> map)
    {
        var options = new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
        using var db = new SqliteConnection(options.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(map(reader));
        return rows;
    }
    public static string? Text(this SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
}

public sealed class AmazonStore : IStoreProvider
{
    public string Id => "amazon";
    public string DisplayName => "Amazon Games";
    static string Root(IStoreHost h) => Path.Combine(h.LocalAppData, "Amazon Games");
    static string Database(IStoreHost h) => Path.Combine(Root(h), "Data", "Games", "Sql", "GameInstallInfo.sqlite");

    public bool IsPresent(IStoreHost host) => Directory.Exists(Root(host));
    public LaunchSpec? OpenClient(IStoreHost host) => StoreHelpers.Client(Path.Combine(Root(host), "App", "Amazon Games.exe"), root: Root(host));

    public IEnumerable<StoreGame> FindInstalledGames(IStoreHost host)
    {
        if (!File.Exists(Database(host))) return [];
        var rows = host.Try("Amazon Games database", () => ReadOnlyDb.Query(Database(host),
            "SELECT Id, ProductTitle, InstallDirectory FROM DbSet WHERE Installed = 1",
            r => (Id: r.GetString(0), Title: r.Text(1), Path: r.Text(2)))) ?? [];
        return rows.Where(r => r.Title is not null && Directory.Exists(r.Path)).Select(r =>
        {
            var store = new LaunchSpec(LaunchKind.Uri, $"amazon-games://play/{r.Id}", ProcessRoot: r.Path);
            var direct = host.Try("Amazon start file of " + r.Title, () => Direct(r.Path!));
            return new StoreGame(Id, r.Id, r.Title!, direct ?? store) { InstallDirectory = r.Path, StoreLaunch = direct is null ? null : store };
        });
    }

    /// <summary>fuel.json beside an Amazon game says which program starts it. Games that ask Amazon for a licence keep the store's way.</summary>
    static LaunchSpec? Direct(string path)
    {
        var file = Path.Combine(path, "fuel.json");
        if (!File.Exists(file)) return null;
        using var json = JsonDocument.Parse(File.ReadAllText(file), new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (!json.RootElement.TryGetProperty("Main", out var main) || !main.TryGetProperty("Command", out var command)) return null;
        if (main.TryGetProperty("ClientId", out var client) && client.GetString() is { Length: > 0 } || main.TryGetProperty("AuthScopes", out var scopes) && scopes.GetArrayLength() > 0) return null;
        var exe = StoreHelpers.Inside(path, command.GetString());
        if (exe is null || !File.Exists(exe)) return null;
        var arguments = main.TryGetProperty("Args", out var args) && args.ValueKind == JsonValueKind.Array ? string.Join(' ', args.EnumerateArray().Select(a => StoreHelpers.Quote(a.GetString() ?? ""))) : "";
        var folder = main.TryGetProperty("WorkingSubdirOverride", out var sub) && sub.GetString() is { Length: > 0 } s ? StoreHelpers.Inside(path, s) : null;
        return new(LaunchKind.Executable, exe, arguments, folder ?? path, path);
    }
}

public sealed class ItchStore : IStoreProvider
{
    public string Id => "itch";
    public string DisplayName => "itch.io";
    static string Database(IStoreHost h) => Path.Combine(h.RoamingAppData, "itch", "db", "butler.db");

    static string Program(IStoreHost h) => Path.Combine(h.LocalAppData, "itch", "itch-setup.exe");

    public bool IsPresent(IStoreHost host) => File.Exists(Database(host)) || File.Exists(Program(host));
    public LaunchSpec? OpenClient(IStoreHost host) => StoreHelpers.Client(Program(host), "--prefer-launch --appname itch") ?? (IsPresent(host) ? new(LaunchKind.Uri, "itch://library") : null);

    public IEnumerable<StoreGame> FindInstalledGames(IStoreHost host)
    {
        if (!File.Exists(Database(host))) return [];
        var rows = host.Try("itch database", () => ReadOnlyDb.Query(Database(host),
            """
            SELECT c.id, g.title, g.short_text, g.cover_url, l.path, c.install_folder_name, c.seconds_run, c.last_touched_at
            FROM caves c JOIN games g ON g.id = c.game_id LEFT JOIN install_locations l ON l.id = c.install_location_id
            """,
            r => (Id: r.GetString(0), Title: r.Text(1), About: r.Text(2), Cover: r.Text(3), Root: r.Text(4), Folder: r.Text(5),
                  Seconds: r.IsDBNull(6) ? 0 : r.GetInt64(6), Last: r.Text(7)))) ?? [];
        var programs = Programs(host);
        return rows.Where(r => r.Title is not null).Select(r =>
        {
            var path = r.Root is not null && r.Folder is not null ? Path.Combine(r.Root, r.Folder) : null;
            var store = new LaunchSpec(LaunchKind.Uri, $"itch://caves/{r.Id}/launch", ProcessRoot: path);
            var direct = path is null ? null : programs.GetValueOrDefault(r.Id) is { } program && StoreHelpers.Inside(path, program) is { } exe && File.Exists(exe) ? new LaunchSpec(LaunchKind.Executable, exe, "", Path.GetDirectoryName(exe), path) : null;
            return new StoreGame(Id, r.Id, r.Title!, direct ?? store)
            {
                StoreLaunch = direct is null ? null : store,
                InstallDirectory = path, Description = r.About, CoverUrl = r.Cover, Playtime = TimeSpan.FromSeconds(r.Seconds),
                LastPlayed = DateTimeOffset.TryParse(r.Last, System.Globalization.CultureInfo.InvariantCulture, out var t) ? t : null
            };
        });
    }

    /// <summary>What the itch app found to start in each game. Only used when there is exactly one Windows program, so that nothing is guessed.</summary>
    static Dictionary<string, string> Programs(IStoreHost host)
    {
        var found = new Dictionary<string, string>();
        var rows = host.Try("itch start entries", () =>
        {
            var columns = ReadOnlyDb.Query(Database(host), "SELECT name FROM pragma_table_info('caves')", r => r.GetString(0));
            return columns.Contains("verdict") ? ReadOnlyDb.Query(Database(host), "SELECT id, verdict FROM caves", r => (Id: r.GetString(0), Json: r.Text(1))) : [];
        }) ?? [];
        foreach (var (id, text) in rows.Where(r => r.Json is { Length: > 2 }))
            host.Try("itch start entry " + id, () =>
            {
                using var json = JsonDocument.Parse(text!);
                if (!json.RootElement.TryGetProperty("candidates", out var all) || all.ValueKind != JsonValueKind.Array) return id;
                var programs = all.EnumerateArray().Where(c => c.TryGetProperty("flavor", out var f) && f.GetString() == "windows").Select(c => c.GetProperty("path").GetString()).ToList();
                if (programs is [{ Length: > 0 } one]) found[id] = one;
                return id;
            });
        return found;
    }
}
