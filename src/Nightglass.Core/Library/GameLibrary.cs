using System.Globalization;
using System.Text;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Core.Library;

/// <summary>What the user chose or did for one game. Kept even if the game is uninstalled.</summary>
public sealed class GameRecord
{
    public bool Favorite { get; set; }
    public bool Hidden { get; set; }
    public string LaunchArguments { get; set; } = "";
    /// <summary>Start through the store's own program although LAUNCHR could start the game directly.</summary>
    public bool ThroughStore { get; set; }
    public string? PreferredStore { get; set; }
    public string? CoverOverride { get; set; }
    public string? PerformanceProfile { get; set; }
    public List<string> Collections { get; set; } = [];
    public double TrackedSeconds { get; set; }
    public DateTimeOffset? LastPlayed { get; set; }
    /// <summary>How often it was played through LAUNCHR.</summary>
    public int Sessions { get; set; }
}

public sealed class ManualGame
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Executable { get; set; } = "";
    public string Arguments { get; set; } = "";
}

public sealed class LibraryFile
{
    public Dictionary<string, GameRecord> Records { get; set; } = [];
    public List<ManualGame> ManualGames { get; set; } = [];
}

/// <summary>One entry in the unified library, with every store that can start it.</summary>
public sealed record Game(string Key, string Title, IReadOnlyList<StoreGame> Sources, GameRecord Record)
{
    /// <summary>The chosen store, unless only another one has the game on this PC.</summary>
    public StoreGame Preferred => Ordered.FirstOrDefault(s => s.StoreId == Record.PreferredStore && (s.Playable || !Installed)) ?? Ordered.First();
    IEnumerable<StoreGame> Ordered => Sources.OrderBy(s => s.Playable ? 0 : s.State == InstallState.Downloading ? 1 : 2);
    /// <summary>True when it can be played now, so a game that is still on its way does not count.</summary>
    public bool Installed => Sources.Any(s => s.Playable);
    T? First<T>(Func<StoreGame, T?> pick) => Sources.Select(pick).FirstOrDefault(v => v is not null);
    public string? CoverPath => Record.CoverOverride ?? First(s => s.CoverPath);
    public string? BackgroundPath => First(s => s.BackgroundPath);
    public string? CoverUrl => First(s => s.CoverUrl);
    public string? BackgroundUrl => First(s => s.BackgroundUrl);
    public AchievementCount? Achievements => First(s => s.Achievements);
    /// <summary>The number that Steam's public pages know this game by, when Steam is one of its stores.</summary>
    public string? SteamId => Sources.FirstOrDefault(s => s.StoreId == "steam")?.GameId;
    public string? Description => First(s => s.Description);
    public DateTimeOffset? LastPlayed => Sources.Select(s => s.LastPlayed).Append(Record.LastPlayed).Max();
    /// <summary>Store totals already include sessions LAUNCHR tracked, so the larger number is used, never the sum.</summary>
    public TimeSpan Playtime
    {
        get
        {
            var store = Sources.Sum(s => s.Playtime?.TotalSeconds ?? 0);
            return TimeSpan.FromSeconds(Math.Max(store, Record.TrackedSeconds));
        }
    }

    /// <summary>The launch command with the user's own arguments, where the launch method can carry them.</summary>
    public LaunchSpec EffectiveLaunch
    {
        get
        {
            var launch = Record.ThroughStore && Preferred.StoreLaunch is { } other ? other : Preferred.Launch;
            var extra = Record.LaunchArguments.Trim();
            if (extra.Length == 0 || !Installed) return launch;
            return AcceptsArguments ? launch with { Arguments = $"{launch.Arguments} {extra}".Trim() } : launch;
        }
    }
    /// <summary>False when a store's link cannot carry arguments; the launcher then says so instead of ignoring them.</summary>
    public bool AcceptsArguments => Preferred.StoreId is "steam" or "manual" ||
        Preferred is { StoreId: "gog" or "epic" or "amazon" or "itch", Launch.Kind: LaunchKind.Executable } && !(Record.ThroughStore && Preferred.StoreLaunch is not null);
}

public sealed class GameLibrary
{
    readonly string _path;
    readonly LibraryFile _file;
    readonly Lock _gate = new();
    IReadOnlyList<StoreGame> _found = [];

    public GameLibrary(string path) { _path = path; _file = JsonStore.Load(path, () => new LibraryFile()); }

    public IReadOnlyList<Game> Games { get; private set; } = [];

    /// <returns>True when something is different from the last look.</returns>
    public bool Refresh(IEnumerable<IStoreProvider> providers, IStoreHost host)
    {
        // Stores are independent: they are scanned in parallel and one failing does not affect the others.
        var found = providers.AsParallel().AsOrdered().SelectMany(p =>
        {
            List<StoreGame> List(Func<IStoreHost, IEnumerable<StoreGame>> find) { try { return [.. find(host)]; } catch (Exception e) { host.Log($"{p.DisplayName} scan failed: {e.Message}"); return []; } }
            var here = List(p.FindInstalledGames);
            var ids = here.Select(g => g.GameId).ToHashSet();
            return here.Concat(List(p.FindOwnedGames).Where(g => !ids.Contains(g.GameId)));
        }).ToList();
        if (Games.Count > 0 && found.SequenceEqual(_found)) return false;
        _found = found;
        Rebuild();
        return true;
    }

    void Rebuild()
    {
        lock (_gate)
        {
            var manual = _file.ManualGames.Select(m => new StoreGame("manual", m.Id, m.Title,
                new(LaunchKind.Executable, m.Executable, m.Arguments, Path.GetDirectoryName(m.Executable))));
            Games = _found.Concat(manual).GroupBy(g => TitleKey(g.Title))
                .Select(g => new Game(g.Key, g.First().Title, [.. g], Record(g.Key)))
                .OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }

    GameRecord Record(string key) => _file.Records.TryGetValue(key, out var r) ? r : _file.Records[key] = new();

    public void Update(string key, Action<GameRecord> change)
    {
        lock (_gate) { change(Record(key)); Save(); }
    }

    public void RecordSession(string key, double seconds, DateTimeOffset endedAt) =>
        Update(key, r => { r.TrackedSeconds += Math.Max(0, seconds); r.LastPlayed = endedAt; if (seconds > 0) r.Sessions++; });

    public void AddManual(string title, string executable, string arguments = "")
    {
        lock (_gate)
        {
            _file.ManualGames.Add(new() { Id = Guid.NewGuid().ToString("N"), Title = title, Executable = executable, Arguments = arguments });
            Save();
        }
        Rebuild();
    }

    public void RemoveManual(string id) { lock (_gate) { _file.ManualGames.RemoveAll(m => m.Id == id); Save(); } Rebuild(); }

    void Save()
    {
        // Records that hold nothing are not worth a line in the file.
        var keep = _file.Records.Where(r => r.Value is { Favorite: true } or { Hidden: true } or { TrackedSeconds: > 0 } or { LastPlayed: not null }
            || r.Value.LaunchArguments != "" || r.Value.PreferredStore is not null || r.Value.CoverOverride is not null
            || r.Value.PerformanceProfile is not null || r.Value.ThroughStore || r.Value.Collections.Count > 0).ToDictionary();
        JsonStore.Save(_path, new LibraryFile { Records = keep, ManualGames = _file.ManualGames });
    }

    /// <summary>
    /// Key for matching one game across stores. Ignores case, accents, punctuation and trademark signs,
    /// but keeps edition words: a remaster and its original are different games.
    /// </summary>
    public static string TitleKey(string title)
    {
        title = title.Replace("™", "").Replace("®", "").Replace("©", "").Replace("&", " and ");
        var result = new StringBuilder();
        foreach (var c in title.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c)) result.Append(char.ToLowerInvariant(c));
            else if (CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark || c is '\'' or '’') { }
            else if (result.Length > 0 && result[^1] != ' ') result.Append(' ');
        }
        var key = result.ToString().Trim();
        return key.Length > 0 ? key : title.Trim();
    }
}
