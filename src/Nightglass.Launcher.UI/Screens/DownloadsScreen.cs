using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Downloads;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>What is downloading now over the game's own picture, what comes next, and where it goes.</summary>
public sealed class DownloadsScreen : Screen
{
    readonly LauncherState _state;
    readonly StackPanel _list = Ui.Stack(12), _side = Ui.Stack(6);
    readonly List<Action> _live = [];
    public override IReadOnlyList<(string, string)> Hints => _state.S.Downloads.Items.Count == 0 ? [("A", T("Select")), ("B", T("Home"))]
        : [("A", T("Options")), ("X", T("Pause or resume")), ("Y", T("Download now")), ("B", T("Home"))];

    public DownloadsScreen(LauncherState state)
    {
        _state = state;
        _list.Margin = new(14, 6, 24, 60);
        var side = Ui.Glass(_side, 12); side.VerticalAlignment = VerticalAlignment.Top; side.Margin = new(0, 6, 0, 14);
        var g = new Grid { ColumnDefinitions = new("*,350"), ColumnSpacing = 10, Margin = new(46, 8, 46, 0) };
        Grid.SetColumn(side, 1);
        g.Children.AddRange([new ScrollViewer { Content = _list }, side]);
        Content = g;
        state.DownloadMoved += Move;
        Rebuild();
    }
    public void Retire() => _state.DownloadMoved -= Move;
    void Move() { foreach (var show in _live) show(); }

    public static string Sign(DownloadItem i) => i.State switch { DownloadState.Running => "download", DownloadState.Waiting => "clock", DownloadState.Paused => "pause", DownloadState.Done => "check", _ => "info" };

    public void Rebuild()
    {
        var focused = _list.Children.Concat(_side.Children).OfType<Button>().FirstOrDefault(b => b.IsFocused)?.Tag as string;
        _live.Clear(); _list.Children.Clear();
        var queue = _state.S.Downloads;
        var items = queue.Items;
        var first = items.FirstOrDefault(i => i.State == DownloadState.Running);
        var next = items.Where(i => i.State != DownloadState.Done && i != first).ToList();
        var done = items.Where(i => i.State == DownloadState.Done).Reverse().ToList();
        if (first is not null) _list.Children.Add(Large(first));
        if (next.Count > 0)
        {
            _list.Children.Add(Ui.Text(first is null ? T("Waiting") : T("Up next"), "group"));
            _list.Children.AddRange(next.Select(Row));
        }
        if (done.Count > 0) { _list.Children.Add(Ui.Text(T("Finished"), "group")); _list.Children.AddRange(done.Select(Row)); }
        if (items.Count == 0) _list.Children.Add(Empty());
        BuildSide(done.Count > 0);
        if (focused is null) return;
        var again = _list.Children.Concat(_side.Children).OfType<Button>().FirstOrDefault(b => b.Tag as string == focused) ?? _list.Children.OfType<Button>().FirstOrDefault();
        if (again is not null) Dispatcher.UIThread.Post(() => again.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
    }

    Control Empty()
    {
        var library = Ui.Button(Ui.IconText("library-big", T("Choose a game")), () => (Host.Top as Frame)?.Show(Frame.Library), "solid");
        library.HorizontalAlignment = HorizontalAlignment.Left; library.Tag = "library";
        var p = Ui.Stack(18, Ui.Text(T("Nothing is downloading"), "heading"), Ui.Paragraph(T("Games in grey are yours but not on this device. Open one and choose Install. It downloads here while you do something else."), 560), library);
        p.Margin = new(0, 60, 0, 0);
        return p;
    }

    /// <summary>The picture of the game, wide, with a shade on which text can be read.</summary>
    Panel Picture(DownloadItem item, int width, int height)
    {
        var game = _state.GameOf(item);
        var p = new Panel { Children = { new Image { Source = NightScene.Get(game?.Key ?? item.GameKey, width, height), Stretch = Stretch.UniformToFill } } };
        if (game is not null) Load(game, p, width);
        return p;
    }
    async void Load(Game game, Panel into, int width) { if ((await _state.Art.BackgroundAsync(game, width) ?? await _state.Art.CoverAsync(game, width)) is { } b) into.Children.Add(new Image { Source = b, Stretch = Stretch.UniformToFill }); }

    static (Border Track, Action<double?> Set) Bar(double height)
    {
        var fill = new Border { Background = Ui.Brush("Signal"), CornerRadius = new(height / 2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        var track = new Border { Height = height, CornerRadius = new(height / 2), Background = new SolidColorBrush(Color.Parse("#40FFFFFF")), Child = fill };
        double part = 0;
        void Fill() => fill.Width = Math.Max(0, track.Bounds.Width * part);
        track.SizeChanged += (_, _) => Fill();
        return (track, f => { part = Math.Clamp(f ?? 0, 0, 1); Fill(); });
    }

    Button Framed(DownloadItem item, Control inside, double radius)
    {
        var halo = new Border { BorderBrush = Ui.Brush("Signal"), BorderThickness = new(3), CornerRadius = new(radius + 5), Margin = new(-6) }; halo.Classes.Add("halo");
        var b = Ui.Button(new Panel { Children = { halo, new Border { Child = inside, CornerRadius = new(radius), ClipToBounds = true, Background = Ui.Brush("Raised") } } }, () => Open(item), "cover", "wide");
        b.Tag = item.Id; b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Margin = new(0, 6);
        Avalonia.Automation.AutomationProperties.SetName(b, $"{item.Title}, {_state.Say(item)}");
        return b;
    }

    Button Large(DownloadItem item)
    {
        var title = Ui.Text(item.Title, "title"); title.FontSize = item.Title.Length > 24 ? 34 : 44; title.LineHeight = title.FontSize * 1.1; title.MaxLines = 2; title.TextWrapping = TextWrapping.Wrap;
        var percent = new TextBlock { FontSize = 44, FontWeight = FontWeight.ExtraBold, Foreground = Ui.Brush("Signal"), VerticalAlignment = VerticalAlignment.Bottom };
        var facts = Ui.Text("", "strong"); var left = Ui.Text("", "strong");
        var (track, set) = Bar(10);
        void Show()
        {
            percent.Text = item.Fraction is { } f ? $"{Math.Floor(f * 100):0}%" : "";
            set(item.Fraction);
            var parts = new List<string>();
            if (item is { Total: { } all, Fraction: { } p }) parts.Add(T("{0} of {1}", LauncherState.Size(all * p), LauncherState.Size(all)));
            if (item.Speed is { } s) parts.Add(T("{0} each second", LauncherState.Size(s)));
            facts.Text = parts.Count > 0 ? string.Join(", ", parts) : item.Fraction is null ? T("Preparing the download") : _state.StoreName(item.StoreId);
            left.Text = item.Left is not { } t ? "" : t.TotalHours >= 1 ? T("{0} h {1} min left", (int)t.TotalHours, t.Minutes) : T("{0} min left", Math.Max(1, (int)Math.Ceiling(t.TotalMinutes)));
        }
        Show(); _live.Add(Show);
        var words = Ui.Stack(12, Ui.Split(title, percent), track, Ui.Split(facts, left)); words.VerticalAlignment = VerticalAlignment.Bottom; words.Margin = new(28, 0, 28, 24);
        var shade = new Border { Background = new LinearGradientBrush { StartPoint = new(0, 1, RelativeUnit.Relative), EndPoint = new(0, 0, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#F2000008"), 0), new(Color.Parse("#A6000008"), .5), new(Color.Parse("#00000008"), 1) } } };
        return Framed(item, new Panel { Height = 290, Children = { Picture(item, 1000, 380), shade, words } }, 24);
    }

    Button Row(DownloadItem item)
    {
        var picture = new Border { Width = 150, Height = 84, ClipToBounds = true, Child = Picture(item, 225, 126) };
        var say = Ui.Text("", "quiet", "small");
        void Show() => say.Text = _state.Say(item) + (item is { State: DownloadState.Paused or DownloadState.Waiting, Fraction: { } f and > 0 } ? $", {Math.Floor(f * 100):0}%" : "");
        Show(); _live.Add(Show);
        var words = Ui.Stack(3, Ui.Text(item.Title, "strong"), say); words.VerticalAlignment = VerticalAlignment.Center;
        var store = Ui.Text(_state.StoreName(item.StoreId), "quiet", "small");
        var right = Ui.Line(16, store, new Icon(Sign(item), 22)); right.Margin = new(0, 0, 22, 0); store.VerticalAlignment = VerticalAlignment.Center;
        var row = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 18 };
        var rest = Ui.Split(words, right); Grid.SetColumn(rest, 1);
        row.Children.AddRange([picture, rest]);
        return Framed(item, row, 16);
    }

    void Open(DownloadItem item)
    {
        if (item.State != DownloadState.Done) Host.Push(new DownloadDialog(_state, item));
        else if (_state.GameOf(item) is { } g) Host.Push(new GameScreen(_state, g));
    }

    void BuildSide(bool finished)
    {
        _side.Children.Clear();
        var settings = _state.S.Settings;
        var drives = _state.Drives();
        var chosen = drives.FirstOrDefault(d => d.Root == settings.DownloadDrive) ?? drives.FirstOrDefault();
        if (chosen is not null)
        {
            var (track, set) = Bar(8);
            set(1 - (double)chosen.Free / chosen.Total);
            var space = Ui.Stack(10, Ui.Text(T("{0} free on {1}", LauncherState.Size(chosen.Free), chosen.Name), "strong"), track); space.Margin = new(14, 12, 14, 14);
            _side.Children.Add(space);
            var where = new ValueRow(T("Download to"), chosen.Name, icon: "folder") { Tag = "drive" };
            where.Click += (_, _) => Host.Push(new PickerDialog(T("Download to"), drives.Select(d => ($"{d.Name}, {T("{0} free", LauncherState.Size(d.Free))}", d == chosen, (Action)(() => { settings.DownloadDrive = d.Root; _state.S.SaveSettings(); Rebuild(); })))));
            _side.Children.Add(where);
        }
        var play = new ValueRow(T("While you play"), settings.DownloadWhilePlaying ? T("Go on") : T("Wait"), icon: "gamepad-2") { Tag = "play" };
        play.Click += (_, _) => { settings.DownloadWhilePlaying ^= true; _state.S.SaveSettings(); _state.S.Downloads.Hold(_state.Busy && !settings.DownloadWhilePlaying); Rebuild(); };
        _side.Children.Add(play);
        if (finished) { var clear = Ui.Button(Ui.IconText("x", T("Clear finished")), _state.S.Downloads.ClearFinished); clear.Tag = "clear"; clear.HorizontalAlignment = HorizontalAlignment.Stretch; _side.Children.Add(clear); }
        var note = Ui.Paragraph(T("Steam uses its own library on that drive, or its first one."), 300); note.Margin = new(14, 8, 14, 12); note.Classes.Add("small");
        _side.Children.Add(note);
    }

    public override void OnShown() => Rebuild();
    public override bool OnNav(Nav nav)
    {
        if (nav is not (Nav.Details or Nav.Favorite) || _list.Children.OfType<Button>().FirstOrDefault(b => b.IsFocused)?.Tag is not string id || _state.S.Downloads.Items.FirstOrDefault(i => i.Id == id) is not { } item) return false;
        if (nav == Nav.Favorite) { if (item.State is DownloadState.Waiting or DownloadState.Paused) _state.S.Downloads.Now(item); }
        else if (item.State is DownloadState.Running or DownloadState.Waiting) _state.S.Downloads.Suspend(item);
        else if (item.State == DownloadState.Paused) _state.S.Downloads.Resume(item);
        else Open(item);
        return true;
    }
}

/// <summary>What can be done with one download.</summary>
public sealed class DownloadDialog : Screen
{
    readonly LauncherState _state;
    readonly DownloadItem _item;
    readonly TextBlock _say = Ui.Text("", "quiet");
    DownloadState _built;
    public override bool IsDialog => true;

    public DownloadDialog(LauncherState state, DownloadItem item)
    {
        (_state, _item) = (state, item);
        Width = 560;
        Build();
        void Moved() { _say.Text = _state.Say(_item); if (_built != _item.State) { if (_item.State == DownloadState.Done && Host.Top == this) Host.Pop(); else { Build(); Dispatcher.UIThread.Post(() => SpatialFocus.Targets(this).FirstOrDefault()?.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded); } } }
        AttachedToVisualTree += (_, _) => { state.DownloadMoved += Moved; };
        DetachedFromVisualTree += (_, _) => state.DownloadMoved -= Moved;
    }

    void Build()
    {
        var (queue, i) = (_state.S.Downloads, _item);
        _built = i.State;
        _say.Text = _state.Say(i);
        (_say.Parent as Panel)?.Children.Remove(_say);
        var name = Ui.Text(i.Title, "heading"); name.TextWrapping = TextWrapping.Wrap; name.MaxLines = 2;
        var rows = Ui.Stack(4);
        void Add(string icon, string text, Action act, bool danger = false) { var b = Ui.Button(Ui.IconText(icon, text), () => { Host.Pop(); act(); }, danger ? ["danger"] : []); b.HorizontalAlignment = HorizontalAlignment.Stretch; rows.Children.Add(b); }
        var game = _state.GameOf(i);
        switch (i.State)
        {
            case DownloadState.Running: Add("pause", T("Pause"), () => queue.Suspend(i)); break;
            case DownloadState.Paused: Add("play", T("Resume"), () => queue.Resume(i)); break;
            case DownloadState.Waiting: Add("download", T("Download now"), () => queue.Now(i)); Add("pause", T("Pause"), () => queue.Suspend(i)); break;
            case DownloadState.Failed:
                if (i.Problem == DownloadProblem.SignIn) Add("log-in", T("Sign in to {0}", _state.StoreName(i.StoreId)), () => _state.SignInFor(i));
                Add("rotate-ccw", T("Try again"), () => queue.Resume(i));
                if (i.Problem is DownloadProblem.NotStarted or DownloadProblem.Other && game is not null && _state.Store(i.StoreId)?.OpenClient(_state.S.StoreHost) is not null) Add("store", T("Install it with the {0} window", _state.StoreName(i.StoreId)), async () => { await queue.RemoveAsync(i); _state.InstallInStore(game); });
                break;
        }
        if (queue.CanMove(i, -1)) Add("arrow-up", T("Move up"), () => queue.Move(i, -1));
        if (queue.CanMove(i, 1)) Add("arrow-down", T("Move down"), () => queue.Move(i, 1));
        Add("trash", i.Update ? T("Stop this update") : T("Cancel this download"), () =>
        {
            if (i.Update || i.Fraction is null or 0) { Remove(); return; }
            Host.Push(new ConfirmDialog(T("Cancel {0}?", i.Title), T("What was downloaded so far is deleted."), (T("Cancel this download"), Remove, true), (T("Keep"), null, false)));
        }, danger: true);
        Content = Ui.Stack(14, name, _say, i is { State: DownloadState.Failed, Problem: DownloadProblem.Other or DownloadProblem.Space, Detail: { Length: > 0 } why } ? Ui.Paragraph(why, 500) : null, rows);

        async void Remove() { await queue.RemoveAsync(i); }
    }
}
