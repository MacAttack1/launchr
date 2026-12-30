using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

public static class NewsCard
{
    public static Button Make(LauncherState state, ScreenHost host, NewsItem item, Game game, double width)
    {
        var picture = new Panel { Width = 190, Height = 107, Children = { new Image { Source = NightScene.Get(game.Key, 285, 160), Stretch = Stretch.UniformToFill } } };
        Load(state, game, picture);
        var title = Ui.Text(item.Title, "strong"); title.TextWrapping = TextWrapping.Wrap; title.MaxLines = 2; title.FontSize = 21;
        var words = Ui.Stack(6, title, Ui.Text($"{game.Title}, {item.Date.LocalDateTime:d MMMM}", "quiet", "small")); words.VerticalAlignment = VerticalAlignment.Center; words.Width = width - 190 - 20 - 40;
        var b = Ui.Button(Ui.Line(20, new Border { Child = picture, CornerRadius = Sky.Round(12), ClipToBounds = true }, words), () => host.Push(new ArticleScreen(state, item, game)), "solid");
        b.Padding = new(10); b.Width = width; b.HorizontalAlignment = HorizontalAlignment.Left; b.HorizontalContentAlignment = HorizontalAlignment.Left; b.CornerRadius = Sky.Round(20);
        return b;
    }
    static async void Load(LauncherState state, Game game, Panel into)
    {
        if ((await state.Art.BackgroundAsync(game, 400) ?? await state.Art.CoverAsync(game, 400)) is { } b) into.Children.Add(new Image { Source = b, Stretch = Stretch.UniformToFill });
    }
    public static StackPanel Column(LauncherState state, ScreenHost host, IEnumerable<NewsItem> items, Func<NewsItem, Game> game) => Ui.Stack(12, [.. items.Select(n => Make(state, host, n, game(n), 800))]);
}

/// <summary>News about the games played last, newest first.</summary>
public sealed class NewsScreen : Screen
{
    readonly LauncherState _state;
    readonly WrapPanel _cards = new();
    readonly TextBlock _note = Ui.Paragraph("", 640);
    DateTimeOffset _loaded;
    public override IReadOnlyList<(string, string)> Hints => [("A", T("Read")), ("B", T("Home"))];
    public NewsScreen(LauncherState state)
    {
        _state = state;
        var p = Ui.Stack(18, Ui.Text(T("News for your games"), "heading"), _note, _cards); p.Margin = new(60, 12, 30, 40);
        Content = new ScrollViewer { Content = p };
    }
    public override void OnShown() { if (DateTimeOffset.Now - _loaded > TimeSpan.FromMinutes(20)) Load(); }

    async void Load()
    {
        _loaded = DateTimeOffset.Now;
        var games = _state.S.Library.Games.Where(g => g.SteamId is not null && !g.Record.Hidden).OrderByDescending(g => g.LastPlayed ?? DateTimeOffset.MinValue).Take(10).ToList();
        _note.IsVisible = true;
        _note.Text = games.Count == 0 ? T("News comes from Steam. It appears here once a Steam game is installed.") : !_state.S.Settings.DownloadArtwork ? T("Turn on \"Download artwork and game news\" in Settings, Library to see news here.") : T("Looking for news");
        var all = (await Task.WhenAll(games.Select(async g => (await _state.S.Info.NewsAsync(g, 4)).Select(n => (News: n, Game: g))))).SelectMany(x => x).OrderByDescending(x => x.News.Date).Take(24).ToList();
        if (all.Count == 0)
        {
            if (games.Count > 0 && _state.S.Settings.DownloadArtwork) _note.Text = _state.S.System.Online ? T("There is no news right now.") : T("Connect to the internet first.");
            _loaded = default;
            return;
        }
        _note.IsVisible = false;
        var hadFocus = IsKeyboardFocusWithin;
        _cards.Children.Clear();
        foreach (var (n, g) in all) { var c = NewsCard.Make(_state, Host, n, g, 568); c.Margin = new(0, 0, 16, 16); _cards.Children.Add(c); }
        Dispatcher.UIThread.Post(() => { if (Host.Top is Frame { Page: Frame.News } f && (hadFocus || !SpatialFocus.Targets(f).Any(b => b.IsFocused && !b.Classes.Contains("tab")))) _cards.Children[0].Focus(Avalonia.Input.NavigationMethod.Directional); }, DispatcherPriority.Loaded);
    }
}

/// <summary>One article as plain text. Up and Down scroll.</summary>
public sealed class ArticleScreen : Screen
{
    readonly Glide _page = new(horizontal: false);
    readonly LauncherState _state;
    readonly Game _game;
    public override IReadOnlyList<(string, string)> Hints => [("▲ ▼", T("Scroll")), ("B", T("Back"))];
    public ArticleScreen(LauncherState state, NewsItem item, Game game)
    {
        (_state, _game) = (state, game);
        var title = Ui.Text(item.Title, "title"); title.FontSize = 44; title.LineHeight = 50; title.TextWrapping = TextWrapping.Wrap;
        var text = Ui.Paragraph(item.Text, 860); text.Foreground = Ui.Brush("Canvas"); text.LineHeight = 32; text.TextTrimming = TextTrimming.None;
        var from = Ui.Text($"{game.Title}, {item.Date.LocalDateTime:d MMMM yyyy}" + (item.Source.Length > 0 ? $", {item.Source}" : ""), "quiet");
        var p = Ui.Stack(20, title, from, text); p.MaxWidth = 860; p.HorizontalAlignment = HorizontalAlignment.Left; p.Margin = new(60, 60, 60, 60);
        _page.View.Content = p;
        Content = _page.View;
    }
    public override void OnShown() => _state.ShowBehind(_game, View.Full);
    public override bool OnNav(Nav nav) { if (nav is not (Nav.Up or Nav.Down or Nav.PreviousTab or Nav.NextTab)) return false; _page.To(_page.Target + (nav is Nav.Up ? -240 : nav is Nav.Down ? 240 : nav is Nav.PreviousTab ? -600 : 600)); return true; }
}

/// <summary>All areas at a glance. Opened by holding LB or RB.</summary>
public sealed class AreasScreen : Screen
{
    public override IReadOnlyList<(string, string)> Hints => [("A", T("Open")), ("B", T("Back"))];
    readonly LauncherState _state;
    public AreasScreen(LauncherState state, int page, Action<int> open)
    {
        _state = state;
        (string Name, string Icon, string Scene)[] areas = [(T("Home"), "house", "ringed evening"), (T("Library"), "library-big", "night market"), (T("Downloads"), "download", "harbour rain"), (T("News"), "newspaper", "signal hill"), (T("Stores"), "store", "lantern coast"), (T("Settings"), "settings", "pines at dusk")];
        var row = Ui.Line(18);
        for (var i = 0; i < areas.Length; i++)
        {
            var index = i;
            var sign = new Border { Width = 84, Height = 84, CornerRadius = new(42), Background = new SolidColorBrush(Color.Parse("#80000010")), Child = new Icon(areas[i].Icon, 40) { Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center }, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var name = new TextBlock { Text = areas[i].Name, FontSize = 23, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 22) };
            var picture = new Border { Width = 176, Height = 300, CornerRadius = Sky.Round(24), ClipToBounds = true, Child = new Panel { Children = { new Image { Source = NightScene.Get("setup " + areas[i].Scene, 352, 600), Stretch = Stretch.UniformToFill }, sign, name } } };
            var halo = new Border { BorderBrush = Ui.Brush("Signal"), BorderThickness = new(3), CornerRadius = Sky.Round(29), Margin = new(-6) }; halo.Classes.Add("halo");
            var b = Ui.Button(new Panel { Children = { halo, picture } }, () => { Host.Pop(); open(index); }, "cover");
            Avalonia.Automation.AutomationProperties.SetName(b, areas[i].Name);
            if (i == page) b.Classes.Add("chosen");
            row.Children.Add(b);
        }
        row.HorizontalAlignment = HorizontalAlignment.Center; row.VerticalAlignment = VerticalAlignment.Center;
        Content = row;
    }
    public override void OnShown() => _state.ShowBehind(null, View.Sky);
    public override bool OnNav(Nav nav)
    {
        if (nav == Nav.Areas) { Host.Pop(); return true; }
        if (nav is not (Nav.PreviousTab or Nav.NextTab)) return false;
        SpatialFocus.Move(this, nav == Nav.PreviousTab ? Nav.Left : Nav.Right);
        return true;
    }
}
