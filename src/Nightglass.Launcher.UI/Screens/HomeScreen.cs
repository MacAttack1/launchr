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

/// <summary>The chosen game seen through the lens, with shelves of games below it.</summary>
public sealed class HomeScreen : Screen
{
    const double CoverWidth = 164, CoverHeight = 246, HeroHeight = 312;
    readonly LauncherState _state;
    readonly Action _selected;
    readonly TextBlock _title = Ui.Text("", "title");
    readonly StackPanel _facts = Ui.Line(10);
    readonly TextBlock _about = Ui.Paragraph("", 560);
    readonly Panel _body = new();
    readonly List<Shelf> _shelves = [];
    Glide _page = new(horizontal: false);
    Game? _current;
    int _shelf;

    sealed record Shelf(string Name, Glide Strip, StackPanel Covers, TextBlock Caption, Control Whole);

    public override IReadOnlyList<(string, string)> Hints => _current is null ? [("A", T("Select"))] :
        [("A", T("Play")), ("X", T("Details")), ("Y", _current.Record.Favorite ? T("Remove favourite") : T("Add favourite")), ("Menu", T("Quick menu"))];

    /// <summary>0 while the first shelf and the lens are in view, 1 further down.</summary>
    public event Action<double>? Descended;

    public HomeScreen(LauncherState state, Action selected)
    {
        (_state, _selected) = (state, selected);
        _title.MaxLines = 2; _about.MaxLines = 2; _about.LineHeight = 27; _title.MaxWidth = 660; _title.HorizontalAlignment = HorizontalAlignment.Left;
        Content = _body;
        Rebuild();
    }

    public void ShowBehind() => _state.ShowBehind(_current, View.Glass);

    public void Rebuild()
    {
        var (keep, keepShelf) = (_current?.Key, _shelves.ElementAtOrDefault(_shelf)?.Name);
        var games = _state.S.Library.Games.Where(g => !g.Record.Hidden).ToList();
        _body.Children.Clear(); _shelves.Clear();
        if (games.Count == 0) { _current = null; _body.Children.Add(Empty()); return; }

        var recent = games.Where(g => g.LastPlayed is not null).OrderByDescending(g => g.LastPlayed).Take(16).ToList();
        (_title.Parent as Panel)?.Children.Clear();
        var hero = Ui.Stack(14, _title, _facts, _about);
        hero.Margin = new(56, 0, 56, 26); hero.VerticalAlignment = VerticalAlignment.Bottom;
        var page = new StackPanel { Children = { new Panel { Height = HeroHeight, Children = { hero } } } };
        void Add(string name, IReadOnlyCollection<Game> list) { if (list.Count == 0) return; var s = Build(name, list, _shelves.Count); _shelves.Add(s); page.Children.Add(s.Whole); }
        Add(T("Continue playing"), recent);
        Add(T("Favourites"), [.. games.Where(g => g.Record.Favorite).Take(24)]);
        Add(recent.Count == 0 ? T("Your games") : T("Not started yet"), [.. games.Where(g => g.LastPlayed is null).Take(24)]);
        if (_state.S.Library.Games.SelectMany(g => g.Sources).Select(s => s.StoreId).Distinct().Count() > 1)
            foreach (var store in games.GroupBy(g => g.Preferred.StoreId).Where(g => g.Count() > 2).OrderByDescending(g => g.Count()).Take(4)) Add(_state.StoreName(store.Key), [.. store.Take(24)]);
        page.Children.Add(new Panel { Height = 120 });
        _page = new(horizontal: false) { View = { Content = page } };
        _body.Children.Add(_page.View);

        var shelf = Math.Max(0, _shelves.FindIndex(s => s.Name == keepShelf));
        var found = keep is null ? null : _shelves[shelf].Covers.Children.FirstOrDefault(c => (c.Tag as Game)?.Key == keep) ?? _shelves.SelectMany(s => s.Covers.Children).FirstOrDefault(c => (c.Tag as Game)?.Key == keep);
        var first = found ?? _shelves[0].Covers.Children[0];
        Describe((Game)first.Tag!);
        if (found is not null && IsAttached) Dispatcher.UIThread.Post(() => found.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
    }
    bool IsAttached => TopLevel.GetTopLevel(this) is not null && IsVisible && Host?.Top is Frame;

    Shelf Build(string name, IReadOnlyCollection<Game> games, int index)
    {
        var covers = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, Margin = new(56, 24, 56, 22) };
        var strip = new Glide(horizontal: true) { View = { Content = covers, ClipToBounds = false, Margin = new(0, -10, 0, 0) } };
        var caption = Ui.Text("", "quiet"); caption.VerticalAlignment = VerticalAlignment.Bottom; caption.Margin = new(0, 0, 0, 2);
        var label = Ui.Text(name, "group"); label.Margin = default;
        var head = Ui.Line(16, label, caption); head.Margin = new(56, 0);
        foreach (var g in games)
        {
            var b = CoverButton(_state, g, CoverWidth, CoverHeight, () => _state.Play(g));
            b.Tag = g;
            b.GotFocus += (_, _) => Focused(index, b, g);
            covers.Children.Add(b);
        }
        return new(name, strip, covers, caption, new StackPanel { Children = { head, strip.View } });
    }

    void Focused(int shelf, Control cover, Game g)
    {
        foreach (var s in _shelves) s.Caption.Text = "";
        if (shelf > 0) _shelves[shelf].Caption.Text = g.Title;
        _shelf = shelf;
        Describe(g);
        _selected();
        ShowBehind();
        Dispatcher.UIThread.Post(() =>
        {
            if (shelf >= _shelves.Count) return;
            var s = _shelves[shelf];
            // One cover stays visible on the left, so it is clear that there is a way back.
            s.Strip.To(cover.Bounds.X - 56 - CoverWidth - 18);
            _page.To(shelf == 0 ? 0 : s.Whole.Bounds.Y - 90);
            Descended?.Invoke(shelf == 0 ? 0 : 1);
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Back returns to the first shelf from further down.</summary>
    public void Rise() { if (_shelf > 0 && _shelves.Count > 0) _shelves[0].Covers.Children[0].Focus(NavigationMethod.Directional); }

    void Describe(Game g)
    {
        _current = g;
        _title.Text = g.Title;
        _title.FontSize = g.Title.Length > 34 ? 46 : g.Title.Length > 18 ? 56 : 68; _title.LineHeight = _title.FontSize * 1.1;
        _about.Text = g.Description; _about.IsVisible = g.Description is { Length: > 0 };
        _facts.Children.Clear();
        foreach (var (icon, text) in Facts(_state, g)) _facts.Children.Add(Chip(icon, text));
    }

    public static IEnumerable<(string Icon, string Text)> Facts(LauncherState state, Game g)
    {
        if (LauncherState.State(g) is { Length: > 0 } s) yield return ("download", s);
        if (g.Record.Favorite) yield return ("star", T("Favourite"));
        yield return ("store", state.StoreName(g.Preferred.StoreId));
        if (LauncherState.Played(g) is { Length: > 0 } p) yield return ("hourglass", p);
        yield return ("clock", LauncherState.Last(g, DateTimeOffset.Now));
    }
    public static Border Chip(string icon, string text)
    {
        var t = Ui.Text(text, "small"); t.VerticalAlignment = VerticalAlignment.Center;
        var b = Ui.Glass(Ui.Line(8, new Icon(icon, 17), t), 0); b.Padding = new(13, 7); b.CornerRadius = new(18);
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
        if (nav == Nav.Details) { Host.Push(new GameScreen(_state, _current)); return true; }
        if (nav == Nav.Favorite) { _state.ToggleFavorite(_current); return true; }
        return false;
    }

    public static Button CoverButton(LauncherState state, Game g, double w, double h, Action click)
    {
        var lamp = Sky.Current.Lamp;
        var halo = new Border { BorderBrush = Ui.Brush("Signal"), BorderThickness = new(3), CornerRadius = new(17), Margin = new(-6), BoxShadow = new(new BoxShadow { Blur = 34, Spread = 2, Color = Color.FromArgb(0x80, lamp.R, lamp.G, lamp.B) }) };
        halo.Classes.Add("halo");
        var panel = new Panel { Width = w, Children = { halo, new Cover(g, state.Art, w, h) } };
        if (g.Record.Favorite) panel.Children.Add(new Border { Width = 32, Height = 32, CornerRadius = new(16), Background = new SolidColorBrush(Color.Parse("#B3000008")), Margin = new(8), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = new Icon("star", 17) { Foreground = Ui.Brush("Signal"), HorizontalAlignment = HorizontalAlignment.Center } });
        if (LauncherState.State(g) is { Length: > 0 } s)
        {
            var progress = g.Preferred.DownloadProgress is { } p ? new Border { Height = 5, CornerRadius = new(3), Background = new SolidColorBrush(Color.Parse("#40FFFFFF")), Child = new Border { Background = Ui.Brush("Signal"), CornerRadius = new(3), HorizontalAlignment = HorizontalAlignment.Left, Width = (w - 32) * p } } : null;
            panel.Children.Add(new Border { Background = new SolidColorBrush(Color.Parse("#CC000008")), CornerRadius = new(10), Margin = new(6), Padding = new(10, 7), VerticalAlignment = VerticalAlignment.Top, Child = Ui.Stack(6, Ui.Text(progress is null ? s : T("Downloading"), "small"), progress), MaxWidth = w - 12 });
        }
        var b = Ui.Button(panel, click, "cover");
        Avalonia.Automation.AutomationProperties.SetName(b, g.Title);
        return b;
    }
}
