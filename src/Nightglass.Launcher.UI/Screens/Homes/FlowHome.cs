using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>Covers stand on both sides of a road like signs. The chosen one has turned to the viewer.</summary>
public sealed class FlowHome : HomePage
{
    readonly TextBlock _title = Ui.Text("", "heading"), _line = Ui.Text("", "quiet");
    readonly StatsBar _stats = new();
    readonly ProgressPanel _progress;
    readonly Panel _body = new();
    readonly Grid _page = new() { RowDefinitions = new("*,Auto") };
    readonly Wheel _wheel;
    double Tall => Math.Clamp(Bounds.Height - 262, 220, 460);
    double Wide => Tall * (Sky.Current.Theme.Tiles == Core.Themes.TileShape.Square ? 1 : .667);

    public FlowHome(LauncherState state, Action selected) : base(state, selected)
    {
        _progress = new(state, _stats);
        _wheel = new(d =>
        {
            var (side, far) = (Math.Sign(d), Math.Abs(d));
            var scale = d == 0 ? 1 : Math.Pow(.86, far) * .9;
            var middle = _wheelWidth / 2 + side * (Wide * .86 + (far - 1) * Wide * .47);
            return (middle - Wide * scale / 2 * (d == 0 ? 1 : .72), 14, scale, far > 5 ? 0 : 1 - Math.Max(0, far - 2) * .22);
        }, d => d == 0 ? (0, 1) : (Math.Sign(d) * 9, .72));
        _wheel.Chose += _ => Told();
        _title.HorizontalAlignment = _line.HorizontalAlignment = _stats.HorizontalAlignment = _progress.HorizontalAlignment = HorizontalAlignment.Center;
        _title.TextAlignment = TextAlignment.Center; _title.MaxWidth = 900; _title.MaxLines = 1; _title.TextWrapping = TextWrapping.NoWrap; _line.MaxWidth = 860;
        var words = Ui.Stack(8, _title, _line, new Panel { Margin = new(0, 6, 0, 0), MinHeight = 78, Children = { _stats, _progress } }); words.Margin = new(40, 0, 40, 6);
        Grid.SetRow(words, 1); _page.Children.AddRange([_wheel, words]);
        Content = _body;
        SizeChanged += (_, _) => Lay();
        Rebuild();
    }
    double _wheelWidth = 1280, _built;
    void Lay() { _wheelWidth = Bounds.Width; if (Math.Abs(_built - Tall) > 1) Rebuild(); else _wheel.Arrange(); }

    public override void Rebuild()
    {
        var had = _wheel.IsKeyboardFocusWithin; var key = Current?.Key; _built = Tall;
        var games = Games(40);
        _body.Children.Clear();
        if (games.Count == 0) { Note(null); _wheel.Fill([], 0); _body.Children.Add(Empty()); return; }
        _body.Children.Add(_page);
        _wheel.Fill(games.Select(g =>
        {
            var lamp = Sky.Current.Lamp;
            var rim = new Border { BorderBrush = Ui.Brush("Signal"), BorderThickness = new(3), CornerRadius = Sky.Round(18), Margin = new(-7), BoxShadow = new(new BoxShadow { Blur = 44, Spread = 3, Color = Color.FromArgb(0xB0, lamp.R, lamp.G, lamp.B) }) }; rim.Classes.Add("rim");
            var b = Ui.Button(new Panel { Width = Wide, Height = Tall, Children = { rim, new Cover(g, State.Art, Wide, Tall, grey: !g.Installed) { CornerRadius = Sky.Round(12) } } }, () => Play(g), "bare");
            b.Tag = g; Avalonia.Automation.AutomationProperties.SetName(b, g.Installed ? g.Title : $"{g.Title}, {Say(g)}");
            return b;
        }), Math.Max(0, games.FindIndex(g => g.Key == key)));
        Describe(); Note(_wheel.Item?.Tag as Game);
        if (had && IsShown) Dispatcher.UIThread.Post(_wheel.Take, DispatcherPriority.Loaded);
    }
    void Told() { Choose(_wheel.Item?.Tag as Game); Describe(); }
    void Describe()
    {
        if (_wheel.Item?.Tag is not Game g) return;
        _title.Text = g.Title; _line.Text = g.Description ?? ""; _line.IsVisible = _line.Text.Length > 0;
        _stats.Show(State, g); _progress.Show(g);
    }
    public override void Rise() => _wheel.Choose(0);
    public override bool OnNav(Nav nav)
    {
        if (nav is Nav.Left or Nav.Right && _wheel.Count > 0) { _wheel.Step(nav == Nav.Right ? 1 : -1); return true; }
        return base.OnNav(nav);
    }
}
