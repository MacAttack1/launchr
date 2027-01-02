using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>Every game, with the ways to narrow it down in a rail on the left.</summary>
public sealed class LibraryScreen : Screen
{
    const double CoverWidth = 158;
    readonly LauncherState _state;
    readonly StackPanel _rail = Ui.Stack(2);
    readonly Boards _boards = new(14 + CoverWidth * 1.5, CoverWidth * 1.5 + 26);
    readonly WrapPanel _grid = new() { Margin = new(14, 14, 0, 60) };
    readonly Glide _scroll = new(horizontal: false);
    readonly TextBlock _name = Ui.Text("", "heading"), _count = Ui.Text("", "quiet");
    readonly Button _sortButton, _searchButton;
    readonly bool _narrow = Sky.Current.Theme.Layout == Core.Themes.Arrangement.Blades;
    string _filter = "all", _search = "";
    bool _recent;
    Game? _focused;
    public override IReadOnlyList<(string, string)> Hints => [("A", T("Play")), ("X", T("Details")), ("Y", T("Favourite")), ("B", T("Home"))];

    public LibraryScreen(LauncherState state)
    {
        _state = state;
        _searchButton = Ui.Button("", Search, "solid");
        _sortButton = Ui.Button("", () => { _recent = !_recent; Rebuild(); }, "solid");
        _count.VerticalAlignment = VerticalAlignment.Bottom; _count.Margin = new(0, 0, 0, 5);
        // Between the edges of other pages there is less room.

        var surprise = Ui.Button(_narrow ? new Icon("shuffle") : Ui.IconText("shuffle", T("Surprise me")), Surprise, "solid");
        Avalonia.Automation.AutomationProperties.SetName(surprise, T("Surprise me"));
        var bar = Ui.Split(Ui.Line(14, _name, _count), Ui.Line(10, surprise, _searchButton, _sortButton));
        bar.Margin = new(14, 0, 0, 6);
        _scroll.View.Content = Shop.Here ? new Panel { Children = { _boards, _grid } } : _grid;
        var main = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        main.Children.AddRange([bar, _scroll.View]);
        var rail = Ui.Glass(new ScrollViewer { Content = _rail }, 10); rail.Margin = new(0, 0, 0, 14);
        var g = new Grid { ColumnDefinitions = new(_narrow ? "252,*" : "270,*"), ColumnSpacing = _narrow ? 12 : 22, Margin = _narrow ? new(26, 8, 12, 0) : new(46, 8, 40, 0) };
        Grid.SetColumn(main, 1);
        g.Children.AddRange([rail, main]);
        Content = g;
        Rebuild();
    }

    bool Matches(Game g, string filter) => filter == "hidden" ? g.Record.Hidden : !g.Record.Hidden && filter switch
    {
        "all" => true, "installed" => g.Installed, "favourites" => g.Record.Favorite, "unplayed" => g.LastPlayed is null,
        _ when filter.StartsWith("set:", StringComparison.Ordinal) => g.Record.Collections.Contains(filter[4..]),
        _ => g.Sources.Any(s => s.StoreId == filter)
    };

    public void Rebuild()
    {
        BuildRail();
        var games = GameSearch.Find(_state.S.Library.Games.Where(g => Matches(g, _filter)), _search);
        if (_recent) games = games.OrderByDescending(g => g.LastPlayed ?? DateTimeOffset.MinValue);
        var list = games.ToList();
        var keep = _focused?.Key;
        var hadFocus = _grid.Children.Any(c => c.IsFocused);
        _grid.Children.Clear();
        foreach (var g in list)
        {
            var b = HomeScreen.CoverButton(_state, g, CoverWidth, CoverWidth * 1.5, () => _state.PlayOrOpen(g, Host!), lazy: true);
            b.Margin = new(0, 0, 19, 26); if (Shop.Here) b.VerticalAlignment = VerticalAlignment.Bottom;
            b.GotFocus += (_, _) => { _focused = g; Dispatcher.UIThread.Post(() => _scroll.To(b.Bounds.Y - 150), DispatcherPriority.Loaded); };
            _grid.Children.Add(b);
            if (hadFocus && g.Key == keep && Host?.Top is Frame) Dispatcher.UIThread.Post(() => b.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
        }
        if (list.Count == 0) _grid.Children.Add(Ui.Paragraph(_search != "" ? T("No game starts with \"{0}\". Search again or choose All games.", _search) : T("Nothing here yet. Choose another group on the left."), 560));
        _boards.IsVisible = list.Count > 0;
        _name.Text = FilterName(_filter);
        _count.Text = list.Count == 1 ? T("1 game") : T("{0} games", list.Count);
        _searchButton.Content = Ui.IconText("search", _search == "" ? T("Search") : _search);
        _sortButton.Content = Ui.IconText("sliders-horizontal", _recent ? T("By last played") : T("By name"));
    }

    void BuildRail()
    {
        var focused = _rail.Children.OfType<Button>().FirstOrDefault(b => b.IsFocused)?.Tag as string;
        _rail.Children.Clear();
        var games = _state.S.Library.Games;
        void Add(string filter, string icon)
        {
            var name = Ui.Text(FilterName(filter)); name.TextTrimming = TextTrimming.CharacterEllipsis; name.TextWrapping = TextWrapping.NoWrap;
            var sign = new Icon(icon, 22) { Margin = new(0, 0, _narrow ? 8 : 12, 0) };
            if (_narrow) name.FontSize = 18;
            var b = Ui.Button(Ui.Split(new DockPanel { Children = { sign, name } }, Ui.Text($"{games.Count(g => Matches(g, filter))}", "quiet")), () => { _filter = filter; Rebuild(); _scroll.To(0); });
            b.Tag = filter; b.Padding = new(14, 8); b.MinHeight = 50; b.Classes.Set("chosen", filter == _filter);
            _rail.Children.Add(b);
            if (focused == filter) Dispatcher.UIThread.Post(() => b.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
        }
        Add("all", "layers"); Add("installed", "check"); Add("favourites", "star"); Add("unplayed", "rocket");
        foreach (var s in games.SelectMany(g => g.Sources).Select(s => s.StoreId).Distinct().OrderBy(_state.StoreName)) Add(s, "store");
        foreach (var c in games.SelectMany(g => g.Record.Collections).Distinct().Order()) Add("set:" + c, "folder");
        if (games.Any(g => g.Record.Hidden)) Add("hidden", "eye-off");
    }

    string FilterName(string f) => f switch { "all" => T("All games"), "installed" => T("Installed"), "favourites" => T("Favourites"), "unplayed" => T("Not started yet"), "hidden" => T("Hidden"), _ when f.StartsWith("set:", StringComparison.Ordinal) => f[4..], _ => _state.StoreName(f) };

    /// <summary>Picks from the open group, and prefers games that were never started.</summary>
    void Surprise()
    {
        var games = _state.S.Library.Games.Where(g => Matches(g, _filter)).ToList();
        if (games.Count == 0) return;
        if (games.Any(g => g.Installed)) games.RemoveAll(g => !g.Installed); // something that can start right away
        var fresh = games.Where(g => g.LastPlayed is null).ToList();
        var from = fresh.Count > 0 ? fresh : games;
        Host.Push(new GameScreen(_state, from[Random.Shared.Next(from.Count)]));
    }

    public void Search() => Host.Push(new TextDialog(T("Search your library"), _search, t => { _search = t.Trim(); Rebuild(); }, doneLabel: T("Search")));

    public override bool OnNav(Nav nav)
    {
        if (nav is not (Nav.Details or Nav.Favorite) || _focused is not { } g || !_grid.Children.Any(c => c.IsFocused)) return false;
        if (nav == Nav.Details) Host.Push(new GameScreen(_state, g)); else _state.ToggleFavorite(g);
        return true;
    }
}
