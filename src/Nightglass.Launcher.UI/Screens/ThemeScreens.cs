using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Themes;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>Every theme as a small picture of itself, and the ways to get more of them.</summary>
public sealed class ThemesScreen : Screen
{
    readonly LauncherState _state;
    readonly Glide _scroll = new(horizontal: false);
    public override IReadOnlyList<(string, string)> Hints => [("A", T("Use")), ("X", T("Options")), ("B", T("Back"))];

    public ThemesScreen(LauncherState state) => _state = state;
    public override void OnShown() => Build();

    /// <summary>Names of own themes stay as their maker wrote them.</summary>
    public static string NameOf(Theme t) => t.Own ? t.Name : T(t.Name);

    public static Button Card(Theme t, bool current, double width, Action click)
    {
        var radius = Sky.Round(16);
        var halo = new Border { BorderBrush = Ui.Brush("Signal"), BorderThickness = new(3), CornerRadius = Sky.Round(21), Margin = new(-6) }; halo.Classes.Add("halo");
        var picture = new Border { Width = width, Height = Math.Round(width * 248 / 440), CornerRadius = radius, ClipToBounds = true, Child = new Panel { Children = { new Image { Source = Scenery.Preview(t), Stretch = Stretch.UniformToFill } } } };
        if (current) ((Panel)picture.Child).Children.Add(new Border { Width = 32, Height = 32, CornerRadius = new(16), Margin = new(8), Background = Ui.Brush("Signal"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = new Icon("check", 19) { Foreground = Ui.Brush("OnSignal"), HorizontalAlignment = HorizontalAlignment.Center } });
        var name = Ui.Text(NameOf(t), "small", "strong"); name.Margin = new(4, 8, 4, 0); name.MaxWidth = width;
        var b = Ui.Button(Ui.Stack(0, new Panel { Children = { halo, picture } }, name), click, "cover");
        b.Margin = new(8, 8, 14, 12); b.Tag = t.Id;
        Avalonia.Automation.AutomationProperties.SetName(b, NameOf(t));
        return b;
    }

    void Build()
    {
        var at = SpatialFocus.Targets(this).FirstOrDefault(b => b.IsFocused)?.Tag as string ?? _wanted ?? Sky.Current.Theme.Id;
        _wanted = null;
        var make = Ui.Button(Ui.IconText("plus", T("Make your own")), () => Edit(Sky.Current.Theme), "solid");
        var import = Ui.Button(Ui.IconText("download", T("Import a theme")), Import, "solid");
        make.Tag = "make"; import.Tag = "import";
        var top = Ui.Split(Ui.Text(T("Themes"), "heading"), Ui.Line(10, make, import)); top.Margin = new(64, 26, 56, 6);
        var list = Ui.Stack(2);
        void Group(string name, IEnumerable<Theme> themes)
        {
            var all = themes.ToList();
            if (all.Count == 0) return;
            var title = Ui.Text(name, "group"); title.Margin = new(8, 8, 0, 0);
            var grid = new WrapPanel();
            foreach (var t in all)
            {
                var b = Card(t, t.Id == Sky.Current.Theme.Id, 262, () => Use(t));
                b.GotFocus += (_, _) => Dispatcher.UIThread.Post(() => { if (b.TranslatePoint(default, list) is { } p) _scroll.To(p.Y - 190); }, DispatcherPriority.Loaded);
                grid.Children.Add(b);
            }
            list.Children.AddRange([title, grid]);
        }
        Group(T("Your themes"), _state.S.Themes.List());
        Group(T("Worlds of their own"), BuiltInThemes.Worlds);
        Group("No Late Fees", BuiltInThemes.Stores);
        Group(T("Like the consoles"), BuiltInThemes.Consoles);
        Group(T("Colours"), BuiltInThemes.Colours);
        list.Margin = new(56, 0, 40, 200);
        _scroll.View.Content = list;
        var dock = new DockPanel(); DockPanel.SetDock(top, Dock.Top);
        (_scroll.View.Parent as Panel)?.Children.Remove(_scroll.View);
        dock.Children.AddRange([top, _scroll.View]);
        Content = dock;
        Dispatcher.UIThread.Post(() => { if (Host.Top == this) (SpatialFocus.Targets(this).FirstOrDefault(b => b.Tag as string == at) ?? SpatialFocus.Targets(this).FirstOrDefault(b => b.Tag as string == Sky.Current.Theme.Id))?.Focus(NavigationMethod.Directional); }, DispatcherPriority.Loaded);
    }
    string? _wanted;

    void Use(Theme t) { if (t.Id == Sky.Current.Theme.Id) Host.Pop(); else { _wanted = t.Id; _state.UseTheme(t); } }
    void Edit(Theme t) => Host.Push(new ThemeEditor(_state, t));

    Theme? Focused => SpatialFocus.Targets(this).FirstOrDefault(b => b.IsFocused)?.Tag is string id ? _state.S.Themes.Find(id) : null;
    public override bool OnNav(Nav nav)
    {
        if (nav != Nav.Details || Focused is not { } t) return false;
        var options = new List<(string, bool, Action)> { (T("Use"), false, () => Use(t)) };
        if (t.Own) options.Add((T("Change"), false, () => Edit(t)));
        options.Add((T("Make a new one from it"), false, () => Edit(t with { Own = false, Id = "", Name = "" })));
        if (t.Own)
        {
            options.Add((T("Share as a file"), false, () => Share(_state, Host, t)));
            options.Add((T("Delete"), false, () => Host.Push(new ConfirmDialog(T("Delete {0}?", t.Name), T("Files you shared of it stay where they are."), (T("Delete"), () => Delete(t), true), (T("Keep"), null, false)))));
        }
        Host.Push(new PickerDialog(NameOf(t), options));
        return true;
    }
    void Delete(Theme t)
    {
        _state.S.Themes.Delete(t);
        if (t.Id == Sky.Current.Theme.Id) _state.UseTheme(BuiltInThemes.Colours[0]); else Build();
    }

    public static void Share(LauncherState state, ScreenHost host, Theme t)
    {
        var places = state.ShareFolders();
        if (places.Count == 1) To(places[0]); else host.Push(new PickerDialog(T("Where to"), places.Select(p => (p.Name, false, (Action)(() => To(p))))));
        void To((string Name, string Path) p)
        {
            try { var file = state.S.Themes.Export(t, p.Path); state.Tell(T("{0} is in {1}. Anyone with LAUNCHR can import it.", Path.GetFileName(file), p.Name)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { state.S.Log("Sharing a theme: " + e.Message); state.Tell(T("The file could not be written to {0}.", p.Name)); }
        }
    }

    void Import()
    {
        var places = _state.ShareFolders();
        var files = ThemeStore.Look(places.Select(p => p.Path));
        if (files.Count == 0) { Host.Push(new ConfirmDialog(T("No theme files found"), T("Put a file that ends in .launchrtheme into Downloads, or plug in a USB stick or SD card that has one. Then choose Import again."), (T("Done"), null, false))); return; }
        Host.Push(new PickerDialog(T("Import a theme"), files.Select(f => ($"{(ThemeStore.IsThemeFile(f) ? Path.GetFileNameWithoutExtension(f) : Path.GetFileName(f))}, {places.FirstOrDefault(p => f.StartsWith(p.Path, StringComparison.OrdinalIgnoreCase)).Name}", false, (Action)(() => Take(f))))));
    }
    void Take(string file)
    {
        try { var t = _state.S.Themes.Import(file); _wanted = t.Id; _state.UseTheme(t); _state.Tell(T("{0} was imported", t.Name)); }
        catch (Exception e) when (e is ThemeException or IOException or UnauthorizedAccessException)
        {
            _state.S.Log($"Theme {file}: {e.Message}");
            _state.Tell((e as ThemeException)?.Problem switch
            {
                ThemeProblem.TooNew => T("That theme needs a newer version of LAUNCHR."), ThemeProblem.TooLarge => T("That theme is too large."),
                ThemeProblem.BadPicture => T("The picture in that theme cannot be shown. It must be a JPG or PNG."), ThemeProblem.NotATheme => T("That file is not a LAUNCHR theme."), _ => T("That file could not be read.")
            });
        }
    }
}

/// <summary>Makes a theme with the controller. Every change shows at once in the whole interface.</summary>
public sealed class ThemeEditor : Screen
{
    readonly LauncherState _state;
    readonly Theme _before, _start;
    readonly StackPanel _rows = Ui.Stack(4);
    readonly Image _preview = new() { Width = 440, Height = 248, Stretch = Stretch.UniformToFill };
    readonly Border _frame;
    Theme _now;
    string? _picture; // null: as it was, "": none
    public override IReadOnlyList<(string, string)> Hints => [("A", T("Change")), ("◀ ▶", T("Adjust")), ("B", T("Done"))];

    public ThemeEditor(LauncherState state, Theme start)
    {
        (_state, _before) = (state, Sky.Current.Theme);
        _start = _now = start.Own ? start : start with { Name = "", Author = null };
        _frame = new Border { Child = _preview, ClipToBounds = true, BorderBrush = Ui.Brush("Edge"), BorderThickness = new(1.2), VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 8, 0, 0) };
        var note = Ui.Paragraph(T("Everything you see changes with it. Letters that could not be read are put right by themselves."), 440); note.Classes.Add("small");
        var save = Ui.Button(Ui.IconText("check", T("Save")), Save, "solid"); save.Tag = "save"; save.HorizontalAlignment = HorizontalAlignment.Stretch;
        var side = Ui.Stack(16, _frame, note, save);
        _rows.Margin = new(0, 0, 14, 60);
        var g = new Grid { ColumnDefinitions = new("*,440"), ColumnSpacing = 40, Margin = new(56, 8, 56, 0) };
        Grid.SetColumn(side, 1);
        g.Children.AddRange([new ScrollViewer { Content = _rows }, side]);
        var title = Ui.Text(start.Own ? T("Change your theme") : T("Make your own theme"), "heading"); title.Margin = new(76, 26, 56, 10);
        var dock = new DockPanel(); DockPanel.SetDock(title, Dock.Top); dock.Children.AddRange([title, g]);
        Content = dock;
        Build();
    }

    void Set(Theme t) { _now = t; Apply(); Build(); }
    void Apply()
    {
        var shown = _now.Repaired() with { Id = _now.Id, Own = _now.Own, Picture = _picture is null ? _now.Picture : _picture is "" ? null : _picture };
        Sky.Use(shown);
        _preview.Source = Scenery.Preview(shown);
        _frame.CornerRadius = Sky.Round(18);
    }
    static string Say(Scene s) => s switch { Scene.Stars => T("Stars"), Scene.Waves => T("Waves"), Scene.Silk => T("Silk ribbon"), Scene.Drift => T("Drifting light"), Scene.Towers => T("Towers in mist"), Scene.Core => T("Glowing core"), Scene.Blades => T("Great arcs"), Scene.Tiles => T("Soft squares"), Scene.Rods => T("Glass clock"), Scene.Road => T("Road to the horizon"), Scene.Arcade => T("Pixel visitors"), Scene.Contours => T("Lines of a map"), Scene.Window => T("Rainy window"), Scene.Shop => T("Video store"), _ => T("Plain") };
    static string Say(Arrangement a) => a switch
    {
        Arrangement.Strip => T("Small row at the top") + " (PS5)", Arrangement.Shelf => T("Shelf with functions above") + " (PS4)", Arrangement.Cross => T("Cross of categories") + " (PS3)", Arrangement.Blocks => T("Glass blocks that turn") + " (PS2)",
        Arrangement.Mosaic => T("Tiles of two sizes") + " (Xbox Series)", Arrangement.Blades => T("Pages that slide") + " (Xbox 360)", Arrangement.Orb => T("Menu around a ball") + " (Xbox)",
        Arrangement.Flow => T("Covers along a road"), Arrangement.Scores => T("Table of high scores"), Arrangement.Map => T("Path across a map"), Arrangement.Cases => T("Game cases on a shelf"), Arrangement.Store => T("Aisles of a video store") + " (No Late Fees)", _ => Core.Infrastructure.Product.Name
    };
    static string Say(Lettering f) => f switch { Lettering.Plain => T("Plain"), Lettering.Technical => T("Technical"), Lettering.Pixel => T("Pixels"), Lettering.Round => T("Round"), Lettering.Book => T("Like in a book"), Lettering.Sign => T("Shop signs"), _ => Core.Infrastructure.Product.Name };

    void Build()
    {
        var at = SpatialFocus.Targets(_rows).FirstOrDefault(b => b.IsFocused)?.Tag as string;
        _rows.Children.Clear();
        Row("name", "pencil", T("Name"), _now.Name is "" ? T("Not named yet") : _now.Name, () => Host.Push(new TextDialog(T("Name of the theme"), _now.Name, t => Set(_now with { Name = t.Trim() }), doneLabel: T("Save"))));
        Row("author", "users", T("Made by"), _now.Author ?? T("Nobody named"), () => Host.Push(new TextDialog(T("Made by"), _now.Author ?? "", t => Set(_now with { Author = t.Trim() is { Length: > 0 } a ? a : null }), doneLabel: T("Save"))));
        Title(T("Colours"));
        Colour("accent", T("Chosen things and progress"), _now.Accent, c => _now with { Accent = c });
        Colour("background", T("Background"), _now.Background, c => _now with { Background = c });
        Colour("top", T("Background, upper edge"), _now.Top, c => _now with { Top = c });
        Colour("glow", T("Light in the background"), _now.Glow, c => _now with { Glow = c });
        Colour("surface", T("Buttons and panels"), _now.Surface, c => _now with { Surface = c });
        Colour("text", T("Letters"), _now.Text, c => _now with { Text = c });
        Colour("quiet", T("Less important letters"), _now.Quiet, c => _now with { Quiet = c });
        Title(T("Shapes and background"));
        Row("layout", "layers", T("Layout"), Say(_now.Layout), () => Host.Push(new PickerDialog(T("Layout"), Enum.GetValues<Arrangement>().Select(a => (Say(a), a == _now.Layout, (Action)(() => Set(_now with { Layout = a })))))));
        Row("scene", "moon", T("Background drawing"), Say(_now.Scene), () => Host.Push(new PickerDialog(T("Background drawing"), Enum.GetValues<Scene>().Select(s => (Say(s), s == _now.Scene, (Action)(() => Set(_now with { Scene = s })))))));
        var picture = _picture ?? _now.Picture;
        Row("picture", "image", T("Own picture"), picture is null or "" ? T("None") : _picture is null ? T("Yes") : Path.GetFileName(picture), PickPicture);
        Row("home", "house", T("Behind the games on Home"), _now.SceneOnHome ? T("The theme's background") : T("The game's picture"), () => Set(_now with { SceneOnHome = !_now.SceneOnHome }));
        Row("tiles", "layers", T("Games on Home"), _now.Tiles == TileShape.Square ? T("Square") : T("Tall"), () => Set(_now with { Tiles = _now.Tiles == TileShape.Square ? TileShape.Tall : TileShape.Square }));
        Row("music", "music", T("Menu music"), MusicRows.Say(_now.Music), () => Host.Push(new PickerDialog(T("Menu music"), Enum.GetValues<Tune>().Select(m => (MusicRows.Say(m), m == _now.Music, (Action)(() => Set(_now with { Music = m })))))));
        ValueRow round = null!;
        round = new ValueRow(T("Round corners"), $"{_now.Corners:P0}", bar: true, icon: "sliders-horizontal") { Tag = "corners", Percent = _now.Corners / 1.5 * 100, Adjust = d => { round.Percent += d; _now = _now with { Corners = Math.Round(round.Percent / 100 * 1.5, 2) }; round.Value = $"{_now.Corners:P0}"; Apply(); } };
        _rows.Children.Add(round);
        Row("font", "pencil", T("Style of letters"), Say(_now.Font), () => Host.Push(new PickerDialog(T("Style of letters"), Enum.GetValues<Lettering>().Select(f => (Say(f), f == _now.Font, (Action)(() => Set(_now with { Font = f })))))));
        Apply();
        if (at is not null) Dispatcher.UIThread.Post(() => { if (Host.Top == this) Find(at); }, DispatcherPriority.Loaded);
    }
    void Find(string tag) => SpatialFocus.Targets(this).FirstOrDefault(b => b.Tag as string == tag)?.Focus(NavigationMethod.Directional);
    void Title(string text) { var t = Ui.Text(text, "group"); t.Margin = new(20, 14, 0, 4); _rows.Children.Add(t); }
    void Row(string tag, string icon, string label, string value, Action click) { var r = new ValueRow(label, value, icon: icon) { Tag = tag }; r.Click += (_, _) => { _last = tag; click(); }; _rows.Children.Add(r); }
    string? _last;
    public override void OnShown() { if (_last is { } tag) { _last = null; Dispatcher.UIThread.Post(() => { if (Host.Top == this) Find(tag); }, DispatcherPriority.Background); } }

    void Colour(string tag, string label, string value, Func<string, Theme> with)
    {
        var spot = new Border { Width = 34, Height = 34, CornerRadius = new(17), Background = new SolidColorBrush(Color.Parse(value)), BorderBrush = Ui.Brush("Edge"), BorderThickness = new(1.5), VerticalAlignment = VerticalAlignment.Center };
        var name = Ui.Text(label); name.VerticalAlignment = VerticalAlignment.Center;
        var b = Ui.Button(Ui.Split(Ui.Line(14, spot, name), Ui.Text(value)), () => { _last = tag; Host.Push(new ColourDialog(label, value, c => { _now = with(c); Apply(); }, () => Set(with(value)), Build)); });
        b.Tag = tag; b.HorizontalAlignment = HorizontalAlignment.Stretch;
        _rows.Children.Add(b);
    }

    void PickPicture()
    {
        var places = _state.ShareFolders().Select(p => p.Path).Append(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)).Append(_state.S.Paths.Captures);
        var found = new List<FileInfo>();
        foreach (var f in places.Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            try { if (Directory.Exists(f)) found.AddRange(new DirectoryInfo(f).EnumerateFiles().Where(i => i.Extension.ToLowerInvariant() is ".jpg" or ".jpeg" or ".png")); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (found.Count == 0 && (_picture ?? _now.Picture) is null or "") { Host.Push(new ConfirmDialog(T("No pictures found"), T("Put a JPG or PNG into Pictures or Downloads, or plug in a USB stick or SD card that has one."), (T("Done"), null, false))); return; }
        Host.Push(new PickerDialog(T("Own picture"), found.OrderByDescending(f => f.LastWriteTimeUtc).Take(40).Select(f => (f.Name, f.FullName == _picture, (Action)(() => { _picture = f.FullName; Build(); }))).Prepend((T("None"), (_picture ?? _now.Picture) is null or "", () => { _picture = ""; Build(); }))));
    }

    bool Changed => _now != _start || _picture is not null;
    void Save()
    {
        if (_now.Name is "") { Host.Push(new TextDialog(T("Name of the theme"), "", t => { if (t.Trim() is { Length: > 0 } n) { _now = _now with { Name = n }; Dispatcher.UIThread.Post(Save); } }, doneLabel: T("Save"))); return; }
        try
        {
            var saved = _state.S.Themes.Save(_now, _picture);
            Host.Pop();
            _state.UseTheme(saved);
            _state.Tell(T("{0} is saved. Options shares it as a file.", saved.Name));
        }
        catch (Exception e) when (e is ThemeException or IOException or UnauthorizedAccessException)
        {
            _state.S.Log("Saving a theme: " + e.Message);
            _state.Tell(e is ThemeException { Problem: ThemeProblem.TooLarge } ? T("That picture is too large. 20 MB is the most.") : e is ThemeException ? T("That picture cannot be used. It must be a JPG or PNG with at most 8192 pixels on each side.") : T("The theme could not be saved."));
        }
    }
    void Leave() { Sky.Use(_before); Host.Pop(); }

    public override bool OnNav(Nav nav)
    {
        if (nav != Nav.Back) return false;
        if (!Changed) { Leave(); return true; }
        Host.Push(new ConfirmDialog(T("Save this theme?"), T("Without saving, the theme from before comes back."), (T("Save"), Save, false), (T("Do not save"), Leave, true), (T("Go on with it"), null, false)));
        return true;
    }
}

/// <summary>One colour, set with three bars or typed as a code.</summary>
public sealed class ColourDialog : Screen
{
    public override bool IsDialog => true;
    readonly Action<string> _live; readonly Action _undo, _done;
    readonly Border _spot = new() { Height = 84, BorderBrush = Ui.Brush("Edge"), BorderThickness = new(1.5) };
    readonly TextBlock _code = Ui.Text("", "strong");
    readonly ValueRow _hue, _strength, _light;
    double _h, _s, _v;

    public ColourDialog(string title, string value, Action<string> live, Action undo, Action done)
    {
        (_live, _undo, _done) = (live, undo, done);
        Width = 560;
        ValueRow Bar(string label, Action<double> set, Func<double> get, double most) { ValueRow r = null!; r = new ValueRow(label, "", bar: true) { Adjust = d => { set(Math.Clamp(get() + d * most / 100, 0, most)); Tell(); } }; return r; }
        _hue = Bar(T("Colour"), v => _h = v, () => _h, 359); _strength = Bar(T("Strength"), v => _s = v, () => _s, 1); _light = Bar(T("Brightness"), v => _v = v, () => _v, 1);
        _code.HorizontalAlignment = HorizontalAlignment.Center; _code.VerticalAlignment = VerticalAlignment.Center;
        _spot.Child = _code; _spot.CornerRadius = Sky.Round(16);
        Content = Ui.Stack(12, Ui.Text(title, "heading"), _spot, _hue, _strength, _light,
            Ui.Button(Ui.IconText("pencil", T("Type a colour code")), () => Host.Push(new TextDialog(T("Colour code, such as #3FD13F"), Code, t => { if (Rgb.Parse(t.Trim().StartsWith('#') ? t.Trim() : "#" + t.Trim()) is { } c) { From(c.ToString()); Tell(); } }))),
            Ui.Line(10, Ui.Button(T("Done"), () => { Host.Pop(); _done(); }, "solid"), Ui.Button(T("Cancel"), () => { Host.Pop(); _undo(); }, "solid")));
        From(value); Show();
    }
    string Code => new HsvColor(1, _h, _s, _v).ToRgb() is var c ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : "";
    void From(string code) { var c = Color.Parse(code).ToHsv(); (_h, _s, _v) = (c.H, c.S, c.V); }
    void Tell() { Show(); _live(Code); }
    void Show()
    {
        var c = Color.Parse(Code);
        _spot.Background = new SolidColorBrush(c); _code.Text = Code; _code.Foreground = new Rgb(c.R, c.G, c.B).Brightness > .3 ? Brushes.Black : Brushes.White;
        (_hue.Percent, _strength.Percent, _light.Percent) = (_h / 3.59, _s * 100, _v * 100);
        (_hue.Value, _strength.Value, _light.Value) = ($"{_h:0}°", $"{_s:P0}", $"{_v:P0}");
    }
    public override bool OnNav(Nav nav) { if (nav != Nav.Back) return false; Host.Pop(); _done(); return true; }
}
