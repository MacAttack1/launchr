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
        var manage = Ui.Button(Ui.IconText("sliders-horizontal", Shop.Here ? Shop.Loud(T("Manage")) : T("Manage")), () => Host.Push(new ManageDialog(_state, _key)), "solid", "round");
        var buttons = Ui.Line(14, _play, _favorite, manage); buttons.Margin = new(0, 8, 0, 8);
        var top = Ui.Stack(18, title, _chips, _about, buttons, _stats, _progress);
        top.Margin = new(60, 0, 60, 34); top.VerticalAlignment = VerticalAlignment.Bottom;
        // The first view ends a little above the edge, so the next part is seen to continue below.
        var first = new Panel { MinHeight = 612, Children = { top } };
        var all = new StackPanel { Children = { first, _more, new Panel { Height = 40 } } };
        Content = new ScrollViewer { Content = all };
        if (Shop.Here) { _slip = Ui.Stack(3); foreach (var b in new[] { _play, _favorite, manage }) (b.Parent as Panel)?.Children.Remove(b); (_progress.Parent as Panel)!.Children.Remove(_progress); foreach (var c in new Control[] { _about, _chips, _more }) (c.Parent as Panel)!.Children.Remove(c); Content = Counter(game, manage); }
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
    public override void OnShown() { if (Current is { } g) _state.ShowBehind(Shop.Here ? null : g, Shop.Here ? View.Calm : View.Full); }

    readonly StackPanel? _slip;
    string? _kinds;
    DispatcherTimer? _drop, _print;
    /// <summary>In a video store: the case lies on the counter next to its receipt.</summary>
    ScrollViewer Counter(Game game, Button manage)
    {
        var p = Shop.Paint; var ink = Shop.Brush(p.PaperInk);
        TextBlock Print(string s, double size = 16) => new() { Text = Shop.Loud(s), FontFamily = Shop.Printer, FontSize = size, FontWeight = FontWeight.Bold, Foreground = ink, HorizontalAlignment = HorizontalAlignment.Center };
        Control Dashes() => new Avalonia.Controls.Shapes.Line { StartPoint = new(0, 0), EndPoint = new(440, 0), Stroke = ink, StrokeThickness = 1.5, StrokeDashArray = [4, 3], Opacity = .6, Margin = new(0, 7) };
        foreach (var b in new[] { _play, _favorite, manage }) { b.Classes.Clear(); b.Classes.Add("slip"); b.Foreground = ink; b.BorderBrush = ink; b.MinWidth = 0; b.HorizontalAlignment = HorizontalAlignment.Stretch; b.GotFocus += (_, _) => b.Foreground = Ui.Brush("OnSignal"); b.LostFocus += (_, _) => b.Foreground = ink; }
        _play.ClearValue(Button.BackgroundProperty); _play.FontSize = 23; _play.MinHeight = 58;
        var name = Shop.Caps(game.Title, game.Title.Length > 24 ? 24 : 31, ink, -.3); name.TextWrapping = TextWrapping.Wrap; name.MaxLines = 2; name.Margin = new(0, 2, 0, 4);
        var due = new TextBlock { FontFamily = Shop.Printer, FontSize = 17, FontWeight = FontWeight.Bold, Foreground = ink, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, LineHeight = 25 };
        due.Inlines!.AddRange([new Avalonia.Controls.Documents.Run(Shop.Loud(T("Due back:")) + " "), new Avalonia.Controls.Documents.Run(Shop.Loud(T("Whenever."))) { Foreground = Shop.Brush("#C1121F") }, new Avalonia.Controls.Documents.LineBreak(), new Avalonia.Controls.Documents.Run(Shop.Loud(T("No late fees. Ever.")))]);
        var pair = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 10 }; Grid.SetColumn(manage, 1); pair.Children.AddRange([_favorite, manage]);
        _progress.Wide = 440;
        var shop = Shop.Caps("No Late Fees", 26, ink, -.3); shop.HorizontalAlignment = HorizontalAlignment.Center;
        var paper = new Paper(Ui.Stack(6, Ui.Stack(0, shop, Print($"{T("Video · Games · Rentals")} #{Barcode.Shopper(game.Key) % 100000:00000}", 12.5)), Dashes(), name, _slip!, Dashes(), due, _play, pair, _progress, new Barcode(game.Key) { Margin = new(0, 8, 0, 0) }))
        { Width = 500, RenderTransformOrigin = RelativePoint.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 26, 0, 30) };
        var box = Tape.Case(_state, game, 300, 474, stickers: true); box.VerticalAlignment = VerticalAlignment.Top; box.Margin = new(0, 74, 0, 0); box.RenderTransformOrigin = RelativePoint.Center;
        void Place(double k) { box.RenderTransform = new TransformGroup { Children = { new Rotate3DTransform(0, -16, 0, 0, 0, 0, 1100), new RotateTransform(-2 - 10 * k), new TranslateTransform(-420 * k, -60 * k) } }; box.Opacity = 1 - k; }
        void Feed(double k) => paper.RenderTransform = new TransformGroup { Children = { new RotateTransform(1.2), new TranslateTransform(0, 640 * k) } };
        Place(0); Feed(0);
        AttachedToVisualTree += (_, _) => { if (Motion.Still) return; Television.Slip(); Motion.Run(100, 0, 380, v => Place(v / 100), ref _drop); Motion.Run(100, 0, 620, v => Feed(v / 100), ref _print); };
        var things = Ui.Line(84, box, paper); things.HorizontalAlignment = HorizontalAlignment.Center;
        // The counter begins behind the lower part of both and goes on under everything that follows.
        var wood = new Border { Margin = new(0, 486, 0, 0), BorderBrush = Shop.Brush(p.Strip), BorderThickness = new(0, 8, 0, 0), Background = new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(Sky.Current.High, 0), new(Sky.Current.Deep, .5), new(Sky.Current.Deep, 1) } } };
        _about.MaxWidth = 1000; _chips.Margin = _about.Margin = new(60, 0);
        return new ScrollViewer { Content = new Panel { Children = { wood, new StackPanel { Children = { things, Ui.Stack(18, _chips, _about), new Panel { Height = 26 }, _more, new Panel { Height = 40 } } } } } };
    }
    /// <summary>The lines of the receipt: only what is known.</summary>
    void WriteSlip(Game g)
    {
        if (_slip is null) return;
        var ink = Shop.Brush(Shop.Paint.PaperInk); _slip.Children.Clear();
        void Line(string what, string value)
        {
            TextBlock Print(string s) => new() { Text = Shop.Loud(s), FontFamily = Shop.Printer, FontSize = 15.5, FontWeight = FontWeight.Bold, Foreground = ink, TextTrimming = TextTrimming.CharacterEllipsis };
            var v = Print(value); v.MaxWidth = 270; _slip.Children.Add(Ui.Split(Print(what), v));
        }
        Line(T("Format"), "PC · " + _state.StoreName(g.Preferred.StoreId));
        if (_kinds is { } k) Line(T("Section"), k);
        if (g.Record.Sessions > 0) Line(T("Times rented"), g.Record.Sessions.ToString(CultureInfo.CurrentCulture));
        Line(T("Time watched"), StoreHome.Time(g.Playtime));
        Line(T("Last rental"), LauncherState.Day(g, DateTimeOffset.Now));
        if (g.Achievements is { } a) Line(T("Achievements"), $"{a.Unlocked} / {a.Total}");
        Line(T("Member"), Environment.UserName);
    }
    public override bool OnNav(Nav nav) { if (nav != Nav.Favorite) return false; Favorite(); return true; }

    void Fill()
    {
        if (Current is not { } g) { _about.Text = T("This game is no longer installed."); _play.IsEnabled = _favorite.IsEnabled = false; return; }
        ShowButton();
        _favoriteText.Text = Shop.Here ? Shop.Loud(g.Record.Favorite ? T("Not a staff pick") : T("Staff pick")) : g.Record.Favorite ? T("Remove favourite") : T("Add favourite");
        WriteSlip(g);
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
            : _state.MustUpdate(g) ? ("download", T("Update")) : g.Installed ? ("play", Shop.Here ? Shop.Loud(T("Rent it")) : T("Play")) : ("download", g.Preferred.State == InstallState.Downloading ? LauncherState.State(g) : T("Install"));
        if (_play.Content is StackPanel { Children: [_, TextBlock now] } && _shown == icon) { now.Text = text; return; }
        (_shown, _play.Content) = (icon, Ui.IconText(icon, text));
    }
    string? _shown;

    async void Tint(Game g) { if (!Shop.Here) _play.Background = new SolidColorBrush(await _state.Art.AccentAsync(g)); }

    async void Load(Game g)
    {
        if (await _state.S.Info.DetailsAsync(g, L.Current.Steam) is { } info)
        {
            if (info.Description is { } d) { _about.Text = d; _about.IsVisible = true; }
            var facts = new List<(string, string)>();
            if (Shop.Here && info.Genres.Count > 0) { _kinds = string.Join(", ", info.Genres.Take(3)); if (Current is { } now) WriteSlip(now); }
            else if (info.Genres.Count > 0) facts.Add(("layers", string.Join(", ", info.Genres)));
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
        if (Shop.Here) Content = Film(game);
        _patience.Tick += (_, _) => Done();
        AttachedToVisualTree += (_, _) => { state.LaunchSettled += Done; _patience.Start(); };
        DetachedFromVisualTree += (_, _) => { state.LaunchSettled -= Done; _patience.Stop(); };
    }
    async void Done()
    {
        if (_recorder is { } r && !_ending)
        {
            _ending = true;
            await Task.Yield(); // the state learns first what became of the game
            if (_state.Running is not null) { r.Ready = true; _say!.Text = T("Enjoy the show!"); r.InvalidateVisual(); await Task.Delay(Motion.Still ? 1 : 900); }
        }
        if (Host.Top == this) Host.Pop();
    }
    bool _ending;
    Recorder? _recorder;
    TextBlock? _say;
    /// <summary>In a video store: the blue picture of the recorder while it winds the tape.</summary>
    Panel Film(Game game)
    {
        _recorder = new();
        TextBlock Line(string s, double size, double gap) { var t = Shop.Caps(s, size, Brushes.White, gap); t.HorizontalAlignment = HorizontalAlignment.Center; return t; }
        var box = Tape.Case(_state, game, 206, 325, stickers: false); box.HorizontalAlignment = HorizontalAlignment.Center; box.RenderTransformOrigin = RelativePoint.Center; box.RenderTransform = new RotateTransform(-2);
        var title = Line(game.Title, game.Title.Length > 28 ? 34 : 46, -.5); title.MaxWidth = 1000; title.TextWrapping = TextWrapping.Wrap; title.TextAlignment = TextAlignment.Center; title.MaxLines = 2;
        _say = new TextBlock { Text = T("Rewinding the tape…"), FontFamily = Shop.Display, FontSize = 27, FontWeight = FontWeight.Normal, Foreground = Brushes.White, Opacity = .9, HorizontalAlignment = HorizontalAlignment.Center };
        _recorder.Beat += t =>
        {
            box.RenderTransform = new TransformGroup { Children = { new RotateTransform(-2 + 1.4 * Math.Sin(t / 3 * 2 * Math.PI)), new TranslateTransform(0, -9 * (.5 - .5 * Math.Cos(t / 3 * 2 * Math.PI))) } };
            if (!_recorder.Ready) _say.Text = t < 3 ? T("Rewinding the tape…") : t < 25 ? T("Waiting for {0} to start…", game.Title) : T("Still loading. Large games can take a minute.");
        };
        var words = Ui.Stack(8, box, new Panel { Height = 10 }, Line(T("Now loading"), 16, 5), title, _say); words.VerticalAlignment = VerticalAlignment.Center; words.Margin = new(0, 0, 0, 26);
        return new Panel { Children = { _recorder, words } };
    }
    public override void OnShown() { if (_recorder is null) _state.ShowBehind(_game, View.Home); else { _state.ShowBehind(null, View.Calm); Television.Slip(); } }
}
