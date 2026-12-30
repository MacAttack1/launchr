using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>The first of the pages that slide: a list of games at the left, and at the right what is known about the chosen one.</summary>
public sealed class BladesHome : HomePage
{
    readonly StackPanel _list = Ui.Stack(6);
    readonly Panel _picture = new() { Height = 300 };
    readonly TextBlock _title = Ui.Text("", "heading"), _line = Ui.Paragraph("", 420), _state = Ui.Text("", "quiet");
    readonly ProgressPanel _progress;
    readonly ScrollViewer _scroll;
    string? _key;

    public BladesHome(LauncherState state, Action selected) : base(state, selected)
    {
        _progress = new(state, _state); _progress.MaxWidth = 430;
        _title.FontSize = 30; _line.MaxLines = 4; _line.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
        var side = Ui.Glass(Ui.Stack(14, _picture, _title, new Panel { Children = { _state, _progress } }, _line), 22); side.VerticalAlignment = VerticalAlignment.Top; side.Width = 480;
        _scroll = new ScrollViewer { Content = _list };
        _list.Margin = new(0, 0, 0, 30);
        var g = new Grid { ColumnDefinitions = new("*,480"), ColumnSpacing = 28, Margin = new(34, 4, 34, 0) };
        Grid.SetColumn(side, 1);
        g.Children.AddRange([_scroll, side]);
        Content = g;
        Rebuild();
    }

    public override void Rebuild()
    {
        var had = _list.IsKeyboardFocusWithin;
        var at = _list.Children.ToList().FindIndex(c => c.IsFocused);
        _list.Children.Clear();
        var games = Games(12);
        foreach (var g in games)
        {
            var name = Ui.Text(g.Title); name.VerticalAlignment = VerticalAlignment.Center; name.MaxWidth = 330;
            var b = Ui.Button(Ui.Line(14, new Cover(g, State.Art, 38, 38, grey: !g.Installed) { CornerRadius = Sky.Round(7) }, name), () => Play(g), "solid");
            b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new(12, 6); b.CornerRadius = new(27); b.Tag = g;
            b.GotFocus += (_, _) => { Describe(g); Choose(g); };
            _list.Children.Add(b);
        }
        void Other(string icon, string name, Action go) { var b = Ui.Button(Ui.IconText(icon, name), go, "solid"); b.HorizontalContentAlignment = HorizontalAlignment.Left; b.CornerRadius = new(27); b.GotFocus += (_, _) => Choose(null); _list.Children.Add(b); }
        if (games.Count == 0) Other("store", T("Choose your stores"), () => Go(Frame.Stores)); else Other("library-big", T("All games"), () => Go(Frame.Library));
        Other("power", T("Power and Desktop Mode"), () => Host.Push(new PowerDialog(State, desktop: true)));
        if (games.FirstOrDefault(g => g.Key == _key) is { } same) Describe(same); else if (games.Count > 0) Describe(games[0]); else { _title.Text = T("Your games will appear here"); _state.Text = ""; _line.Text = T("Add the stores you use, sign in once, and everything you install shows up in one library."); }
        if (had && IsShown) Dispatcher.UIThread.Post(() => (_list.Children.FirstOrDefault(c => (c.Tag as Game)?.Key == _key && _key is not null) ?? _list.Children[Math.Clamp(at, 0, _list.Children.Count - 1)]).Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
    }
    void Describe(Game g)
    {
        if (_key != g.Key || _picture.Children.Count == 0) { _picture.Children.Clear(); _picture.Children.Add(new Cover(g, State.Art, 436, 300, grey: !g.Installed) { CornerRadius = Sky.Round(14) }); }
        _key = g.Key; Note(g);
        foreach (var c in _list.Children) c.Classes.Set("chosen", ReferenceEquals(c.Tag, g));
        _title.Text = g.Title; _state.Text = Say(g); _line.Text = g.Description ?? ""; _progress.Show(g);
    }
    public override void Rise() { _list.Children[0].Focus(NavigationMethod.Directional); _scroll.Offset = default; }
}
