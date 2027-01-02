using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nightglass.Contracts;
using Nightglass.Core.Device;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Input;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Controls;
using Nightglass.Launcher.UI.Screens;
namespace Nightglass.Launcher.UI;

/// <summary>
/// Everything one can go to, in one column at the left. During a game the game stands on top, with its own panel beside it.
/// Its colours are the same in every theme, because it can lie over any game.
/// </summary>
sealed class MainMenuScreen : Screen
{
    static SolidColorBrush Paint(string colour) => new(Color.Parse(colour));
    readonly LauncherState _st;
    readonly QuickMenuWindow _w;
    readonly StackPanel _column = Ui.Stack(0);
    readonly Button _search;
    readonly ContentControl _side = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch }, _view = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    readonly Button? _game;
    readonly Button _power;
    readonly (string Title, Game? Known, Action<bool> Stop)? _played;
    Button? _first, _owner;
    public override Button? Opening => _first;

    public MainMenuScreen(LauncherState st, QuickMenuWindow w, bool power)
    {
        (_st, _w) = (st, w);
        _played = w.Played();
        var done = st.S.Settings.SetupDone;
        if (_played is { } played) { _game = GameRow(played.Title, played.Known); _column.Children.Add(_game); }
        Button Row(string icon, string text, Action go, Control? right = null) { var b = Ui.Button(right is null ? Ui.IconText(icon, text, 24) : Ui.Split(Ui.IconText(icon, text, 24), right), go, "deck"); ((StackPanel)(right is null ? b.Content! : ((Grid)b.Content!).Children[0])).Spacing = 20; AutomationProperties.SetName(b, text); _column.Children.Add(b); return b; }
        Button Page(string icon, string text, int page) => Row(icon, text, () => w.Go(page));
        Button? home = null;
        if (done)
        {
            home = Page("house", T("Home"), Frame.Home);
            Page("layout-grid", T("Library"), Frame.Library);
            Page("tag", T("Store"), Frame.Stores);
            Row("users", T("Friends & Chat"), () => Friends.Open(st, w, Host));
            Row("image", T("Media"), () => w.Go(null, h => h.Push(new MediaScreen(st))));
            Row("hard-drive", T("Storage"), () => w.Go(null, h => h.Push(new StorageScreen(st))));
            Row("download", T("Downloads"), () => w.Go(Frame.Downloads), Progress());
            Page("settings", T("Settings"), Frame.Settings);
        }
        _power = Row("power", T("Power"), () => { Show(PowerPanel(), _power!, enter: true); });

        _search = Ui.Button(new Icon("search", 22), () => w.Go(Frame.Library, h => (h.Top as Frame)?.Search()), "deck");
        _search.Padding = new(12, 0); _search.BorderThickness = default; _search.MinHeight = 44; _search.IsVisible = done; AutomationProperties.SetName(_search, T("Search your library"));
        foreach (var b in _column.Children.OfType<Button>()) b.GotFocus += (_, _) => { if (b == _game) Show(GamePanel(), b, enter: false); else if (_owner is { } o && o != b) Close(); };

        var battery = st.S.System.Battery;
        var right = Ui.Line(20, _search, Signal(), battery is null ? null : Ui.Line(8, Small($"{battery.Percent}%"), new BatterySign(battery, 22) { Ink = Brushes.White }), Small(DateTime.Now.ToString("t")), Face());
        right.HorizontalAlignment = HorizontalAlignment.Right; right.Margin = new(0, 0, 22, 0);
        foreach (var c in right.Children) c.VerticalAlignment = VerticalAlignment.Center;
        var top = new Border { Background = Brushes.Black, Height = 48, Child = right };
        var pill = new Border { Background = Brushes.White, CornerRadius = new(13), Height = 26, Padding = new(12, 0), Child = new TextBlock { Text = Product.Name, Foreground = Brushes.Black, FontSize = 14, FontWeight = FontWeight.ExtraBold, LetterSpacing = 1, VerticalAlignment = VerticalAlignment.Center } };
        Control Key(string letter, string text, Action go) { var line = Ui.Line(9, new Border { Width = 28, Height = 28, CornerRadius = new(14), Background = Brushes.White, Child = new TextBlock { Text = letter, Foreground = Brushes.Black, FontSize = 16, FontWeight = FontWeight.ExtraBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } }, Small(text)); line.Background = Brushes.Transparent; line.PointerPressed += (_, e) => { e.Handled = true; go(); }; return line; }
        var foot = Ui.Split(Ui.Line(12, pill, Small(T("Menu"))), Ui.Line(26, Key("A", T("Select"), () => Host.Navigate(Nav.Accept)), Key("B", T("Back"), () => Host.Navigate(Nav.Back)))); foot.Margin = new(22, 0);
        var bottom = new Border { Background = Brushes.Black, Height = 48, Child = foot };

        // What lies behind is dimmed. A touch there closes the menu.
        var dim = new Border { Background = Paint("#A6000000") }; dim.PointerPressed += (_, _) => w.CloseMenu();
        var middle = new Grid { ColumnDefinitions = new("330,Auto,Auto,*") };
        var column = new Border { Background = Paint("#F70E141B"), Padding = new(0, 14), Child = new ScrollViewer { Content = _column } };
        Grid.SetColumnSpan(dim, 4); Grid.SetColumn(_side, 1); Grid.SetColumn(_view, 2);
        middle.Children.AddRange([dim, column, _side, _view]);
        var dock = new DockPanel();
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(bottom, Dock.Bottom);
        dock.Children.AddRange([top, bottom, middle]);
        TextElement.SetForeground(dock, Brushes.White);
        Content = dock;

        _first = home ?? _power;
        if (_game is not null && !power) { Show(GamePanel(), _game, enter: false); _first = Inside(); }
        else if (power) { Show(PowerPanel(), _power, enter: false); _first = Inside(); }
    }

    static TextBlock Small(string text) => new() { Text = text, FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
    Button? Inside() => (((_side.Content as Border)?.Child as DockPanel)?.Children.OfType<ScrollViewer>().FirstOrDefault()?.Content as StackPanel)?.Children.OfType<Button>().FirstOrDefault();

    Control Signal() { var i = new Icon("wifi", 22) { Foreground = Brushes.White, Opacity = _st.S.System.Online ? 1 : .35 }; AutomationProperties.SetName(i, _st.S.System.Online ? T("Connected to the internet") : T("Not connected to the internet")); return i; }
    /// <summary>The first letter of the user's name in Windows.</summary>
    static Control Face() => new Border { Width = 34, Height = 34, CornerRadius = new(6), Background = Paint("#2A475E"), Child = new TextBlock { Text = Environment.UserName is { Length: > 0 } n ? n[..1].ToUpperInvariant() : "?", FontSize = 19, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };

    Control Progress()
    {
        var text = Ui.Text("", "quiet"); text.VerticalAlignment = VerticalAlignment.Center;
        void Tell() { var queue = _st.S.Downloads; text.Text = queue.Active is { } now ? ProgressPanel.Now(_st, now).Share is { } f ? $"{Math.Floor(f * 100):0}%" : T("Starting") : queue.Items.Count(i => i.State is not Core.Downloads.DownloadState.Done) is var n and > 0 ? n.ToString() : ""; }
        AttachedToVisualTree += (_, _) => { _st.DownloadMoved += Tell; Tell(); };
        DetachedFromVisualTree += (_, _) => _st.DownloadMoved -= Tell;
        Tell();
        return text;
    }

    Button GameRow(string title, Game? known)
    {
        var art = new Border { Width = 36, Height = 36, CornerRadius = new(4), ClipToBounds = true, Background = Paint("#243040"), Child = new Icon("gamepad-2", 22) { HorizontalAlignment = HorizontalAlignment.Center } };
        if (known is not null) Load(art, known, cover: true, 96);
        var name = new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeight.Bold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 222 };
        var b = Ui.Button(Ui.Line(14, art, name), () => { if (_owner != _game) Show(GamePanel(), _game!, enter: true); else Inside()?.Focus(NavigationMethod.Directional); }, "deck");
        b.MinHeight = 68; b.Margin = new(0, 0, 0, 8); AutomationProperties.SetName(b, title);
        return b;
    }
    async void Load(Border place, Game g, bool cover, int width)
    {
        try { if (await (cover ? _st.Art.CoverAsync(g, width) : _st.Art.BackgroundAsync(g, width)) is { } picture) { place.Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill }; if (cover) place.Child = null; } }
        catch (Exception e) { _st.S.Log($"Picture of {g.Title}: {e.Message}"); }
    }

    // ---- The second panel ----
    void Show(Control panel, Button owner, bool enter)
    {
        if (_owner == owner && _side.Content is not null) { if (enter) Inside()?.Focus(NavigationMethod.Directional); return; }
        _owner?.Classes.Remove("chosen"); _owner = owner; owner.Classes.Add("chosen");
        _side.Content = panel; _view.Content = owner == _game ? Buttons() : null;
        if (!enter) return;
        _side.UpdateLayout(); Inside()?.Focus(NavigationMethod.Directional);
    }
    void Close() { _owner?.Classes.Remove("chosen"); _owner = null; _side.Content = _view.Content = null; }
    static Control Panel(Control head, params Button?[] rows)
    {
        var dock = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.AddRange([head, new ScrollViewer { Content = Ui.Stack(0, rows) }]);
        return new Border { Width = 380, Margin = new(44, 0, 0, 0), Background = Paint("#FA12171E"), Child = dock };
    }
    Button Item(string text, Action go) { var b = Ui.Button(text, go, "deck"); b.MinHeight = 54; return b; }

    Control PowerPanel()
    {
        var gaming = _st.Mode == OperatingMode.Gaming;
        var head = new TextBlock { Text = T("Power"), FontSize = 32, FontWeight = FontWeight.ExtraBold, Margin = new(32, 30, 32, 20) };
        Button Do(string text, string title, PowerAction action) => Item(text, () => PowerDialog.Ask(_st, Host, title, action, text, _w.HideOnly));
        return Panel(head, Do(T("Sleep"), T("Sleep?"), PowerAction.Sleep), Do(T("Restart"), T("Restart?"), PowerAction.Restart), Do(T("Shut down"), T("Shut down?"), PowerAction.ShutDown),
            Item(gaming ? T("Switch to Desktop Mode") : T("Return to Gaming Mode"), () => { _w.HideOnly(); _st.Send(new SwitchModeRequest(gaming ? OperatingMode.Desktop : OperatingMode.Gaming)); }));
    }

    Control GamePanel()
    {
        var (title, known, stop) = _played!.Value;
        // The game's own picture, darker towards the rows, with its name on it.
        var picture = new Border { Background = Paint("#232B35") };
        if (known is not null) Load(picture, known, cover: false, 760);
        var name = new TextBlock { Text = title, FontSize = 30, FontWeight = FontWeight.ExtraBold, TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(24, 0, 24, 22) };
        var shade = new Border { Background = new LinearGradientBrush { StartPoint = RelativePoint.TopLeft, EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#4012171E"), 0), new(Color.Parse("#B012171E"), .55), new(Color.Parse("#FF12171E"), 1) } } };
        var head = new Panel { Height = 210, Children = { picture, shade, name } };
        return Panel(head, Item(T("Resume game"), _w.Resume), Item(T("Controller settings"), () => _w.Go(null, h => h.Push(new ButtonsScreen(_st)))),
            known is null ? null : Item(T("View game details"), () => _w.Go(null, h => h.Push(new GameScreen(_st, known)))),
            Item(T("Achievements"), () => GameWeb.Achievements(_st, _w, title, known)), Item(T("Guides"), () => GameWeb.Guides(_st, _w, title, known)),
            Item(T("Exit game"), () => Host.Push(new ConfirmDialog(T("Exit {0}?", title), T("Save your progress in the game first."), (T("Exit"), () => { _w.CloseMenu(); stop(false); }, false), (T("Force it to close"), () => { _w.CloseMenu(); stop(true); }, true), (T("Cancel"), null, false)))));
    }

    /// <summary>What the buttons beside the screen do, in the place where such menus show the controller.</summary>
    Control Buttons()
    {
        var rows = Ui.Stack(16, new Icon("gamepad-2", 72) { HorizontalAlignment = HorizontalAlignment.Left, Foreground = Paint("#9FB2C4") });
        foreach (var (keys, does) in ButtonsScreen.Overview(_st))
            rows.Children.Add(Ui.Stack(2, new TextBlock { Text = keys, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Paint("#9FB2C4") }, new TextBlock { Text = does, FontSize = 18, TextWrapping = TextWrapping.Wrap }));
        return new Border { Width = 320, Margin = new(44, 40, 0, 0), Child = rows };
    }

    public override bool OnNav(Nav nav)
    {
        var inside = _side.IsKeyboardFocusWithin;
        if (nav is Nav.Back or Nav.Left && inside && _owner is { } o) { o.Focus(NavigationMethod.Directional); return true; }
        if (nav == Nav.Right && !inside) { if (_side.Content is not null && !_search.IsFocused) Inside()?.Focus(NavigationMethod.Directional); return true; }
        if (nav is Nav.Left or Nav.Right) return true;
        if (nav == Nav.Menu) { _w.CloseMenu(); return true; }
        if (nav is not (Nav.Up or Nav.Down)) return false;
        if (_search.IsFocused) { if (nav == Nav.Down) _column.Children.OfType<Button>().First().Focus(NavigationMethod.Directional); return true; }
        if (!SpatialFocus.Move(inside ? _side : _column, nav) && nav == Nav.Up && !inside && _search.IsVisible) _search.Focus(NavigationMethod.Directional);
        return true;
    }
}

/// <summary>Achievements and guides. Steam's own pages where the game is from Steam, otherwise a search on the web.</summary>
static class GameWeb
{
    static string? Steam(Game? g) => g?.Sources.FirstOrDefault(s => s.StoreId == "steam" && s.GameId.Length > 0 && s.GameId.All(char.IsAsciiDigit))?.GameId;
    static string Find(string title, string what) => "https://duckduckgo.com/?q=" + Uri.EscapeDataString($"{title} {what}");

    public static void Guides(LauncherState st, QuickMenuWindow w, string title, Game? g)
    {
        if (!st.S.System.Online) { st.Tell(T("Connect to the internet first.")); w.Go(null, null); return; }
        w.Go(null, _ => Page(st, T("Guides"), Steam(g) is { } id ? $"https://steamcommunity.com/app/{id}/guides/" : Find(title, "guide")));
    }
    public static void Achievements(LauncherState st, QuickMenuWindow w, string title, Game? g)
    {
        var id = Steam(g);
        if (id is not null && Core.Stores.SteamAchievements.Read(st.S.StoreHost, id) is { Count: > 0 } all) { w.Go(null, h => h.Push(new AchievementsScreen(st, title, all))); return; }
        if (!st.S.System.Online) { st.Tell(T("Connect to the internet first.")); w.Go(null, null); return; }
        w.Go(null, _ => Page(st, T("Achievements"), id is not null ? $"https://steamcommunity.com/stats/{id}/achievements" : Find(title, "achievements")));
    }
    /// <summary>A web page inside the launcher, shown by Windows' own browser part in a program of its own.</summary>
    public static void Page(LauncherState st, string name, string address) => st.Visit(new Guest("page", name), new(LaunchKind.Executable, LauncherState.SignInProgram, "page " + address, ProcessRoot: LauncherState.SignInProgram));
}

/// <summary>Another program that is shown inside the launcher like a store, but has no games.</summary>
sealed class Guest(string id, string name) : IStoreProvider
{
    public string Id => id; public string DisplayName => name;
    public bool IsPresent(IStoreHost host) => true;
    public IEnumerable<StoreGame> FindInstalledGames(IStoreHost host) => [];
    public LaunchSpec? OpenClient(IStoreHost host) => null;
}

public sealed class AchievementsScreen : Screen
{
    public AchievementsScreen(LauncherState st, string title, IReadOnlyList<Core.Stores.Achievement> all)
    {
        var rows = Ui.Stack(8);
        foreach (var a in all)
        {
            var sign = new Border { Width = 60, Height = 60, CornerRadius = new(8), ClipToBounds = true, Background = Ui.Brush("Raised"), Child = new Icon(a.Reached ? "trophy" : "lock", 26) { HorizontalAlignment = HorizontalAlignment.Center } };
            if (a.Picture is { } url && st.S.Settings.DownloadArtwork) Load(sign, url);
            var words = Ui.Stack(2, Ui.Text(a.Name, "strong"), a.Text == "" ? null : Ui.Text(a.Text, "quiet", "small")); words.VerticalAlignment = VerticalAlignment.Center;
            var b = Ui.Button(Ui.Split(Ui.Line(18, sign, words), Ui.Text(a.When is { } t ? t.LocalDateTime.ToString("d") : a.Reached ? T("Reached") : T("Not reached yet"), "quiet", "small")), () => { }); // takes the focus, so that the list moves along
            b.Padding = new(14, 8); if (!a.Reached) b.Opacity = .7;
            rows.Children.Add(b);
        }
        var head = Ui.Stack(4, Ui.Text(T("Achievements"), "heading"), Ui.Text($"{title}: {T("{0} of {1}", all.Count(a => a.Reached), all.Count)}", "quiet")); head.Margin = new(56, 32, 56, 18);
        var dock = new DockPanel(); DockPanel.SetDock(head, Dock.Top);
        rows.Margin = new(42, 0, 56, 30); rows.MaxWidth = 1000; rows.HorizontalAlignment = HorizontalAlignment.Left; rows.MinWidth = 900;
        dock.Children.AddRange([head, new ScrollViewer { Content = rows }]);
        Content = dock;
        async void Load(Border place, string url) { if (await st.Art.PictureAsync(url, 96) is { } p) { place.Background = new ImageBrush(p) { Stretch = Stretch.UniformToFill }; place.Child = null; } }
    }
    public override IReadOnlyList<(string, string)> Hints => [("B", T("Back"))];
}

/// <summary>The friends menu opens Discord. LAUNCHR works just as well without it.</summary>
public static class Friends
{
    /// <summary>Whether Discord is there, and how it starts, where it does not come as it does on Windows.</summary>
    public static (Func<bool> Installed, LaunchSpec Start)? Elsewhere { get; set; }
    static string Folder(LauncherState st) => Path.Combine(st.S.StoreHost.LocalAppData, "Discord");
    static string Starter(LauncherState st) => Path.Combine(Folder(st), "Update.exe");
    public static bool Installed(LauncherState st) => Elsewhere?.Installed() ?? File.Exists(Starter(st));
    static bool _installing;

    internal static void Open(LauncherState st, QuickMenuWindow w, ScreenHost host)
    {
        if (Installed(st))
        {
            var launch = Elsewhere?.Start ?? new LaunchSpec(LaunchKind.Executable, Starter(st), "--processStart Discord.exe", Folder(st), Folder(st));
            if (st.Mode == OperatingMode.Desktop) { w.HideOnly(); st.Send(new OpenStoreRequest("Discord", launch)); }
            else w.Go(null, _ => st.Visit(new Guest("discord", "Discord"), launch));
            return;
        }
        if (_installing) { host.Push(new ConfirmDialog("Discord", T("Discord is being installed. LAUNCHR tells you when it is ready."), (T("Done"), null, false))); return; }
        host.Push(new ConfirmDialog(T("Connect Discord?"), T("Friends and chat use Discord. It is optional, and everything else works without it. Install it now? You sign in on Discord's own page."), (T("Install Discord"), () => Install(st), false), (T("Not now"), null, false)));
    }
    static async void Install(LauncherState st)
    {
        if (!st.S.System.Online) { st.Tell(T("Connect to the internet first.")); return; }
        _installing = true; st.Tell(T("Installing Discord"));
        StoreInstallResult r;
        try { r = await st.S.Installer.DiscordAsync(); } catch (Exception e) { st.S.Log("Discord: " + e); r = StoreInstallResult.SomeFailed; }
        _installing = false;
        st.Tell(r == StoreInstallResult.Done || Installed(st) ? T("Discord is ready. Open it with Friends & Chat.") : r == StoreInstallResult.NotReady ? T("Windows' package manager is not ready yet. Try again later.") : T("Discord could not be installed. Try again later."));
    }
}
