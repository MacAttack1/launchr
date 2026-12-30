using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>The picture has most of the screen. At its foot the last game as a large tile, the others small, and wide tiles for the other pages.</summary>
public sealed class MosaicHome : HomePage
{
    readonly TextBlock _title = Ui.Text("", "heading"), _line = Ui.Text("", "quiet");
    readonly StatsBar _stats = new();
    readonly ProgressPanel _progress;
    readonly Panel _body = new();
    StackPanel _tiles = new();
    Glide _strip = new(horizontal: true);

    public MosaicHome(LauncherState state, Action selected) : base(state, selected)
    {
        _progress = new(state, _stats);
        _title.MaxWidth = 760; _title.MaxLines = 2; _title.HorizontalAlignment = HorizontalAlignment.Left; _line.MaxWidth = 760; _line.HorizontalAlignment = HorizontalAlignment.Left; _line.Foreground = Ui.Brush("Canvas");
        Content = _body;
        Rebuild();
    }

    Button Framed(Control picture, double w, double h, Action go, string name)
    {
        var rim = new Border { BorderBrush = Ui.Brush("Signal"), BorderThickness = new(4), CornerRadius = Sky.Round(18), Margin = new(-7) }; rim.Classes.Add("rim");
        var b = Ui.Button(new Panel { Width = w, Height = h, Children = { picture, rim } }, go, "bare");
        b.VerticalAlignment = VerticalAlignment.Bottom;
        Avalonia.Automation.AutomationProperties.SetName(b, name);
        return b;
    }

    public override void Rebuild()
    {
        var focused = SpatialFocus.Targets(this).FirstOrDefault(b => b.IsFocused)?.Tag;
        var games = Games();
        foreach (var c in new Control[] { _title, _line, _stats, _progress }) (c.Parent as Panel)?.Children.Remove(c);
        _body.Children.Clear();
        if (games.Count == 0) { Note(null); _tiles = new(); _body.Children.Add(Empty()); return; }
        _tiles = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new(60, 10, 60, 12) };
        foreach (var g in games)
        {
            var size = _tiles.Children.Count == 0 ? 236.0 : 150;
            var b = Framed(new Cover(g, State.Art, size, size, grey: !g.Installed) { CornerRadius = Sky.Round(12) }, size, size, () => Play(g), g.Installed ? g.Title : $"{g.Title}, {Say(g)}");
            b.Tag = g;
            b.GotFocus += (_, _) => { Describe(g); Choose(g); Dispatcher.UIThread.Post(() => _strip.To(b.Bounds.X - 300), DispatcherPriority.Loaded); };
            _tiles.Children.Add(b);
        }
        _strip = new(horizontal: true) { View = { Content = _tiles } };
        var wide = Ui.Line(14); wide.Margin = new(60, 4, 60, 6);
        foreach (var (icon, name, page) in Pages.Where(p => p.Page != Frame.Settings))
        {
            var words = Ui.Stack(1, Ui.Text(name(), "strong"), Ui.Text(PageDetail(page), "quiet", "small")); words.VerticalAlignment = VerticalAlignment.Center; words.MaxWidth = 170;
            words.Children[1].IsVisible = PageDetail(page).Length > 0;
            var b = Framed(new Border { Background = Ui.Brush("Raised"), CornerRadius = Sky.Round(12), Padding = new(18, 0), Child = Ui.Line(14, new Icon(icon, 30), words) }, 279, 84, () => Go(page), name());
            b.Tag = page; b.GotFocus += (_, _) => Choose(null);
            wide.Children.Add(b);
        }
        var head = Ui.Stack(8, _title, _line, new Panel { Margin = new(0, 8, 0, 0), Children = { _stats, _progress } }); head.Margin = new(60, 0, 0, 16); head.VerticalAlignment = VerticalAlignment.Bottom;
        var grid = new Grid { RowDefinitions = new("*,Auto,Auto") };
        Grid.SetRow(_strip.View, 1); Grid.SetRow(wide, 2);
        grid.Children.AddRange([head, _strip.View, wide]);
        _body.Children.Add(grid);
        var back = SpatialFocus.Targets(grid).Concat(_tiles.Children.OfType<Button>()).FirstOrDefault(b => focused is Game f ? (b.Tag as Game)?.Key == f.Key : focused is int p && b.Tag is int q && p == q);
        Describe((back?.Tag as Game) ?? games[0]); Note((back?.Tag as Game) ?? (back is null ? games[0] : null));
        if (back is not null && IsShown) Dispatcher.UIThread.Post(() => back.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
    }

    void Describe(Game g)
    {
        foreach (var c in _tiles.Children) c.Classes.Set("chosen", (c.Tag as Game)?.Key == g.Key);
        _title.Text = g.Title; _line.Text = g.Description ?? ""; _line.IsVisible = _line.Text.Length > 0;
        _stats.Show(State, g); _progress.Show(g);
    }
    public override void Rise() => _tiles.Children.FirstOrDefault()?.Focus(NavigationMethod.Directional);
}
