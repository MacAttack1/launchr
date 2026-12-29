using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Vela.Contracts;
using Vela.Core.Library;
using Vela.Launcher.UI.Controls;
namespace Vela.Launcher.UI.Screens;

public sealed class HomeScreen : Screen
{
    readonly LauncherState _state;
    readonly Action<Game?> _selected;
    readonly TextBlock _title = Ui.Text("", "title");
    readonly TextBlock _facts = Ui.Text("", "quiet");
    readonly StackPanel _strip = new() { Orientation = Orientation.Horizontal, Margin = new(56, 30, 40, 16) };
    readonly Panel _body = new();
    Game? _current;
    public override IReadOnlyList<(string, string)> Hints => _current is null ? [("A", "Select")] : [("A", "Play"), ("X", "Options"), ("Y", _current.Record.Favorite ? "Remove favourite" : "Add favourite"), ("Menu", "Quick menu")];

    public HomeScreen(LauncherState state, Action<Game?> selected) { (_state, _selected) = (state, selected); Content = _body; Rebuild(); }

    public void Rebuild()
    {
        var keep = _current?.Key;
        var games = _state.S.Library.Games.Where(g => !g.Record.Hidden).ToList();
        // Recently played first, then favourites, then everything else, up to a strip that is quick to cross.
        var shown = games.Where(g => g.LastPlayed is not null).OrderByDescending(g => g.LastPlayed).Take(12)
            .Concat(games.Where(g => g.Record.Favorite)).Concat(games).DistinctBy(g => g.Key).Take(24).ToList();
        _body.Children.Clear();
        if (shown.Count == 0) { _current = null; _selected(null); _body.Children.Add(Empty()); return; }

        _strip.Children.Clear();
        foreach (var g in shown)
        {
            var b = CoverButton(_state, g, 184, 276, () => _state.Play(g));
            b.GotFocus += (_, _) => Select(g);
            _strip.Children.Add(b);
        }
        (_strip.Parent as ScrollViewer)?.ClearValue(ContentControl.ContentProperty);
        var scroll = new ScrollViewer { Content = _strip, VerticalAlignment = VerticalAlignment.Bottom, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        (_title.Parent as Panel)?.Children.Clear();
        _title.MaxLines = 2; _title.MaxWidth = 980; _title.HorizontalAlignment = HorizontalAlignment.Left;
        var info = Ui.Stack(6, _title, _facts);
        info.Margin = new(56, 0, 56, 346); info.VerticalAlignment = VerticalAlignment.Bottom;
        _body.Children.AddRange([info, scroll]);
        Select(shown.FirstOrDefault(g => g.Key == keep) ?? shown[0]);
        if (keep is not null && shown.FindIndex(g => g.Key == keep) is var i and >= 0 && IsAttached) Avalonia.Threading.Dispatcher.UIThread.Post(() => _strip.Children[i].Focus(Avalonia.Input.NavigationMethod.Directional));
    }
    bool IsAttached => TopLevel.GetTopLevel(this) is not null && IsVisible && Host?.Top is Frame;

    void Select(Game g)
    {
        _current = g;
        _title.Text = g.Title;
        _title.FontSize = g.Title.Length > 34 ? 48 : 64; _title.LineHeight = _title.FontSize * 1.18;
        _facts.Text = string.Join("   ", new[] { LauncherState.State(g), _state.StoreName(g.Preferred.StoreId), LauncherState.Played(g), LauncherState.Last(g, DateTimeOffset.Now) }.Where(s => s != ""));
        _selected(g);
    }

    Control Empty()
    {
        var stores = _state.S.Stores.Where(s => s.IsPresent(_state.S.StoreHost)).ToList();
        var buttons = Ui.Stack(8);
        foreach (var s in stores) buttons.Children.Add(Ui.Button($"Open {s.DisplayName}", () => _state.OpenStore(s), "solid"));
        buttons.Children.Add(Ui.Button("Connect to Wi-Fi", () => Host.Push(new WifiScreen(_state)), "solid"));
        buttons.Children.Add(Ui.Button(stores.Count == 0 ? "Install a store in Desktop Mode" : "Go to Desktop Mode", () => _state.Send(new SwitchModeRequest(OperatingMode.Desktop)), "solid"));
        buttons.Width = 420; buttons.HorizontalAlignment = HorizontalAlignment.Left;
        var p = Ui.Stack(18, Ui.Text("Add your first game", "title"), Ui.Paragraph(stores.Count == 0
            ? "Vela shows every game installed through Steam, Epic, GOG, Xbox and other stores. Connect to the internet, then install the stores you use."
            : "Install something in one of your stores and it appears here."), buttons);
        p.Margin = new(56, 40); p.VerticalAlignment = VerticalAlignment.Center;
        return p;
    }

    public override bool OnNav(Nav nav)
    {
        if (_current is null) return false;
        if (nav == Nav.Details) { Host.Push(new GameScreen(_state, _current)); return true; }
        if (nav == Nav.Favorite) { _state.ToggleFavorite(_current); return true; }
        return false;
    }

    public static Button CoverButton(LauncherState state, Game g, double w, double h, Action click)
    {
        var halyard = new Border { Height = 6, Background = Ui.Brush("Signal"), VerticalAlignment = VerticalAlignment.Bottom, RenderTransform = new TranslateTransform(0, 14), CornerRadius = new(3) };
        halyard.Classes.Add("halyard");
        var panel = new Panel { Children = { new Cover(g, state.Art, w, h), halyard } };
        if (LauncherState.State(g) is { Length: > 0 } s)
            panel.Children.Add(new Border { Background = Ui.Brush("Deep"), Padding = new(10, 5), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = Ui.Text(s, "small") });
        var b = Ui.Button(panel, click, "cover");
        Avalonia.Automation.AutomationProperties.SetName(b, g.Title);
        return b;
    }
}
