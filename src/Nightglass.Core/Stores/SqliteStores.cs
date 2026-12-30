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
            new StoreGame(Id, r.Id, r.Title!, new(LaunchKind.Uri, $"amazon-games://play/{r.Id}", ProcessRoot: r.Path)) { InstallDirectory = r.Path });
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
        return rows.Where(r => r.Title is not null).Select(r =>
        {
            var path = r.Root is not null && r.Folder is not null ? Path.Combine(r.Root, r.Folder) : null;
            return new StoreGame(Id, r.Id, r.Title!, new(LaunchKind.Uri, $"itch://caves/{r.Id}/launch", ProcessRoot: path))
            {
                InstallDirectory = path, Description = r.About, CoverUrl = r.Cover, Playtime = TimeSpan.FromSeconds(r.Seconds),
                LastPlayed = DateTimeOffset.TryParse(r.Last, System.Globalization.CultureInfo.InvariantCulture, out var t) ? t : null
            };
        });
    }
}
