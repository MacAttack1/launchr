using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
namespace Nightglass.Launcher.UI.Controls;

public sealed class ConfirmDialog : Screen
{
    public override bool IsDialog => true;
    public ConfirmDialog(string title, string text, params (string Label, Action? Do, bool Danger)[] choices)
    {
        var buttons = Ui.Stack(8);
        foreach (var (label, action, danger) in choices)
            buttons.Children.Add(Ui.Button(label, () => { Host.Pop(); action?.Invoke(); }, danger ? ["solid", "danger"] : ["solid"]));
        Content = Ui.Stack(16, Ui.Text(title, "heading"), Ui.Paragraph(text, 560), buttons);
        MinWidth = 480; MaxWidth = 640;
    }
}

public sealed class PickerDialog : Screen
{
    public override bool IsDialog => true;
    public PickerDialog(string title, IEnumerable<(string Label, bool Current, Action Do)> options)
    {
        var list = Ui.Stack(4);
        Button? current = null;
        foreach (var (label, isCurrent, action) in options)
        {
            var b = Ui.Button(Ui.Split(Ui.Text(label), (Control)(isCurrent ? new Icon("check") : new Panel())), () => { Host.Pop(); action(); });
            list.Children.Add(b);
            if (isCurrent) current = b;
        }
        Content = Ui.Stack(16, Ui.Text(title, "heading"), new ScrollViewer { Content = list, MaxHeight = 520 });
        Width = 520;
        AttachedToVisualTree += (_, _) => current?.Focus(NavigationMethod.Directional);
    }
}

/// <summary>On-screen keyboard. A physical keyboard types into it as well.</summary>
public sealed class TextDialog : Screen
{
    public override bool IsDialog => true;
    public override IReadOnlyList<(string, string)> Hints => [("A", T("Type")), ("X", T("Delete")), ("Y", T("Space")), ("B", T("Cancel"))];
    static readonly string[] Letters = ["1234567890", "qwertyuiop", "asdfghjkl'", "zxcvbnm,.-"];
    static readonly string[] Symbols = ["1234567890", "!@#$%^&*()", "_+=/\\|:;\"?", "<>[]{}~`€£"];
    readonly TextBlock _shown = new() { FontSize = 26, VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel _keys = new();
    readonly bool _secret;
    readonly Action<string> _done;
    readonly Action<string>? _changed;
    string _text;
    bool _upper, _symbols, _reveal;

    public TextDialog(string title, string initial, Action<string> done, bool secret = false, string? doneLabel = null, Action<string>? changed = null)
    {
        (_text, _done, _secret, _changed) = (initial, done, secret, changed);
        var bottom = Ui.Line(6,
            Ui.Button(T("Shift"), () => { _upper = !_upper; BuildKeys(); }, "key"), Ui.Button(T("Symbols"), () => { _symbols = !_symbols; BuildKeys(); }, "key"),
            Ui.Button(T("Space"), () => Type(" "), "key"), Ui.Button(T("Delete"), Delete, "key"),
            secret ? Ui.Button(T("Show"), () => { _reveal = !_reveal; Update(); }, "key") : null, Ui.Button(doneLabel ?? T("Done"), Finish, "key"));
        foreach (var b in bottom.Children) b.MinWidth = 104;
        Content = Ui.Stack(14, Ui.Text(title, "heading"), new Border { Background = Ui.Brush("Raised"), CornerRadius = Sky.Round(14), Padding = new(18, 0), Height = 60, Child = _shown }, _keys, bottom, Ui.Line(26, [.. Hints.Select(h => Ui.Hint(h.Item1, h.Item2))]));
        BuildKeys(); Update();
    }

    void BuildKeys()
    {
        _keys.Children.Clear();
        foreach (var row in _symbols ? Symbols : Letters)
        {
            var line = Ui.Line(0);
            foreach (var c in row) { var s = (_upper ? char.ToUpperInvariant(c) : c).ToString(); var k = Ui.Button(s, () => Type(s), "key"); k.Width = 62; line.Children.Add(k); }
            _keys.Children.Add(line);
        }
    }
    void Type(string s) { if (_text.Length < 200) _text += s; Update(); _changed?.Invoke(_text); }
    void Delete() { if (_text.Length > 0) _text = _text[..^1]; Update(); _changed?.Invoke(_text); }
    void Update() => _shown.Text = (_secret && !_reveal ? new string('•', _text.Length) : _text) + "▏";
    void Finish() { Host.Pop(); _done(_text); }

    public override bool OnNav(Nav nav)
    {
        if (nav == Nav.Details) { Delete(); return true; }
        if (nav == Nav.Favorite) { Type(" "); return true; }
        if (nav == Nav.Menu) { Finish(); return true; }
        return false;
    }
    /// <summary>Returns true when the key was text entry and not navigation.</summary>
    public bool OnPhysicalKey(Key key, string? symbol)
    {
        if (key == Key.Back) { Delete(); return true; }
        if (key == Key.Enter) { Finish(); return true; }
        if (string.IsNullOrEmpty(symbol) || char.IsControl(symbol[0])) return false;
        Type(symbol);
        return true;
    }
}
