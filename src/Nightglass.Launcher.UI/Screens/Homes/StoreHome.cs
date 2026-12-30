using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Downloads;
using Nightglass.Core.Library;
using Nightglass.Contracts;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>The floor of a video store: shelves with tapes, one shelf for each kind.</summary>
public sealed class StoreHome : HomePage
{
    readonly TextBlock _title = Shop.Caps("", 32, Ui.Brush("Canvas"), -.4), _line = Shop.Caps("", 14.5, Ui.Brush("Mist"), 1.7, FontWeight.Bold);
    readonly Panel _body = new();
    readonly Grid _page = new() { RowDefinitions = new("*,Auto") };
    readonly StackPanel _shelves = Ui.Stack(0);
    readonly Glide _floor = new(horizontal: false);
    readonly List<Button> _tapes = [];
    string? _at;
    double _built;
    double Tall => Math.Clamp((Bounds.Height - 78) / 2 - 58, 170, 250);

    public StoreHome(LauncherState state, Action selected) : base(state, selected)
    {
        _floor.View.Content = _shelves;
        _title.FontFamily = _line.FontFamily = Shop.Letters; _title.MaxWidth = 1100; _title.HorizontalAlignment = _line.HorizontalAlignment = HorizontalAlignment.Left;
        var foot = new Border { Background = new SolidColorBrush(Color.Parse("#B8000000")), Padding = new(56, 10, 56, 2), Child = OnPicture.Bright(Ui.Stack(3, _title, _line)) };
        Grid.SetRow(foot, 1); _page.Children.AddRange([_floor.View, foot]);
        Content = _body;
        SizeChanged += (_, _) => { if (Math.Abs(_built - Tall) > 1) Rebuild(); };
        AttachedToVisualTree += (_, _) => state.DownloadMoved += Describe;
        DetachedFromVisualTree += (_, _) => state.DownloadMoved -= Describe;
        Rebuild();
    }

    public override IReadOnlyList<(string, string)> Hints => Current is null ? base.Hints : [("A", Current.Installed ? T("Rent") : T("Details")), ("X", T("Checkout counter")), ("Y", T("Staff pick")), ("Menu", T("Quick menu"))];

    /// <summary>The names of the aisles, in the order of the launcher's pages.</summary>
    public static string Aisle(int page) => page switch { Frame.Home => T("New releases"), Frame.Library => T("Everything A–Z"), Frame.Downloads => T("Rewind station"), Frame.News => T("Bulletin board"), Frame.Stores => T("Special orders"), _ => T("Membership") };

    public override void Rebuild()
    {
        var had = _floor.View.IsKeyboardFocusWithin; _built = Tall;
        _body.Children.Clear(); _shelves.Children.Clear(); _tapes.Clear();
        if (Total == 0) { Note(null); _body.Children.Add(Empty()); return; }
        _body.Children.Add(_page);
        var all = State.S.Library.Games.Where(g => !g.Record.Hidden).OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        Row("new", $"{T("New releases")} · {T("1-night rental")}", Games(16), fresh: true);
        Row("picks", $"{T("Staff picks")} · {T("Hand-picked by you")}", all.Where(g => g.Record.Favorite).Take(24));
        Row("orders", $"{T("Special orders")} · {T("Ask at the counter")}", all.Where(g => !g.Installed).Take(24));
        Row("all", $"{T("Everything A–Z")} · No Late Fees", all.Take(40), more: all.Count > 40);
        _shelves.Children.Add(new Panel { Height = 40 });
        var again = _tapes.FirstOrDefault(b => Key(b) == _at) ?? _tapes.FirstOrDefault(b => (b.Tag as Game)?.Key == Current?.Key) ?? _tapes[0];
        foreach (var b in _tapes) b.Classes.Set("chosen", b == again);
        Note((Game)again.Tag!); Describe();
        if (had && IsShown) Dispatcher.UIThread.Post(() => again.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
    }
    readonly Dictionary<Button, string> _keys = [];
    string? Key(Button b) => _keys.GetValueOrDefault(b);

    void Row(string shelf, string words, IEnumerable<Game> games, bool fresh = false, bool more = false)
    {
        var list = games.ToList(); if (list.Count == 0) return;
        if (_shelves.Children.Count == 0) _keys.Clear();
        double h = _built, w = Math.Round(h * .635);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 21, Margin = new(62, 30, 62, 0) };
        var glide = new Glide(horizontal: true) { View = { Content = row } };
        var whole = Ui.Stack(0, glide.View, new Shelf(words) { Margin = new(42, -1, 42, 4) });
        foreach (var g in list)
        {
            var b = Tape.Make(State, g, w, h, () => Play(g), fresh);
            _keys[b] = shelf + " " + g.Key;
            b.GotFocus += (_, _) =>
            {
                foreach (var o in _tapes) o.Classes.Set("chosen", o == b);
                _at = Key(b); Choose(g); Describe();
                Dispatcher.UIThread.Post(() => { glide.To(b.Bounds.X - 62 - (w + 21) * 2.4); _floor.To(whole.Bounds.Y - (Bounds.Height - 78 > whole.Bounds.Height * 1.9 ? 0 : 6)); }, DispatcherPriority.Loaded);
            };
            _tapes.Add(b); row.Children.Add(b);
        }
        if (more)
        {
            var text = Ui.Stack(10, new Icon("library-big", 40), Ui.Text(T("All games"), "strong")); foreach (var c in text.Children) c.HorizontalAlignment = HorizontalAlignment.Center; text.VerticalAlignment = VerticalAlignment.Center;
            var b = Ui.Button(text, () => Go(Frame.Library), "solid"); (b.Width, b.Height, b.HorizontalContentAlignment) = (w, h, HorizontalAlignment.Center);
            b.GotFocus += (_, _) => Dispatcher.UIThread.Post(() => glide.To(b.Bounds.X), DispatcherPriority.Loaded);
            row.Children.Add(b);
        }
        _shelves.Children.Add(whole);
    }

    void Describe()
    {
        if (Current is not { } g) return;
        _title.Text = Shop.Loud(g.Title);
        var parts = new List<string> { State.StoreName(g.Preferred.StoreId) };
        if (State.Download(g) is { } d) { parts.Add(Say(g)); if (ProgressPanel.Facts(d) is { Length: > 0 } f) parts.Add(f); }
        else
        {
            if (!g.Installed) parts.Add(T("Not installed")); else if (LauncherState.State(g) is { Length: > 0 } s) parts.Add(s);
            parts.AddRange(Told(g));
        }
        _line.Text = Shop.Loud(string.Join("  •  ", parts));
    }
    /// <summary>How often, when and for how long, as far as it is known.</summary>
    static IEnumerable<string> Told(Game g)
    {
        if (g.Record.Sessions > 0) yield return T("Rented {0}×", g.Record.Sessions);
        yield return g.LastPlayed is null ? T("Never rented") : T("Last rented: {0}", LauncherState.Day(g, DateTimeOffset.Now));
        if (g.Playtime.TotalMinutes >= 1) yield return Time(g.Playtime);
    }
    public static string Time(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes:00} min" : $"{t.TotalMinutes:0} min";

    public override void Rise() { _floor.To(0); _tapes.FirstOrDefault()?.Focus(NavigationMethod.Directional); }
}

/// <summary>A game as a cassette in its case, with the stickers that a store puts on it.</summary>
public static class Tape
{
    static readonly Dictionary<string, (string Short, string Colour)> Labels = new()
    {
        ["steam"] = ("STEAM", "#1B2838"), ["epic"] = ("EPIC", "#313131"), ["gog"] = ("GOG", "#86328A"), ["ea"] = ("EA", "#E8333B"), ["ubisoft"] = ("UBISOFT", "#0A5AE0"), ["xbox"] = ("XBOX", "#107C10"), ["battlenet"] = ("BATTLE.NET", "#0B5FA8"), ["manual"] = ("PC", "#3A3F4A")
    };
    static (string Short, string Colour) Label(string store) => Labels.GetValueOrDefault(store, (Shop.Loud(store), "#3A3F4A"));

    /// <summary>The case itself, without a button around it.</summary>
    public static Panel Case(LauncherState state, Game g, double w, double h, bool fresh = false, bool stickers = true)
    {
        var p = Shop.Paint; var u = w / 128; var item = state.Download(g); var (word, colour) = Label(g.Preferred.StoreId); var grey = !g.Installed;
        var head = new Border { Height = 21 * u, Background = Shop.Brush(grey ? "#3C3F46" : colour), Child = new Border { Padding = new(0, 0, 6 * u, 0), Child = Shop.Caps(word == "PC" ? word : "PC · " + word, 8.6 * u, Brushes.White, .5 * u) } };
        ((TextBlock)((Border)head.Child).Child!).HorizontalAlignment = HorizontalAlignment.Right; ((TextBlock)((Border)head.Child).Child!).MaxWidth = 74 * u;
        DockPanel.SetDock(head, Dock.Top);
        var told = item is not null || !g.Installed || LauncherState.State(g).Length > 0; // a band at the foot must not hide the title
        var cover = new Cover(g, state.Art, w - 10 * u, h - (told ? 51 : 31) * u, grey) { CornerRadius = new(0, 0, 2, 2) };
        DockPanel.SetDock(cover, Dock.Top);
        var inside = new Border { Margin = new(5 * u), ClipToBounds = true, CornerRadius = new(2 * u), Child = new Panel { Children = { new DockPanel { LastChildFill = false, Children = { head, cover } },
            new Border { IsHitTestVisible = false, Background = new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(1, .72, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#4DFFFFFF"), 0), new(Color.Parse("#14FFFFFF"), .33), new(Color.Parse("#00FFFFFF"), .335), new(Color.Parse("#00FFFFFF"), .8), new(Color.Parse("#24FFFFFF"), 1) } } } } } };
        var box = new Border { Background = new SolidColorBrush(Color.Parse("#0C0C10")), CornerRadius = new(5 * u), BorderBrush = new SolidColorBrush(Color.Parse("#40FFFFFF")), BorderThickness = new(1, 1, 0, 0), BoxShadow = new(new BoxShadow { OffsetX = 4 * u, OffsetY = 5 * u, Blur = 10 * u, Color = Color.Parse("#90000000") }), Child = inside };
        var all = new Panel { Width = w, Height = h, ClipToBounds = false, Children = { box } };
        void Stick(Control c, HorizontalAlignment x, VerticalAlignment y, Thickness m, double turn) { (c.HorizontalAlignment, c.VerticalAlignment, c.Margin, c.IsHitTestVisible) = (x, y, m, false); c.RenderTransform = new RotateTransform(turn); all.Children.Add(c); }
        Stick(new Border { Background = Shop.Brush(grey ? "#54585F" : colour), BorderBrush = new SolidColorBrush(Color.Parse("#50FFFFFF")), BorderThickness = new(1), CornerRadius = new(2), Padding = new(5 * u, 2 * u), Child = Shop.Caps(word, 9 * u, Brushes.White, .5 * u) }, HorizontalAlignment.Left, VerticalAlignment.Top, new(-5 * u, 7 * u, 0, 0), -3);
        if (item is not null)
        {
            var text = Shop.Caps("", 9.5 * u, Brushes.White, .8 * u); text.HorizontalAlignment = HorizontalAlignment.Center; text.MaxWidth = w - 18 * u;
            var bar = new LoadingBar(20 * u) { CornerRadius = new(0), Background = new SolidColorBrush(Color.Parse("#D0000008")) };
            void Show()
            {
                var running = item.State == DownloadState.Running; var share = running ? ProgressPanel.Now(state, item).Share : item.Fraction ?? 0;
                (bar.Share, cover.Risen) = (share, item.Fraction ?? 0);
                text.Text = Shop.Loud(!running ? state.Say(item) : share is { } f ? $"{Math.Floor(f * 100):0}%" : T("Preparing"));
            }
            Show();
            var band = new Panel { Children = { bar, new Border { Background = new SolidColorBrush(Color.Parse("#66000000")), Child = text } } };
            band.AttachedToVisualTree += (_, _) => { state.DownloadMoved += Show; Show(); }; band.DetachedFromVisualTree += (_, _) => state.DownloadMoved -= Show;
            Stick(band, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, new(5 * u, 0, 5 * u, 5 * u), 0);
        }
        else if (LauncherState.State(g) is { Length: > 0 } s || !g.Installed)
        {
            var t = Shop.Caps(!g.Installed && g.Preferred.State == InstallState.NotInstalled ? T("Not installed") : LauncherState.State(g), 8.6 * u, Brushes.White, .6 * u); t.HorizontalAlignment = HorizontalAlignment.Center; t.MaxWidth = w - 14 * u; t.Height = 12 * u;
            cover.Risen = g.Preferred.DownloadProgress ?? 0;
            Stick(new Border { Background = new SolidColorBrush(Color.Parse("#C0000008")), Padding = new(3 * u, 4 * u), Child = t }, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, new(5 * u, 0, 5 * u, 5 * u), 0);
        }
        if (!stickers) return all;
        if (fresh && g.Installed && g.LastPlayed is null) Stick(new Burst(Shop.Loud(T("New!")), 44 * u), HorizontalAlignment.Right, VerticalAlignment.Top, new(0, -12 * u, -13 * u, 0), 0);
        else if (g.LastPlayed is not null && Barcode.Shopper(g.Key) % 3 == 0)
        {
            var words = Shop.Caps(T("Be kind rewind"), 6 * u, Brushes.White, 0); words.TextWrapping = TextWrapping.Wrap; words.TextAlignment = TextAlignment.Center; words.MaxLines = 3; words.LineHeight = 6.6 * u; words.TextTrimming = TextTrimming.None;
            Stick(new Border { Width = 34 * u, Height = 34 * u, CornerRadius = new(17 * u), Background = new SolidColorBrush(Color.Parse("#101014")), BorderBrush = Brushes.White, BorderThickness = new(1.4 * u), Padding = new(2 * u), Child = words }, HorizontalAlignment.Right, VerticalAlignment.Top, new(0, 44 * u, -9 * u, 0), -10);
        }
        if (g.Record.Favorite) Stick(new Border { Background = Shop.Brush("#F6E7A8"), Padding = new(7 * u, 3 * u), BoxShadow = new(new BoxShadow { OffsetY = 2, Blur = 4, Color = Color.Parse("#80000000") }), Child = new TextBlock { Text = T("Staff pick!"), FontFamily = new("Segoe Print, Comic Sans MS, cursive"), FontSize = 11 * u, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#B3141C")) } }, HorizontalAlignment.Right, VerticalAlignment.Bottom, new(0, 0, -9 * u, 24 * u), -6);
        return all;
    }

    public static Button Make(LauncherState state, Game g, double w, double h, Action click, bool fresh = false)
    {
        var lamp = Sky.Current.Lamp;
        var rim = new Border { BorderBrush = Ui.Brush("Signal"), BorderThickness = new(3), CornerRadius = new(8), Margin = new(-5), BoxShadow = new(new BoxShadow { Blur = 30, Spread = 3, Color = Color.FromArgb(0xB0, lamp.R, lamp.G, lamp.B) }) }; rim.Classes.Add("halo");
        var shade = new Border { Background = new SolidColorBrush(Color.Parse("#4A000008")), CornerRadius = new(5), IsHitTestVisible = false }; shade.Classes.Add("shade");
        var b = Ui.Button(new Panel { Width = w, Height = h, ClipToBounds = false, Children = { rim, Case(state, g, w, h, fresh), shade } }, click, "cover", "tape");
        b.Tag = g;
        Avalonia.Automation.AutomationProperties.SetName(b, g.Installed ? g.Title : $"{g.Title}, {(state.Download(g) is { } item ? state.Say(item) : T("Not installed"))}");
        return b;
    }
}

/// <summary>Boards under rows of tapes, for a page that has them in lines.</summary>
public sealed class Boards(double first, double pitch) : Control
{
    public override void Render(DrawingContext c)
    {
        var p = Shop.Paint; IBrush top = Shop.Brush(p.ShelfTop), face = Shop.Brush(p.ShelfFace), strip = Shop.Brush(p.Strip); var w = Bounds.Width;
        for (var y = first; y < Bounds.Height - 30; y += pitch) { c.FillRectangle(top, new(0, y, w, 5)); c.FillRectangle(face, new(0, y + 5, w, 9)); c.FillRectangle(strip, new(14, y + 7, w - 28, 5)); }
    }
}
