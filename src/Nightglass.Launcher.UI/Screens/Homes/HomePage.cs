using Avalonia.Controls;
using Avalonia.Layout;
using Nightglass.Contracts;
using Nightglass.Core.Music;
using Nightglass.Core.Library;
using Nightglass.Core.Themes;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>The first page. Each arrangement of a theme has its own, and all of them offer the same things.</summary>
public abstract class HomePage(LauncherState state, Action selected) : Screen
{
    protected LauncherState State => state;
    protected Game? Current { get; private set; }

    public static HomePage Create(LauncherState state, Action selected) => Sky.Current.Theme.Layout switch
    {
        Arrangement.Strip => new ShelfHome(state, selected, atTop: true), Arrangement.Shelf => new ShelfHome(state, selected, atTop: false), Arrangement.Cross => new CrossHome(state, selected),
        Arrangement.Blocks => new BlocksHome(state, selected), Arrangement.Mosaic => new MosaicHome(state, selected), Arrangement.Blades => new BladesHome(state, selected),
        Arrangement.Orb => new OrbHome(state, selected), Arrangement.Flow => new FlowHome(state, selected), Arrangement.Scores => new ScoresHome(state, selected),
        Arrangement.Map => new MapHome(state, selected), Arrangement.Cases => new CasesHome(state, selected), Arrangement.Store => new StoreHome(state, selected), _ => new HomeScreen(state, selected)
    };

    public override IReadOnlyList<(string, string)> Hints => Current is null ? [("A", T("Select")), ("Menu", T("Quick menu"))] :
        [("A", Current.Installed ? T("Play") : T("Details")), ("X", T("More")), ("Y", Current.Record.Favorite ? T("Remove favourite") : T("Add favourite")), ("Menu", T("Quick menu"))];

    public virtual void ShowBehind() => state.ShowBehind(Current is null || state.SceneOnHome ? null : Current, Current is null || state.SceneOnHome ? Quiet ? View.Calm : View.Sky : View.Home);
    /// <summary>True while a list lies over the background.</summary>
    protected virtual bool Quiet => false;
    /// <summary>Writes the page again after the library or a download changed.</summary>
    public abstract void Rebuild();
    /// <summary>B on the first page: back to where it begins.</summary>
    public virtual void Rise() { }

    protected void Choose(Game? g) { Current = g; selected(); ShowBehind(); }
    protected void Note(Game? g) => Current = g;
    protected void Go(int page) => (Host.Top as Frame)?.Show(page);
    protected void Play(Game g) => state.PlayOrOpen(g, Host);
    protected void Open(Game g) { Sounds.Play(Cue.Open); Host.Push(new GameScreen(state, g)); }
    protected bool IsShown => TopLevel.GetTopLevel(this) is not null && IsVisible && Host?.Top is Frame { Page: Frame.Home };
    protected int Total => state.S.Library.Games.Count(g => !g.Record.Hidden);

    /// <summary>Home is for what can be started: everything else is in the Library, and what is on its way is in Downloads.</summary>
    protected IEnumerable<Game> Here => state.S.Library.Games.Where(g => g.Installed && !g.Record.Hidden);
    /// <summary>A game that is being updated comes first, so that it can be watched. Then what was played last, then favourites, then what still waits to be started.</summary>
    protected List<Game> Games(int most = 20) => Here.OrderByDescending(g => state.Download(g)?.State == Core.Downloads.DownloadState.Running)
        .ThenByDescending(g => state.Download(g) is not null).ThenByDescending(g => g.LastPlayed ?? DateTimeOffset.MinValue).ThenByDescending(g => g.Record.Favorite).ThenBy(g => g.Title).Take(most).ToList();

    /// <summary>One line on how things stand with a game.</summary>
    protected string Say(Game g) => state.Download(g) is { } d ? (d.Fraction is { } f && d.State == Core.Downloads.DownloadState.Running ? $"{state.Say(d)} {Math.Floor(f * 100):0}%" : state.Say(d))
        : !g.Installed ? T("Not installed") : LauncherState.State(g) is { Length: > 0 } s ? s : $"{state.StoreName(g.Preferred.StoreId)}, {LauncherState.Day(g, DateTimeOffset.Now)}";

    public override bool OnNav(Nav nav)
    {
        if (Current is null) return false;
        if (nav == Nav.Details) { Open(Current); return true; }
        if (nav == Nav.Favorite) { state.ToggleFavorite(Current); return true; }
        return false;
    }

    /// <summary>What to do while Home has no game: choose one of the library, or a store as long as the library is empty too.</summary>
    protected (string Icon, string Name, string Title, string Text, Action Go) Invite => Total > 0
        ? ("library-big", T("Open the library"), T("Nothing is installed yet"), T("Choose a game in your library and install it. It appears here as soon as it is ready to play."), () => Go(Frame.Library))
        : ("store", T("Choose your stores"), T("Your games will appear here"), T("Add the stores you use, sign in once, and everything you install shows up in one library."), () => Go(Frame.Stores));

    /// <summary>What Home says while it has no game.</summary>
    protected Control Empty()
    {
        var start = Invite; var owns = Total > 0;
        var stores = state.S.Stores.Where(s => s.IsPresent(state.S.StoreHost)).ToList();
        var buttons = Ui.Stack(10, Ui.Button(Ui.IconText(start.Icon, start.Name), start.Go, "solid"),
            owns ? Ui.Button(Ui.IconText("download", T("Downloads")), () => Go(Frame.Downloads), "solid") : Ui.Button(Ui.IconText("wifi", T("Connect to Wi-Fi")), () => Host.Push(new WifiScreen(state)), "solid"),
            Ui.Button(Ui.IconText("monitor", T("Go to Desktop Mode")), () => state.Send(new SwitchModeRequest(OperatingMode.Desktop)), "solid"));
        foreach (var b in buttons.Children.OfType<Button>()) b.HorizontalContentAlignment = HorizontalAlignment.Left;
        buttons.Width = 420; buttons.HorizontalAlignment = HorizontalAlignment.Left;
        var p = Ui.Stack(20, Ui.Text(start.Title, "title"), Ui.Paragraph(owns || stores.Count == 0
            ? start.Text
            : T("Install something in one of your stores and it appears here by itself."), 560), buttons);
        ((Control)p.Children[0]).MaxWidth = 640; ((Control)p.Children[0]).HorizontalAlignment = HorizontalAlignment.Left;
        p.Margin = new(56, 0, 56, 40); p.VerticalAlignment = VerticalAlignment.Center;
        return p;
    }

    /// <summary>An entry of a menu: a sign or a cover, its name, and a line below it.</summary>
    protected Button Entry(string icon, string name, string? detail, Action go, Game? game = null, double picture = 62, double text = 25)
    {
        Control sign = game is null ? new Icon(icon, picture * .62) { Margin = new(picture * .19, 0) } : new Cover(game, state.Art, picture, picture, grey: !game.Installed) { CornerRadius = Sky.Round(picture * .14) };
        var title = Ui.Text(name, "strong"); title.FontSize = text; title.MaxWidth = 620;
        var words = Ui.Stack(1, title); words.VerticalAlignment = VerticalAlignment.Center;
        if (detail is { Length: > 0 }) { var d = Ui.Text(detail, "quiet", "small"); d.MaxWidth = 620; words.Children.Add(d); }
        var b = Ui.Button(Ui.Line(20, sign, words), go, "bare");
        b.Tag = game; b.Height = picture + 8;
        Avalonia.Automation.AutomationProperties.SetName(b, detail is { Length: > 0 } ? $"{name}, {detail}" : name);
        return b;
    }

    /// <summary>The other pages, for menus that list them.</summary>
    protected static readonly (string Icon, Func<string> Name, int Page)[] Pages =
        [("library-big", () => T("Library"), Frame.Library), ("download", () => T("Downloads"), Frame.Downloads), ("newspaper", () => T("News"), Frame.News), ("store", () => T("Stores"), Frame.Stores), ("settings", () => T("Settings"), Frame.Settings)];
    protected string PageDetail(int page) => page switch
    {
        Frame.Library => T("{0} games", Total), Frame.Downloads => state.S.Downloads.Active is { } a ? $"{a.Title}, {state.Say(a)}" : "", Frame.Stores => string.Join(", ", state.S.Stores.Where(s => s.IsPresent(state.S.StoreHost)).Select(s => s.DisplayName)), _ => ""
    };
}
