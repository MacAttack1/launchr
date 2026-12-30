using System.Text;
namespace Nightglass.Core.Stores;

/// <summary>Minimal reader for Valve's text KeyValues format (.vdf and .acf).</summary>
public sealed class Vdf
{
    readonly Dictionary<string, Vdf> _children = new(StringComparer.OrdinalIgnoreCase);
    public string? Value { get; private init; }
    Vdf() { }
    internal Vdf(string value) => Value = value;
    internal Vdf(IEnumerable<KeyValuePair<string, Vdf>> children) { foreach (var (k, v) in children) _children[k] = v; }
    public IReadOnlyDictionary<string, Vdf> Children => _children;
    public Vdf? this[string name] => _children.GetValueOrDefault(name);
    public string? Text(string name) => this[name]?.Value;
    public Vdf? Path(params string[] names) => names.Aggregate((Vdf?)this, (node, name) => node?[name]);

    public static Vdf Parse(string text)
    {
        var position = 0;
        return ParseObject(text, ref position, 0);
    }

    static Vdf ParseObject(string s, ref int i, int depth)
    {
        if (depth > 64) throw new FormatException("VDF nested too deeply");
        var node = new Vdf();
        while (Next(s, ref i) is { } key)
        {
            if (key.Brace) { if (key.Text == "}") return node; throw new FormatException("Unexpected {"); }
            var value = Next(s, ref i) ?? throw new FormatException($"No value for {key.Text}");
            node._children[key.Text] = value switch
            {
                { Brace: true, Text: "{" } => ParseObject(s, ref i, depth + 1),
                { Brace: true } => throw new FormatException("Unexpected }"),
                _ => new Vdf { Value = value.Text }
            };
        }
        return depth == 0 ? node : throw new FormatException("Missing }");
    }

    static (string Text, bool Brace)? Next(string s, ref int i)
    {
        while (i < s.Length)
        {
            if (char.IsWhiteSpace(s[i]) || s[i] == '\uFEFF') { i++; continue; }
            if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; continue; }
            break;
        }
        if (i >= s.Length) return null;
        if (s[i] is '{' or '}') return (s[i++].ToString(), true);
        var text = new StringBuilder();
        if (s[i] == '"')
        {
            for (i++; i < s.Length && s[i] != '"'; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                    text.Append(s[++i] switch { 'n' => '\n', 't' => '\t', var c => c });
                else text.Append(s[i]);
            }
            i++;
        }
        else while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] is not ('{' or '}' or '"')) text.Append(s[i++]);
        return (text.ToString(), false);
    }
}
