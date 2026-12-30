using System.Globalization;
namespace Nightglass.Launcher.UI.Text;

/// <summary>
/// Interface languages. The English text is the key, and Text/translations.tsv holds the others.
/// A test checks that every text used in the code is translated into every language.
/// </summary>
public static class L
{
    /// <param name="Steam">What Steam calls this language.</param>
    public sealed record Language(string Code, string Name, string Culture, string Steam);
    public static readonly IReadOnlyList<Language> All = [new("en", "English", "en-US", "english"), new("es", "Español", "es-ES", "spanish"), new("fr", "Français", "fr-FR", "french"), new("de", "Deutsch", "de-DE", "german"), new("pt", "Português (Brasil)", "pt-BR", "brazilian")];
    static readonly CultureInfo Windows = CultureInfo.CurrentCulture;
    static readonly CultureInfo WindowsText = CultureInfo.CurrentUICulture;
    static readonly Lazy<Dictionary<string, string[]>> Table = new(Read);
    static int _column = -1;

    public static Language Current { get; private set; } = All[0];

    /// <summary>Null follows Windows, and languages without a translation fall back to English.</summary>
    public static void Use(string? code)
    {
        var chosen = All.FirstOrDefault(l => l.Code == code) ?? All.FirstOrDefault(l => l.Code == WindowsText.TwoLetterISOLanguageName) ?? All[0];
        Current = chosen;
        _column = All.ToList().IndexOf(chosen) - 1;
        // Keep the region's own date and time format when the language matches it.
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = Windows.TwoLetterISOLanguageName == chosen.Code ? Windows : new CultureInfo(chosen.Culture);
    }

    public static string T(string english, params object?[] values)
    {
        var text = _column >= 0 && Table.Value.TryGetValue(english, out var row) && row[_column].Length > 0 ? row[_column] : english;
        return values.Length == 0 ? text : string.Format(CultureInfo.CurrentCulture, text, values);
    }

    public static IReadOnlyDictionary<string, string[]> Translations => Table.Value;

    static Dictionary<string, string[]> Read()
    {
        using var reader = new StreamReader(typeof(L).Assembly.GetManifestResourceStream("translations.tsv")!);
        var table = new Dictionary<string, string[]>();
        while (reader.ReadLine() is { } line)
            if (line.Split('\t') is { Length: 5 } p) table[p[0].Replace("\\n", "\n")] = p[1..];
        return table;
    }
}
