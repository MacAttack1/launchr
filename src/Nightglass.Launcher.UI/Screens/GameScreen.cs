using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Nightglass.Contracts;
using Nightglass.Core.Downloads;
using Nightglass.Core.Library;
using Nightglass.Core.Performance;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>Everything about one game over its own picture: play, numbers, screenshots and news.</summary>
public sealed class GameScreen : Screen
{
    readonly LauncherState _state;
    readonly string _key;
    readonly StackPanel _chips = Ui.Line(10), _more = Ui.Stack(26);
    readonly TextBlock _about = Ui.Paragraph("", 640);
    readonly StatsBar _stats = new();
    readonly ProgressPanel _progress;
    readonly Button _play, _favorite;
    readonly TextBlock _favoriteText;
    public override IReadOnlyList<(string, string)> Hints => [("A", T("Select")), ("Y", T("Favourite")), ("B", T("Back"))];

    public GameScreen(LauncherState state, Game game)
    {
        (_state, _key) = (state, game.Key);
        _progress = new(state, _stats);
        var title = Ui.Text(game.Title, "title"); title.MaxLines = 2; title.MaxWidth = 860; title.HorizontalAlignment = HorizontalAlignment.Left;
        title.FontSize = game.Title.Length > 26 ? 54 : 74; title.LineHeight = title.FontSize * 1.06;
        _about.MaxLines = 4; _about.LineHeight = 28; _about.Foreground = Ui.Brush("Canvas");
        _play = Ui.Button(Ui.IconText("play", T("Play")), () =>
        {
            if (Current is not { } g) return;
            if (_state.Download(g) is { } item) Host.Push(new DownloadDialog(_state, item));
            else if (g.Installed && !_state.MustUpdate(g)) _state.Play(g);
            else _state.Install(g);
        }, "play");
        _play.MinWidth = 230; _play.HorizontalContentAlignment = HorizontalAlignment.Center;
        _play.Background = new SolidColorBrush(NightScene.For(game.Key).Glow);
        var star = Ui.IconText("star", ""); _favoriteText = (TextBlock)star.Children[1];
        _favorite = Ui.Button(star, Favorite, "solid", "round");
        var manage = Ui.Button(Ui.IconText("sliders-horizontal", T("Manage")), () => Host.Push(new ManageDialog(_state, _key)), "solid", "round");
        var buttons = Ui.Line(14, _play, _favorite, manage); buttons.Margin = new(0, 8, 0, 8);
        var top = Ui.Stack(18, title, _chips, _about, buttons, _stats, _progress);
        top.Margin = new(60, 0, 60, 34); top.VerticalAlignment = VerticalAlignment.Bottom;
        // The first view ends a little above the edge, so the next part is seen to continue below.
        var first = new Panel { MinHeight = 612, Children = { top } };
        var all = new StackPanel { Children = { first, _more, new Panel { Height = 40 } } };
        Content = new ScrollViewer { Content = all };
        AttachedToVisualTree += (_, _) => { state.Changed += OnChanged; state.DownloadMoved += ShowButton; ShowButton(); };
        DetachedFromVisualTree += (_, _) => { state.Changed -= OnChanged; state.DownloadMoved -= ShowButton; };
        Fill();
        Tint(game);
        Load(game);
    }

    // Records are shared objects, but the entry itself is replaced on every refresh.
    Game? Current => _state.S.Library.Games.FirstOrDefault(g => g.Key == _key);
    void OnChanged() => Dispatcher.UIThread.Post(Fill);
    void Favorite() { if (Current is { } g) _state.ToggleFavorite(g); }
    public override void OnShown() { if (Current is { } g) _state.ShowBehind(g, View.Full); }
    public override bool OnNav(Nav nav) { if (nav != Nav.Favorite) return false; Favorite(); return true; }

    void Fill()
    {
        if (Current is not { } g) { _about.Text = T("This game is no longer installed."); _play.IsEnabled = _favorite.IsEnabled = false; return; }
        ShowButton();
        _favoriteText.Text = g.Record.Favorite ? T("Remove favourite") : T("Add favourite");
        if (_about.Text is null or "") _about.Text = g.Description;
        _about.IsVisible = _about.Text is { Length: > 0 };
        _stats.Show(_state, g);
        _progress.Show(g);
        if (_chips.Children.Count == 0 && g.Preferred.ControllerSupport is { } c) _chips.Children.Add(HomeScreen.Chip("gamepad-2", T("Controller: {0}", c)));
        _chips.IsVisible = _chips.Children.Count > 0;
    }

    /// <summary>The large button says what happens next: play, install, or how far the download is.</summary>
    void ShowButton()
    {
        if (Current is not { } g) return;
        var (icon, text) = _state.Download(g) is { } item ? (DownloadsScreen.Sign(item), _state.Say(item))
            : _state.MustUpdate(g) ? ("download", T("Update")) : g.Installed ? ("play", T("Play")) : ("download", g.Preferred.State == InstallState.Downloading ? LauncherState.State(g) : T("Install"));
        if (_play.Content is StackPanel { Children: [_, TextBlock now] } && _shown == icon) { now.Text = text; return; }
        (_shown, _play.Content) = (icon, Ui.IconText(icon, text));
    }
    string? _shown;

    async void Tint(Game g) => _play.Background = new SolidColorBrush(await _state.Art.AccentAsync(g));

    async void Load(Game g)
    {
        if (await _state.S.Info.DetailsAsync(g, L.Current.Steam) is { } info)
        {
            if (info.Description is { } d) { _about.Text = d; _about.IsVisible = true; }
            var facts = new List<(string, string)>();
            if (info.Genres.Count > 0) facts.Add(("layers", string.Join(", ", info.Genres)));
            if (info.Released is { Length: > 0 } r) facts.Add(("clock", r));
            if (info.Score is { } s) facts.Add(("gauge", $"Metacritic {s}"));
            for (var i = 0; i < facts.Count; i++) _chips.Children.Insert(i, HomeScreen.Chip(facts[i].Item1, facts[i].Item2));
            _chips.IsVisible = _chips.Children.Count > 0;
            if (info.Pictures.Count > 0) _more.Children.Insert(0, Pictures(info.Pictures));
        }
        var news = await _state.S.Info.NewsAsync(g);
        if (news.Count > 0) { var cards = NewsCard.Column(_state, Host, news, _ => g); cards.Margin = new(60, 0); _more.Children.Add(Section(T("News"), cards)); }
    }

    static StackPanel Section(string name, Control body) { var t = Ui.Text(name, "group"); t.Margin = new(60, 0); return Ui.Stack(12, t, body); }

    Control Pictures(IReadOnlyList<Picture> pictures)
    {
        var row = Ui.Line(16); row.Margin = new(60, 10);
        var strip = new Glide(horizontal: true) { View = { Content = row } };
        for (var i = 0; i < pictures.Count; i++)
        {
            var index = i;
            var image = new Image { Width = 304, Height = 171, Stretch = Stretch.UniformToFill };
            var frame = new Border { Child = image, CornerRadius = Sky.Round(14), ClipToBounds = true, Background = Ui.Brush("Raised") };
            var halo = new Border { BorderBrush = Ui.Brush("Signal"), BorderThickness = new(3), CornerRadius = Sky.Round(19), Margin = new(-6) }; halo.Classes.Add("halo");
            var b = Ui.Button(new Panel { Children = { halo, frame } }, () => Host.Push(new PictureScreen(_state, pictures, index)), "cover");
            Avalonia.Automation.AutomationProperties.SetName(b, T("Picture {0}", i + 1));
            b.GotFocus += (_, _) => Dispatcher.UIThread.Post(() => strip.To(b.Bounds.X - 60 - 160), DispatcherPriority.Loaded);
            row.Children.Add(b);
            LoadInto(image, pictures[i].Small, 480);
        }
        return Section(T("Pictures"), strip.View);
    }
    async void LoadInto(Image image, string url, int width) { if (await _state.Art.PictureAsync(url, width) is { } b) image.Source = b; }
}

/// <summary>Screenshots edge to edge. Left and Right go through them.</summary>
public sealed class PictureScreen : Screen
{
    readonly LauncherState _state;
    readonly IReadOnlyList<Picture> _pictures;
    readonly Image _image = new() { Stretch = Stretch.Uniform, Margin = new(56, 40, 56, 0) };
    int _index;
    public override IReadOnlyList<(string, string)> Hints => [("◀ ▶", T("Next picture")), ("B", T("Back"))];
    public PictureScreen(LauncherState state, IReadOnlyList<Picture> pictures, int index) { (_state, _pictures, _index) = (state, pictures, index); Content = _image; Show(); }
    async void Show()
    {
        var at = _index;
        if (await _state.Art.PictureAsync(_pictures[at].Small, 480) is { } small && at == _index) _image.Source = small;
        if (await _state.Art.PictureAsync(_pictures[at].Large, 1920) is { } large && at == _index) _image.Source = large;
    }
    public override bool OnNav(Nav nav)
    {
        if (nav is not (Nav.Left or Nav.Right or Nav.Accept)) return false;
        _index = (_index + (nav == Nav.Left ? _pictures.Count - 1 : 1)) % _pictures.Count;
        Show();
        return true;
    }
}

/// <summary>What this device does with one game.</summary>
public sealed class ManageDialog : Screen
{
    readonly LauncherState _state;
    readonly string _key;
    public override bool IsDialog => true;
    public ManageDialog(LauncherState state, string key) { (_state, _key) = (state, key); Width = 640; Build(); }
    Game? Current => _state.S.Library.Games.FirstOrDefault(g => g.Key == _key);

    void Change(Action<GameRecord> change)
    {
        _state.S.Library.Update(_key, change); _state.Raise();
        var index = SpatialFocus.Targets(this).ToList().FindIndex(b => b.IsFocused);
        Build();
        Dispatcher.UIThread.Post(() => { var all = SpatialFocus.Targets(this).ToList(); if (all.Count > 0) all[Math.Clamp(index, 0, all.Count - 1)].Focus(Avalonia.Input.NavigationMethod.Directional); }, DispatcherPriority.Loaded);
    }
    static ValueRow Row(string icon, string label, string value, Action click) { var row = new ValueRow(label, value, icon: icon); row.Click += (_, _) => click(); return row; }

    void Build()
    {
        if (Current is not { } g) { Content = Ui.Paragraph(T("This game is no longer installed.")); return; }
        var r = g.Record;
        var rows = Ui.Stack(4, Ui.Text(g.Title, "heading"));
        if (g.Sources.Count > 1)
            rows.Children.Add(Row("store", T("Start from"), _state.StoreName(g.Preferred.StoreId), () => Host.Push(new PickerDialog(T("Start from"), g.Sources.DistinctBy(s => s.StoreId).Select(s => (_state.StoreName(s.StoreId), s == g.Preferred, (Action)(() => Change(x => x.PreferredStore = s.StoreId))))))));
        if (g.Preferred is { Playable: true, StoreLaunch: not null } both)
        {
            var through = T("Through {0}", _state.StoreName(both.StoreId));
            rows.Children.Add(Row("rocket", T("How it starts"), r.ThroughStore ? through : T("Directly"), () => Host.Push(new PickerDialog(T("How it starts"), [(T("Directly"), !r.ThroughStore, () => Change(x => x.ThroughStore = false)), (through, r.ThroughStore, () => Change(x => x.ThroughStore = true))]))));
        }
        rows.Children.Add(Row("gauge", T("Performance"), Enum.TryParse<PerformanceProfile>(r.PerformanceProfile, out var p) ? p.Name() : T("Same as system"), () => Host.Push(new PickerDialog(T("Performance"),
            Enum.GetValues<PerformanceProfile>().Select(v => (v.Name(), r.PerformanceProfile == v.ToString(), (Action)(() => Change(x => x.PerformanceProfile = v.ToString())))).Prepend((T("Same as system"), r.PerformanceProfile is null, () => Change(x => x.PerformanceProfile = null)))))));
        if (g.AcceptsArguments)
            rows.Children.Add(Row("wrench", T("Launch options"), r.LaunchArguments == "" ? T("None") : r.LaunchArguments, () => Host.Push(new TextDialog(T("Launch options"), r.LaunchArguments, t => Change(x => x.LaunchArguments = t.Trim()), doneLabel: T("Save")))));
        rows.Children.Add(Row("folder", T("Collections"), r.Collections.Count == 0 ? T("None") : string.Join(", ", r.Collections), () => PickCollections(g)));
        rows.Children.Add(Row("eye-off", T("Hidden from Home"), r.Hidden ? T("Yes") : T("No"), () => Change(x => x.Hidden = !x.Hidden)));
        if (g.Preferred is { Playable: true } here && _state.Download(g) is null)
        {
            if (_state.S.Downloads.Remover(here) is { } remove)
            {
                rows.Children.Add(Ui.Button(Ui.IconText("refresh-cw", T("Update or repair")), () => { Host.Pop(); _state.Install(g); }));
                rows.Children.Add(Ui.Button(Ui.IconText("trash", T("Uninstall")), () => Host.Push(new ConfirmDialog(T("Uninstall {0}?", g.Title), T("Its files are deleted from this device. You can download it again at any time. Saves inside the game's own folder are deleted too."), (T("Uninstall"), () => Uninstall(g, remove), true), (T("Cancel"), null, false))), "danger"));
            }
            else if (here.StoreId == "steam" && _state.Store("steam") is { } steam)
                rows.Children.Add(Ui.Button(Ui.IconText("trash", T("Uninstall")), () => { Host.Pop(); _state.Visit(steam, new(LaunchKind.Uri, "steam://uninstall/" + here.GameId, ProcessRoot: steam.OpenClient(_state.S.StoreHost)?.ProcessRoot)); }, "danger"));
        }
        if (g.Sources.FirstOrDefault(s => s.StoreId == "manual") is { } manual)
            rows.Children.Add(Ui.Button(Ui.IconText("trash", T("Remove from library")), () => Host.Push(new ConfirmDialog(T("Remove {0}?", g.Title), T("The game's own files stay on this device."), (T("Remove"), () => { _state.S.Library.RemoveManual(manual.GameId); _state.Raise(); Host.Pop(); Host.Pop(); }, true), (T("Cancel"), null, false))), "danger"));
        Content = rows;
    }

    async void Uninstall(Game g, Func<Task> remove)
    {
        Host.Pop();
        if (_state.Running?.Key == g.Key) { _state.Tell(T("Close {0} first.", g.Title)); return; }
        _state.Tell(T("Removing {0}", g.Title));
        try { await Task.Run(remove); _state.Tell(T("{0} was uninstalled", g.Title)); }
        catch (Exception e) { _state.S.Log($"Uninstalling {g.Title}: {e}"); _state.Tell(T("{0} could not be removed completely. The details are in the log.", g.Title)); }
        await _state.RefreshAsync();
    }

    void PickCollections(Game g)
    {
        var all = _state.S.Library.Games.SelectMany(x => x.Record.Collections).Distinct().Order().ToList();
        var options = all.Select(c => (g.Record.Collections.Contains(c) ? T("Remove from {0}", c) : T("Add to {0}", c), false, (Action)(() => Change(x => { if (!x.Collections.Remove(c)) x.Collections.Add(c); }))));
        Host.Push(new PickerDialog(T("Collections"), options.Append((T("New collection"), false, () => Host.Push(new TextDialog(T("Name the collection"), "", t => { if (t.Trim() is { Length: > 0 } n) Change(x => { if (!x.Collections.Contains(n)) x.Collections.Add(n); }); }, doneLabel: T("Create")))))));
    }
}

/// <summary>Covers the time between Play and the game's first picture, when a store may show its own small windows.</summary>
public sealed class LaunchScreen : Screen
{
    readonly LauncherState _state;
    readonly Game _game;
    readonly DispatcherTimer _patience = new() { Interval = TimeSpan.FromSeconds(75) };
    public override IReadOnlyList<(string, string)> Hints => [("B", T("Hide"))];
    public LaunchScreen(LauncherState state, Game game)
    {
        (_state, _game) = (state, game);
        var title = Ui.Text(game.Title, "title"); title.FontSize = 54; title.MaxWidth = 900; title.TextWrapping = TextWrapping.Wrap; title.MaxLines = 2; title.TextAlignment = TextAlignment.Center;
        var bar = new ProgressBar { IsIndeterminate = !Motion.Still, Width = 260, Height = 5, MinHeight = 5, CornerRadius = new(3), Foreground = Ui.Brush("Signal"), Background = Ui.Brush("Raised"), IsVisible = !Motion.Still };
        var p = Ui.Stack(26, new Cover(game, state.Art, 220, 330) { CornerRadius = Sky.Round(20) }, title, Ui.Text(game.Preferred.StoreLaunch is not null && !game.Record.ThroughStore ? T("Starting") : T("Starting with {0}", state.StoreName(game.Preferred.StoreId)), "quiet"), bar);
        foreach (var c in p.Children) c.HorizontalAlignment = HorizontalAlignment.Center;
        p.VerticalAlignment = VerticalAlignment.Center;
        Content = p;
        _patience.Tick += (_, _) => Done();
        AttachedToVisualTree += (_, _) => { state.LaunchSettled += Done; _patience.Start(); };
        DetachedFromVisualTree += (_, _) => { state.LaunchSettled -= Done; _patience.Stop(); };
    }
    void Done() { if (Host.Top == this) Host.Pop(); }
    public override void OnShown() => _state.ShowBehind(_game, View.Home);
}
