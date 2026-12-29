using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Threading;
using Vela.Core.Library;
using Vela.Launcher.UI.Controls;
namespace Vela.Launcher.UI.Screens;

public sealed class LibraryScreen : Screen
{
    readonly LauncherState _state;
    readonly WrapPanel _grid = new() { Margin = new(56, 30, 40, 40) };
    readonly TextBlock _count = Ui.Text("", "quiet");
    readonly Button _filterButton, _sortButton, _searchButton;
    string _filter = "all", _search = "";
    bool _recent;
    Game? _focused;
    public override IReadOnlyList<(string, string)> Hints => [("A", "Play"), ("X", "Options"), ("Y", "Favourite"), ("B", "Home")];

    public LibraryScreen(LauncherState state)
    {
        _state = state;
        _searchButton = Ui.Button("Search", Search, "solid");
        _filterButton = Ui.Button("All games", PickFilter, "solid");
        _sortButton = Ui.Button("By name", () => { _recent = !_recent; Rebuild(); }, "solid");
        var bar = Ui.Split(Ui.Line(10, _searchButton, _filterButton, _sortButton), _count);
        bar.Margin = new(56, 8, 56, 0);
        var dock = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        dock.Children.AddRange([bar, new ScrollViewer { Content = _grid }]);
        Content = dock;
        Rebuild();
    }

    public void Rebuild()
    {
        var games = _state.S.Library.Games.Where(g => _filter == "hidden" ? g.Record.Hidden : !g.Record.Hidden && _filter switch
        {
            "all" or "hidden" => true, "favourites" => g.Record.Favorite,
            _ when _filter.StartsWith("set:", StringComparison.Ordinal) => g.Record.Collections.Contains(_filter[4..]),
            _ => g.Sources.Any(s => s.StoreId == _filter)
        });
        games = GameSearch.Find(games, _search);
        if (_recent) games = games.OrderByDescending(g => g.LastPlayed ?? DateTimeOffset.MinValue);
        var list = games.ToList();
        var keep = _focused?.Key;
        _grid.Children.Clear();
        foreach (var g in list)
        {
            var b = HomeScreen.CoverButton(_state, g, 176, 264, () => _state.Play(g));
            b.Margin = new(0, 0, 20, 34);
            b.GotFocus += (_, _) => _focused = g;
            _grid.Children.Add(b);
            if (g.Key == keep && Host?.Top is Frame) Dispatcher.UIThread.Post(() => b.Focus(NavigationMethod.Directional));
        }
        if (list.Count == 0) _grid.Children.Add(Ui.Paragraph(_search != "" ? $"No game starts with \"{_search}\". Search again or choose All games." : "Nothing here yet. Choose another filter to see your games."));
        _count.Text = list.Count == 1 ? "1 game" : $"{list.Count} games";
        _searchButton.Content = _search == "" ? "Search" : $"Search: {_search}";
        _filterButton.Content = FilterName(_filter);
        _sortButton.Content = _recent ? "By last played" : "By name";
    }

    string FilterName(string f) => f switch { "all" => "All games", "favourites" => "Favourites", "hidden" => "Hidden", _ when f.StartsWith("set:", StringComparison.Ordinal) => f[4..], _ => _state.StoreName(f) };

    void Search() => Host.Push(new TextDialog("Search your library", _search, t => { _search = t.Trim(); Rebuild(); }, doneLabel: "Search"));

    void PickFilter()
    {
        var games = _state.S.Library.Games;
        var options = new List<string> { "all", "favourites" };
        options.AddRange(games.SelectMany(g => g.Record.Collections).Distinct().Order().Select(c => "set:" + c));
        options.AddRange(games.SelectMany(g => g.Sources).Select(s => s.StoreId).Distinct());
        if (games.Any(g => g.Record.Hidden)) options.Add("hidden");
        Host.Push(new PickerDialog("Show", options.Select(o => (FilterName(o), o == _filter, (Action)(() => { _filter = o; Rebuild(); })))));
    }

    public override bool OnNav(Nav nav)
    {
        if (nav is not (Nav.Details or Nav.Favorite) || _focused is not { } g || !_grid.Children.Any(c => c.IsFocused)) return false;
        if (nav == Nav.Details) Host.Push(new GameScreen(_state, g)); else _state.ToggleFavorite(g);
        return true;
    }
}
