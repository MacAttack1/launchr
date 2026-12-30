namespace Nightglass.Core.Library;

public static class GameSearch
{
    /// <summary>Every typed word must start a word in the title. Whole-title prefixes come first.</summary>
    public static IEnumerable<Game> Find(IEnumerable<Game> games, string text)
    {
        var query = text.Trim().Length == 0 ? "" : GameLibrary.TitleKey(text);
        if (query.Length == 0) return games;
        var words = query.Split(' ');
        return games.Where(g => { var t = g.Key.Split(' '); return words.All(w => t.Any(x => x.StartsWith(w, StringComparison.Ordinal))); })
            .OrderByDescending(g => g.Key.StartsWith(query, StringComparison.Ordinal));
    }
}
