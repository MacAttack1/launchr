using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Contracts;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>One row of large covers over the chosen game's own picture. Down opens everything about that game.</summary>
public sealed class HomeScreen : Screen
{
    // As large as the theme's shape allows with the same height for the whole page.
    static double CoverWidth => Sky.Current.Theme.Tiles == Core.Themes.TileShape.Square ? 252 : 204;
    static double CoverHeight => Sky.Current.Theme.Tiles == Core.Themes.TileShape.Square ? 252 : 306;
    const double Gap = 26;
    readonly LauncherState _state;
    readonly Action _selected;
    readonly TextBlock _title = Ui.Text("", "title"), _line = Ui.Text("", "quiet");
    readonly StatsBar _stats = new();
    readonly ProgressPanel _progress;
    readonly Panel _body = new();
    StackPanel _covers = new();
    Glide _strip = new(horizontal: true);
    Game? _current;

    public override IReadOnlyList<(string, string)> Hints => _current is null ? [("A", T("Select"))] :
        [("A", _current.Installed ? T("Play") : T("Details")), ("▼", T("More")), ("Y", _current.Record.Favorite ? T("Remove favourite") : T("Add favourite")), ("Menu", T("Quick menu"))];

    public HomeScreen(LauncherState state, Action selected)
    {
        (_state, _selected) = (state, selected);
        _progress = new(state, _stats);
        _title.MaxLines = 2; _title.MaxWidth = 900; _title.HorizontalAlignment = HorizontalAlignment.Left;
        _line.FontSize = 20; _line.Foreground = Ui.Brush("Canvas"); _line.Opacity = .82;
        Content = _body;
        Rebuild();
    }

    public void ShowBehind() => _state.ShowBehind(_current is null || _state.SceneOnHome ? null : _current, _current is null ? View.Glass : _state.SceneOnHome ? View.Sky : View.Home);

    public void Rebuild()
    {
        var keep = _current?.Key;
        var games = _state.S.Library.Games.Where(g => !g.Record.Hidden).ToList();
        _body.Children.Clear();
        if (games.Count == 0) { _current = null; _covers = new(); _body.Children.Add(Empty()); return; }

        // What is being downloaded comes first, so that it can be watched. Then what was played last, then favourites, then what still waits to be started.
        var row = games.OrderByDescending(g => _state.Download(g)?.State == Core.Downloads.DownloadState.Running).ThenByDescending(g => g.Installed).ThenByDescending(g => _state.Download(g) is not null).ThenByDescending(g => g.LastPlayed ?? DateTimeOffset.MinValue).ThenByDescending(g => g.Record.Favorite).ThenBy(g => g.Title).Take(20).ToList();
        (_title.Parent as Panel)?.Children.Clear();
        (_stats.Parent as Panel)?.Children.Clear();
        var head = Ui.Stack(6, _title, _line); head.Margin = new(60, 0, 56, 0); head.VerticalAlignment = VerticalAlignment.Bottom;
        // The margins leave room for the chosen cover, which floats above the row.
        _covers = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gap, Margin = new(60, 54, 60, 28) };
        foreach (var g in row)
        {
            var b = CoverButton(_state, g, CoverWidth, CoverHeight, () => _state.PlayOrOpen(g, Host));
            b.Classes.Add("large");
            b.Tag = g;
            b.GotFocus += (_, _) => Focused(b, g);
            _covers.Children.Add(b);
        }
        if (games.Count > row.Count || row.Count > 5) _covers.Children.Add(AllGames(games.Count));
        _strip = new(horizontal: true) { View = { Content = _covers } };
        var foot = new Panel { Margin = new(60, 0, 0, 8), MinHeight = 82, Children = { _stats, _progress } };
        var page = new Grid { RowDefinitions = new("*,Auto,Auto") };
        Grid.SetRow(_strip.View, 1); Grid.SetRow(foot, 2);
        page.Children.AddRange([head, _strip.View, foot]);
        _body.Children.Add(page);

        var found = keep is null ? null : _covers.Children.FirstOrDefault(c => (c.Tag as Game)?.Key == keep);
        var first = found ?? _covers.Children[0];
        Describe((Game)first.Tag!);
        if (found is not null && IsAttached) Dispatcher.UIThread.Post(() => found.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
    }
    bool IsAttached => TopLevel.GetTopLevel(this) is not null && IsVisible && Host?.Top is Frame;

    Button AllGames(int count)
    {
        var text = Ui.Stack(10, new Icon("library-big", 46), Ui.Text(T("All games"), "group"), Ui.Text(T("{0} games", count), "quiet"));
        foreach (var c in text.Children) c.HorizontalAlignment = HorizontalAlignment.Center;
        ((Control)text.Children[1]).Margin = default;
        text.VerticalAlignment = VerticalAlignment.Center;
        var b = Ui.Button(text, () => (Host.Top as Frame)?.Show(Frame.Library), "solid", "large");
        b.Width = CoverWidth; b.Height = CoverHeight; b.CornerRadius = Sky.Round(20); b.HorizontalContentAlignment = HorizontalAlignment.Center;
        b.GotFocus += (_, _) => Glide(b);
        return b;
    }

    void Glide(Control cover) => Dispatcher.UIThread.Post(() => _strip.To(cover.Bounds.X - 60 - CoverWidth * .62), DispatcherPriority.Loaded); // part of the previous cover stays visible

    void Focused(Control cover, Game g) { Describe(g); _selected(); ShowBehind(); Glide(cover); }

    /// <summary>Back returns to the first cover.</summary>
    public void Rise() { if (_covers.Children.Count > 0) _covers.Children[0].Focus(NavigationMethod.Directional); }

    void Describe(Game g)
    {
        _current = g;
        _title.Text = g.Title;
        _title.FontSize = g.Title.Length > 34 ? 42 : g.Title.Length > 20 ? 50 : 62; _title.LineHeight = _title.FontSize * 1.08;
        _line.Text = g.Description ?? ""; _line.IsVisible = g.Description is { Length: > 0 }; _line.MaxWidth = 820; _line.HorizontalAlignment = HorizontalAlignment.Left;
        _stats.Show(_state, g);
        _progress.Show(g);
    }

    public static Border Chip(string icon, string text)
    {
        var t = Ui.Text(text, "small"); t.VerticalAlignment = VerticalAlignment.Center;
        var b = Ui.Glass(Ui.Line(8, new Icon(icon, 17), t), 0); b.Padding = new(13, 7); b.CornerRadius = Sky.Round(18);
        return b;
    }

    Control Empty()
    {
        var stores = _state.S.Stores.Where(s => s.IsPresent(_state.S.StoreHost)).ToList();
        var buttons = Ui.Stack(10, Ui.Button(Ui.IconText("store", T("Choose your stores")), () => (Host.Top as Frame)?.Show(Frame.Stores), "solid"),
            Ui.Button(Ui.IconText("wifi", T("Connect to Wi-Fi")), () => Host.Push(new WifiScreen(_state)), "solid"),
            Ui.Button(Ui.IconText("monitor", T("Go to Desktop Mode")), () => _state.Send(new SwitchModeRequest(OperatingMode.Desktop)), "solid"));
        foreach (var b in buttons.Children.OfType<Button>()) b.HorizontalContentAlignment = HorizontalAlignment.Left;
        buttons.Width = 420; buttons.HorizontalAlignment = HorizontalAlignment.Left;
        var p = Ui.Stack(20, Ui.Text(T("Your games will appear here"), "title"), Ui.Paragraph(stores.Count == 0
            ? T("Add the stores you use, sign in once, and everything you install shows up in one library.")
            : T("Install something in one of your stores and it appears here by itself."), 560), buttons);
        ((Control)p.Children[0]).MaxWidth = 640; ((Control)p.Children[0]).HorizontalAlignment = HorizontalAlignment.Left;
        p.Margin = new(56, 0, 56, 40); p.VerticalAlignment = VerticalAlignment.Center;
        return p;
    }

    public override bool OnNav(Nav nav)
    {
        if (_current is null) return false;
        if (nav == Nav.Details || nav == Nav.Down && _covers.Children.Any(c => c.IsFocused && c.Tag is Game)) { Sounds.Play(Cue.Open); Host.Push(new GameScreen(_state, _current)); return true; }
        if (nav == Nav.Favorite) { _state.ToggleFavorite(_current); return true; }
        return false;
    }

    public static Button CoverButton(LauncherState state, Game g, double w, double h, Action click)
    {
        var lamp = Sky.Current.Lamp;
        var radius = w > 180 ? 20 : 12;
        var halo = new Border { BorderBrush = Ui.Brush("Signal"), BorderThickness = new(3), CornerRadius = Sky.Round(radius + 5), Margin = new(-6), BoxShadow = new(new BoxShadow { Blur = 34, Spread = 2, Color = Color.FromArgb(0x80, lamp.R, lamp.G, lamp.B) }) };
        halo.Classes.Add("halo");
        var item = state.Download(g);
        var cover = new Cover(g, state.Art, w, h, grey: !g.Installed) { CornerRadius = Sky.Round(radius) };
        var panel = new Panel { Width = w, Children = { halo, cover } };
        if (g.Record.Favorite) panel.Children.Add(new Border { Width = 32, Height = 32, CornerRadius = new(16), Background = new SolidColorBrush(Color.Parse("#B3000008")), Margin = new(10), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = new Icon("star", 17) { Foreground = Ui.Brush("Signal"), HorizontalAlignment = HorizontalAlignment.Center } });
        Border Label(Control inside) => OnPicture.Bright(new Border { Background = new SolidColorBrush(Color.Parse("#CC000008")), CornerRadius = Sky.Round(radius - 4), Margin = new(6), Padding = new(10, 7), VerticalAlignment = VerticalAlignment.Top, Child = inside, MaxWidth = w - 12 });
        if (item is not null)
        {
            var text = Ui.Text("", "small"); text.VerticalAlignment = VerticalAlignment.Center;
            var bar = new LoadingBar(7) { Background = new SolidColorBrush(Color.Parse("#4DFFFFFF")) };
            void Show()
            {
                var running = item.State == Core.Downloads.DownloadState.Running;
                var share = running ? ProgressPanel.Now(state, item).Share : item.Fraction ?? 0;
                (bar.IsVisible, bar.Share, cover.Risen) = (item.State != Core.Downloads.DownloadState.Failed, share, item.Fraction ?? 0);
                text.Text = w > 240 || !running ? state.Say(item) : share is { } f ? $"{Math.Floor(f * 100):0}%" : T("Preparing"); // a narrow cover has no room for more
            }
            Show();
            var row = new DockPanel(); // so that a long text is shortened and not cut
            var sign = new Icon(DownloadsScreen.Sign(item), 16) { Margin = new(0, 0, 7, 0) };
            row.Children.AddRange([sign, text]);
            panel.Children.Add(Label(Ui.Stack(6, row, bar)));
            panel.AttachedToVisualTree += (_, _) => { state.DownloadMoved += Show; Show(); };
            panel.DetachedFromVisualTree += (_, _) => state.DownloadMoved -= Show;
        }
        else if (g.Preferred.State == InstallState.NotInstalled)
            panel.Children.Add(OnPicture.Bright(new Border { Width = 36, Height = 36, CornerRadius = new(18), Background = new SolidColorBrush(Color.Parse("#CC000008")), Margin = new(10), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = new Icon("download", 19) { HorizontalAlignment = HorizontalAlignment.Center } }));
        else if (LauncherState.State(g) is { Length: > 0 } s)
        {
            cover.Risen = g.Preferred.DownloadProgress ?? 0;
            panel.Children.Add(Label(Ui.Text(g.Preferred.DownloadProgress is null || w > 180 ? s : T("Downloading"), "small")));
        }
        var b = Ui.Button(panel, click, "cover");
        Avalonia.Automation.AutomationProperties.SetName(b, g.Installed ? g.Title : $"{g.Title}, {(item is null ? T("Not installed") : state.Say(item))}");
        return b;
    }
}
