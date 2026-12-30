using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Screens;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>A ring that fills up with progress.</summary>
public sealed class Ring(double share, double size) : Control
{
    protected override Size MeasureOverride(Size s) => new(size, size);
    public override void Render(DrawingContext c)
    {
        double w = size / 9, r = (size - w) / 2;
        var middle = new Point(size / 2, size / 2);
        c.DrawEllipse(null, new Pen(Ui.Brush("Edge"), w), middle, r, r);
        if (share <= 0) return;
        var pen = new Pen(Ui.Brush("Signal"), w, lineCap: PenLineCap.Round);
        if (share >= 1) { c.DrawEllipse(null, pen, middle, r, r); return; }
        var end = 2 * Math.PI * share - Math.PI / 2;
        var arc = new StreamGeometry();
        using (var g = arc.Open()) { g.BeginFigure(new(size / 2, size / 2 - r), false); g.ArcTo(new(size / 2 + r * Math.Cos(end), size / 2 + r * Math.Sin(end)), new(r, r), 0, share > .5, SweepDirection.Clockwise); g.EndFigure(false); }
        c.DrawGeometry(null, pen, arc);
    }
}

/// <summary>Play time, last played, achievements and how many people are playing right now.</summary>
public sealed class StatsBar : UserControl
{
    readonly StackPanel _items = Ui.Line(34);
    int _turn;
    public StatsBar() { var g = Ui.Glass(_items, 0); g.Padding = new(24, 12); g.CornerRadius = Sky.Round(22); g.HorizontalAlignment = HorizontalAlignment.Left; Content = g; }

    static Control Item(Control sign, string value, string label)
    {
        sign.VerticalAlignment = VerticalAlignment.Center;
        var v = Ui.Text(value, "strong"); v.FontSize = 21;
        var words = Ui.Stack(0, v, Ui.Text(label, "quiet", "small"));
        return Ui.Line(13, sign, words);
    }
    static Icon Sign(string name) => new(name, 27) { Foreground = Ui.Brush("Signal") };

    public async void Show(LauncherState state, Game g)
    {
        var turn = ++_turn;
        _items.Children.Clear();
        _items.Children.Add(Item(Sign("store"), state.StoreName(g.Preferred.StoreId), LauncherState.State(g) is { Length: > 0 } s ? s : T("Installed")));
        var time = g.Playtime;
        _items.Children.Add(Item(Sign("hourglass"), time.TotalMinutes < 1 ? "0 min" : time.TotalHours < 1 ? $"{time.TotalMinutes:0} min" : $"{time.TotalHours:0} h", T("Time played")));
        _items.Children.Add(Item(Sign("clock"), LauncherState.Day(g, DateTimeOffset.Now), T("Last played")));
        if (g.Achievements is { } a) _items.Children.Add(Item(new Ring((double)a.Unlocked / a.Total, 38), $"{a.Unlocked} / {a.Total}", T("Achievements")));
        await Task.Delay(Motion.Still ? 1 : 450); // do not ask for games that are only being passed
        if (turn != _turn || await state.S.Info.PlayersAsync(g) is not { } players || turn != _turn) return;
        _items.Children.Add(Item(Sign("users"), players.ToString("N0"), T("Playing now")));
    }
}
