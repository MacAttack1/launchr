using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>A table of high scores, in which the hours played are the score. Beside it the screen of the cabinet shows the game in large pixels.</summary>
public sealed class ScoresHome : HomePage
{
    const double Row = 50;
    readonly Wheel _wheel;
    readonly Panel _body = new();
    readonly Grid _page = new() { ColumnDefinitions = new("11*,10*"), ColumnSpacing = 44, Margin = new(56, 6, 60, 8) };
    readonly Image _picture = new() { Stretch = Stretch.UniformToFill };
    readonly TextBlock _title = Ui.Text("", "heading"), _state = Ui.Text("", "quiet"), _press = Ui.Text("", "strong");
    readonly ProgressPanel _progress;
    readonly DispatcherTimer _blink = new() { Interval = TimeSpan.FromMilliseconds(560) };
    int _rows = 9, _turn;

    public ScoresHome(LauncherState state, Action selected) : base(state, selected)
    {
        _progress = new(state, new Border()) { Wide = 470, HorizontalAlignment = HorizontalAlignment.Center };
        // The table stands still until the chosen line would leave it.
        _wheel = new(d => { var i = _wheelAt() + d; var top = Math.Clamp(_wheelAt() - _rows + 3, 0, Math.Max(0, _wheelCount() - _rows)); return (0, (i - top) * Row, 1, i < top || i >= top + _rows ? 0 : 1); }) { ClipToBounds = true };
        _wheel.Chose += _ => Told();
        _wheel.SizeChanged += (_, e) => { _rows = Math.Max(3, (int)(e.NewSize.Height / Row)); foreach (var b in _wheel.Items) b.Width = e.NewSize.Width; _wheel.Arrange(); };
        RenderOptions.SetBitmapInterpolationMode(_picture, BitmapInterpolationMode.None);

        var head = Line(T("Rank"), T("Game"), T("Score")); head.Margin = new(16, 0, 16, 6);
        foreach (var t in head.Children.OfType<TextBlock>()) { t.Foreground = Ui.Brush("Signal"); t.Classes.Add("strong"); }
        var table = new DockPanel(); DockPanel.SetDock(head, Dock.Top); table.Children.AddRange([head, _wheel]);

        _title.MaxLines = 2; _press.Foreground = Ui.Brush("Signal"); _press.FontSize = 25;
        foreach (var t in new[] { _title, _state, _press }) { t.HorizontalAlignment = HorizontalAlignment.Center; t.TextAlignment = TextAlignment.Center; }
        var tube = new Border { ClipToBounds = true, CornerRadius = new(26), Child = new Panel { Children = { _picture, new Lines() } } };
        var frame = new Border { Background = new SolidColorBrush(Color.Parse("#05050C")), BorderBrush = Ui.Brush("Raised"), BorderThickness = new(8), CornerRadius = new(20), Padding = new(16), Child = tube };
        var words = Ui.Stack(6, _title, _state, _progress, _press); words.Margin = new(0, 16, 0, 0);
        var right = new DockPanel(); DockPanel.SetDock(words, Dock.Bottom); right.Children.AddRange([words, frame]);
        Grid.SetColumn(right, 1); _page.Children.AddRange([table, right]);
        Content = _body;
        _blink.Tick += (_, _) => _press.Opacity = Motion.Still || _press.Opacity < .5 ? 1 : 0;
        AttachedToVisualTree += (_, _) => _blink.Start(); DetachedFromVisualTree += (_, _) => _blink.Stop();
        Rebuild();
    }
    int _wheelAt() => _wheel?.Index ?? 0;
    int _wheelCount() => _wheel?.Count ?? 0;

    static Grid Line(string rank, string name, string score)
    {
        var g = new Grid { ColumnDefinitions = new("86,*,Auto"), ColumnSpacing = 10 };
        var (a, b, c) = (Ui.Text(rank), Ui.Text(name), Ui.Text(score)); Grid.SetColumn(b, 1); Grid.SetColumn(c, 2);
        g.Children.AddRange([a, b, c]); return g;
    }

    public override void Rebuild()
    {
        var had = _wheel.IsKeyboardFocusWithin; var key = Current?.Key;
        var last = Games(1).FirstOrDefault()?.Key;
        var games = State.S.Library.Games.Where(g => !g.Record.Hidden).OrderByDescending(g => g.Playtime).ThenByDescending(g => g.Installed).ThenBy(g => g.Title).Take(99).ToList();
        _body.Children.Clear();
        if (games.Count == 0) { Note(null); _wheel.Fill([], 0); _body.Children.Add(Empty()); return; }
        _body.Children.Add(_page);
        _wheel.Fill(games.Select((g, i) =>
        {
            var score = State.Download(g) is not null || !g.Installed ? Say(g) : g.Playtime.TotalHours < 1 ? $"{g.Playtime.TotalMinutes:0} min" : $"{g.Playtime.TotalHours:N0} h";
            var row = Line($"{i + 1:00}", g.Title, score); if (!g.Installed) row.Opacity = .62;
            var b = Ui.Button(row, () => Play(g));
            b.Padding = new(16, 0); b.MinHeight = 0; b.Height = Row - 6; b.FontSize = 23; b.Width = Math.Max(300, _wheel.Bounds.Width); b.Tag = g;
            Avalonia.Automation.AutomationProperties.SetName(b, $"{g.Title}, {score}");
            return b;
        }), Math.Max(0, games.FindIndex(g => g.Key == (key ?? last)))); // the cursor begins at what was played last
        Note(_wheel.Item?.Tag as Game); Describe();
        if (had && IsShown) Dispatcher.UIThread.Post(_wheel.Take, DispatcherPriority.Loaded);
    }
    void Told() { Choose(_wheel.Item?.Tag as Game); Describe(); }
    async void Describe()
    {
        var turn = ++_turn;
        if (_wheel.Item?.Tag is not Game g) return;
        _title.Text = g.Title; _state.Text = Say(g); _progress.Show(g); _state.IsVisible = State.Download(g) is null;
        _press.Text = g.Installed ? T("Press A to play") : T("Press A to download");
        var picture = await State.Art.BackgroundAsync(g, 176) ?? await State.Art.CoverAsync(g, 120) ?? NightScene.Get(g.Key, 176, 110);
        if (turn == _turn) _picture.Source = picture;
    }
    public override void Rise() => _wheel.Choose(0);
    public override bool OnNav(Nav nav)
    {
        if (nav is Nav.Up or Nav.Down && _wheel.Count > 0) { _wheel.Step(nav == Nav.Down ? 1 : -1); return true; }
        if (nav is Nav.Left or Nav.Right && _wheel.Count > 0) { _wheel.Choose(Math.Clamp(_wheel.Index + (nav == Nav.Right ? _rows : -_rows), 0, _wheel.Count - 1)); return true; }
        return base.OnNav(nav);
    }

    /// <summary>The lines of a picture tube, darker towards its corners.</summary>
    sealed class Lines : Control
    {
        public override void Render(DrawingContext c)
        {
            var dark = new SolidColorBrush(Color.Parse("#48000010"));
            for (var y = 0.0; y < Bounds.Height; y += 5) c.FillRectangle(dark, new(0, y, Bounds.Width, 2));
            c.FillRectangle(new RadialGradientBrush { RadiusX = new(.75, RelativeUnit.Relative), RadiusY = new(.75, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#00000000"), .55), new(Color.Parse("#B0000008"), 1) } }, new(Bounds.Size));
            c.DrawGeometry(new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(1, 1, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#26FFFFFF"), 0), new(Color.Parse("#00FFFFFF"), .5) } }, null, new PolylineGeometry([new(0, 0), new(Bounds.Width * .62, 0), new(0, Bounds.Height * .8)], true));
        }
    }
}
