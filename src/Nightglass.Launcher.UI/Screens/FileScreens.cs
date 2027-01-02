using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nightglass.Contracts;
using Nightglass.Core.Files;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>A place to begin in: a folder of the user, or a drive with its space.</summary>
/// <param name="Keeps">False on drives that have no Recycle Bin.</param>
public sealed record FilePlace(string Name, string Path, string Icon, long Free = 0, long Total = 0, bool Keeps = true)
{
    public static List<FilePlace> Folders()
    {
        var all = new List<FilePlace>();
        void Own(string name, string path, string icon) { if (path.Length > 0 && Directory.Exists(path)) all.Add(new(name, path, icon)); }
        string Of(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        Own(T("Desktop"), Of(Environment.SpecialFolder.DesktopDirectory), "monitor"); Own(T("Documents"), Of(Environment.SpecialFolder.MyDocuments), "file");
        Own(T("Downloads"), System.IO.Path.Combine(Of(Environment.SpecialFolder.UserProfile), "Downloads"), "download"); Own(T("Pictures"), Of(Environment.SpecialFolder.MyPictures), "image");
        Own(T("Videos"), Of(Environment.SpecialFolder.MyVideos), "film"); Own(T("Music"), Of(Environment.SpecialFolder.MyMusic), "music");
        return all;
    }
    public static IReadOnlyList<FilePlace> Read()
    {
        var all = Folders();
        foreach (var d in DriveInfo.GetDrives())
            try { if (d is { IsReady: true, DriveType: DriveType.Fixed or DriveType.Removable or DriveType.Network or DriveType.CDRom }) all.Add(new($"{(d.VolumeLabel is { Length: > 0 } l ? l : T("Drive"))} ({d.Name.TrimEnd('\\')})", d.Name, "hard-drive", d.AvailableFreeSpace, d.TotalSize, d.DriveType == DriveType.Fixed)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // taken out just now
        return all;
    }
}

/// <summary>What the file pages share: opening with Windows, and reasons in plain words.</summary>
public static class FileWork
{
    /// <summary>Opens a file with the program that Windows uses for it, in the launcher's frame.</summary>
    public static void Open(LauncherState st, string path) => st.Visit(new Guest("file", Path.GetFileName(path)), Opener(path));
    /// <summary>How the system opens a file. The Linux launcher has its own way.</summary>
    public static Func<string, LaunchSpec> Opener { get; set; } = path => new(LaunchKind.Executable, path, WorkingDirectory: Path.GetDirectoryName(path));
    public static string Why(Exception e) => e is UnauthorizedAccessException ? Words.NotHere : e is FileNotFoundException or DirectoryNotFoundException ? T("It is not there any more.") : T("That did not work. The drive may be full, or a program may be using the file.");
    public static string Icon(FileKind k) => k switch { FileKind.Folder => "folder", FileKind.Picture => "image", FileKind.Video => "film", FileKind.Music => "music", _ => "file" };

    /// <summary>A picture at the size in which it is shown, turned upright.</summary>
    public static Task<(Bitmap Picture, int Turn)?> LoadAsync(LauncherState st, string path, int width) => Task.Run<(Bitmap, int)?>(() =>
    {
        try
        {
            int turn; using (var s = File.OpenRead(path)) turn = PictureTurn.Of(s);
            using var file = File.OpenRead(path);
            return (Bitmap.DecodeToWidth(file, width), turn);
        }
        catch (Exception e) { st.S.Log($"Picture {Path.GetFileName(path)}: {e.Message}"); return null; } // the decoder throws many kinds for a damaged file
    });
}

/// <summary>The pictures and videos in Windows' Pictures folder.</summary>
public sealed class MediaScreen : Screen
{
    public static string Root { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
    const int Most = 300;
    readonly LauncherState _st;
    readonly string _folder;
    readonly WrapPanel _grid = new();
    static readonly SemaphoreSlim Few = new(2);
    bool _read;

    public MediaScreen(LauncherState st, string? folder = null)
    {
        (_st, _folder) = (st, folder ?? Root);
        var head = Ui.Split(Ui.Stack(2, Ui.Text(folder is null ? T("Media") : Path.GetFileName(folder), "heading"), Ui.Text(_folder, "quiet", "small")),
            Ui.Button(Ui.IconText("folder", T("Open in Storage")), () => Host.Push(new StorageScreen(st, _folder)), "solid"));
        head.Margin = new(56, 30, 56, 14);
        _grid.Margin = new(48, 0, 40, 24);
        var dock = new DockPanel(); DockPanel.SetDock(head, Dock.Top);
        dock.Children.AddRange([head, new ScrollViewer { Content = _grid }]);
        Content = dock;
    }
    public override Button? Opening => _grid.Children.OfType<Button>().FirstOrDefault();

    public override async void OnShown()
    {
        if (_read) return;
        _read = true;
        IReadOnlyList<FileEntry> all;
        try { all = await Task.Run(() => Folders.Read(_folder)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _grid.Children.Add(Ui.Paragraph(FileWork.Why(e))); return; }
        // The newest first, as in a photo album.
        var shown = all.Where(e => e.Kind is FileKind.Picture or FileKind.Video).OrderByDescending(e => e.Changed).ToList();
        foreach (var f in all.Where(e => e.Kind == FileKind.Folder)) _grid.Children.Add(Tile(f, () => Host.Push(new MediaScreen(_st, f.Path))));
        var pictures = shown.Where(e => e.Kind == FileKind.Picture).ToList();
        foreach (var e in shown.Take(Most)) _grid.Children.Add(Tile(e, e.Kind == FileKind.Video ? () => FileWork.Open(_st, e.Path) : () => Host.Push(new ViewerScreen(_st, pictures, pictures.IndexOf(e)))));
        if (shown.Count > Most) _grid.Children.Add(Ui.Paragraph(T("The newest {0} of {1} are shown. Storage shows them all.", Most, shown.Count)));
        if (_grid.Children.Count == 0) _grid.Children.Add(Ui.Paragraph(Words.NoPictures));
        else if (Host?.Top == this && !_grid.IsKeyboardFocusWithin) { UpdateLayout(); Opening?.Focus(NavigationMethod.Directional); }
    }

    Button Tile(FileEntry e, Action open)
    {
        var place = new Border { Width = 210, Height = 132, CornerRadius = new(8), ClipToBounds = true, Background = Ui.Brush("Raised"), Child = new Icon(FileWork.Icon(e.Kind), 40) { HorizontalAlignment = HorizontalAlignment.Center } };
        var name = Ui.Text(e.Name, "small"); name.MaxWidth = 210;
        var b = Ui.Button(Ui.Stack(6, place, name), open); b.Padding = new(10); b.Margin = new(4); b.VerticalAlignment = VerticalAlignment.Top;
        AutomationProperties.SetName(b, e.Name);
        if (e.Kind != FileKind.Picture) return b;
        // Only what is near the visible part is kept in memory.
        Bitmap? held = null; var wanted = false;
        b.EffectiveViewportChanged += async (_, v) =>
        {
            var near = v.EffectiveViewport.Inflate(300).Intersects(new Rect(b.Bounds.Size));
            if (near == wanted) return;
            wanted = near;
            if (!near) { Drop(); return; }
            await Few.WaitAsync();
            try
            {
                if (!wanted || held is not null || await FileWork.LoadAsync(_st, e.Path, 320) is not { } p) return;
                if (!wanted || !b.IsAttachedToVisualTree()) { p.Picture.Dispose(); return; }
                held = p.Picture;
                place.Child = Turned(p.Picture, p.Turn, Stretch.UniformToFill);
            }
            finally { Few.Release(); }
        };
        void Drop() { if (held is null) return; place.Child = new Icon("image", 40) { HorizontalAlignment = HorizontalAlignment.Center }; held.Dispose(); held = null; }
        // The page is still being taken apart here, and a new icon in the middle of that breaks the whole window.
        b.DetachedFromVisualTree += (_, _) => { wanted = false; Dispatcher.UIThread.Post(() => { if (!wanted) Drop(); }); };
        return b;
    }
    public static Control Turned(Bitmap picture, int turn, Stretch stretch)
    {
        var image = new Image { Source = picture, Stretch = stretch };
        return turn == 0 ? image : new LayoutTransformControl { LayoutTransform = new RotateTransform(turn), Child = image };
    }
    public override IReadOnlyList<(string, string)> Hints => [("A", T("Open")), ("B", T("Back"))];
}

/// <summary>One picture on the whole screen.</summary>
public sealed class ViewerScreen : Screen
{
    readonly LauncherState _st;
    readonly IReadOnlyList<FileEntry> _all;
    readonly ContentControl _place = new() { HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
    readonly TextBlock _name = Ui.Text("", "quiet", "small");
    Bitmap? _held;
    int _at;
    public ViewerScreen(LauncherState st, IReadOnlyList<FileEntry> all, int at)
    {
        (_st, _all, _at) = (st, all, at);
        _name.HorizontalAlignment = HorizontalAlignment.Center; _name.Margin = new(0, 10, 0, 0);
        var dock = new DockPanel { Margin = new(24, 20, 24, 0) }; DockPanel.SetDock(_name, Dock.Bottom);
        dock.Children.AddRange([_name, _place]);
        Content = dock;
        DetachedFromVisualTree += (_, _) => Dispatcher.UIThread.Post(() => { _place.Content = null; _held?.Dispose(); _held = null; }); // later, as above
        Show();
    }
    async void Show()
    {
        var at = _at; var e = _all[at];
        _name.Text = $"{e.Name}, {e.Changed:g}   {at + 1} / {_all.Count}";
        var p = await FileWork.LoadAsync(_st, e.Path, 1920);
        if (at != _at || p is null) { if (at == _at) _place.Content = Ui.Text(T("This picture cannot be shown.")); p?.Picture.Dispose(); return; }
        _place.Content = MediaScreen.Turned(p.Value.Picture, p.Value.Turn, Stretch.Uniform);
        _held?.Dispose(); _held = p.Value.Picture;
    }
    public override bool OnNav(Nav nav)
    {
        if (nav is Nav.Left or Nav.Right or Nav.PreviousTab or Nav.NextTab) { _at = (_at + (nav is Nav.Left or Nav.PreviousTab ? _all.Count - 1 : 1)) % _all.Count; Show(); return true; }
        if (nav == Nav.Details) { FileWork.Open(_st, _all[_at].Path); return true; }
        return false;
    }
    public override IReadOnlyList<(string, string)> Hints => [("◀ ▶", T("Next picture")), ("X", Words.OpenElsewhere), ("B", T("Back"))];
}

/// <summary>Windows' drives and folders. Files can be opened, copied, moved, renamed and put into the Recycle Bin. Nothing is ever replaced.</summary>
public sealed class StorageScreen : Screen
{
    public static Func<IReadOnlyList<FilePlace>> Places { get; set; } = FilePlace.Read;
    const int Page = 300;
    readonly LauncherState _st;
    readonly StackPanel _rows = Ui.Stack(2);
    readonly TextBlock _where = Ui.Text("", "quiet"), _work = Ui.Text("", "small");
    readonly ScrollViewer _scroll;
    readonly Button _options, _here;
    readonly string? _begun;
    /// <summary>Null while the places are shown.</summary>
    string? _folder;
    FileEntry? _at;
    int _most = Page;

    /// <summary>What waits to be pasted. It stays while the user looks for the place.</summary>
    static (string Path, bool Move)? _held;
    static CancellationTokenSource? _stop;
    static string _progress = "";
    static event Action? Moved;

    public StorageScreen(LauncherState st, string? folder = null)
    {
        (_st, _begun, _folder) = (st, folder, folder);
        _options = Ui.Button(Ui.IconText("ellipsis", T("Options")), () => { if (_at is { } e) Options(e); }, "solid");
        _here = Ui.Button(Ui.IconText("folder-plus", T("This folder")), Here, "solid");
        foreach (var b in new[] { _options, _here }) { b.MinHeight = 48; b.Focusable = false; } // X and Y do the same; these are for touch and a mouse
        _where.TextTrimming = TextTrimming.PrefixCharacterEllipsis; _where.MaxWidth = 700; _where.HorizontalAlignment = HorizontalAlignment.Left;
        var head = Ui.Split(Ui.Stack(2, Ui.Text(T("Storage"), "heading"), _where), Ui.Line(10, _options, _here)); head.Margin = new(56, 30, 56, 12);
        _work.Margin = new(56, 0, 56, 10);
        _rows.Margin = new(36, 0, 56, 24);
        _scroll = new ScrollViewer { Content = _rows };
        var dock = new DockPanel(); DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(_work, Dock.Top);
        dock.Children.AddRange([head, _work, _scroll]);
        Content = dock;
        void Say() { _work.Text = _progress != "" ? _progress : _held is { } h ? (h.Move ? T("{0} is ready to be moved. Go to the place and press Y.", Called(h.Path)) : T("{0} is ready to be copied. Go to the place and press Y.", Called(h.Path))) : ""; _work.IsVisible = _work.Text != ""; }
        _say = Say;
        void Changed() => Dispatcher.UIThread.Post(() => { Say(); if (_progress == "") Fill(_at?.Path); });
        AttachedToVisualTree += (_, _) => { Moved += Changed; Say(); }; DetachedFromVisualTree += (_, _) => Moved -= Changed;
        Fill(null);
    }
    readonly Action _say;
    public override Button? Opening => _rows.Children.OfType<Button>().FirstOrDefault();
    public override IReadOnlyList<(string, string)> Hints => [("A", T("Open")), ("X", T("Options")), ("Y", T("New folder or paste")), ("B", T("Back"))];

    static string Called(string path) => Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
    IReadOnlyList<FilePlace>? _places;
    IReadOnlyList<FilePlace> Known => _places ??= Places();
    void Go(string? folder, string? at = null) { _folder = folder; _most = Page; _scroll.Offset = default; Fill(at); }

    int _filling;
    async void Fill(string? at)
    {
        var mine = ++_filling; var folder = _folder;
        _where.Text = folder ?? T("Your folders and drives");
        _options.IsVisible = _here.IsVisible = folder is not null;
        IReadOnlyList<FileEntry> all = []; IReadOnlyList<FilePlace> places = []; string? problem = null;
        try { if (folder is null) _places = places = await Task.Run(() => Places()); else all = await Task.Run(() => Folders.Read(folder)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { problem = FileWork.Why(e); }
        if (mine != _filling) return;
        var had = _rows.IsKeyboardFocusWithin || Host?.Top == this;
        _rows.Children.Clear(); _at = null; Button? focus = null;
        foreach (var p in places)
        {
            var words = Ui.Stack(6, Ui.Text(p.Name));
            if (p.Total > 0)
            {
                // How full the drive is.
                var used = new Border { Height = 6, CornerRadius = new(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 300.0 * (p.Total - p.Free) / p.Total }; used.Bind(Border.BackgroundProperty, used.GetResourceObservable("Signal"));
                words.Children.Add(new Border { Height = 6, Width = 300, CornerRadius = new(3), HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Color.Parse("#60808080")), Child = used });
            }
            words.VerticalAlignment = VerticalAlignment.Center;
            Add(p.Path, Ui.Split(Ui.Line(18, new Icon(p.Icon, 28), words), Ui.Text(p.Total > 0 ? T("{0} free of {1}", LauncherState.Size(p.Free), LauncherState.Size(p.Total)) : "", "quiet", "small")), () => Go(p.Path), null);
        }
        foreach (var e in all.Take(_most))
            Add(e.Path, Ui.Split(Ui.Line(18, new Icon(FileWork.Icon(e.Kind), 26), Ui.Text(e.Name)), Ui.Text(e.Kind == FileKind.Folder ? "" : $"{Weight(e.Size)}   {e.Changed:d}", "quiet", "small")), () => { if (e.Kind == FileKind.Folder) Go(e.Path); else Open(e, all); }, e);
        if (all.Count > _most) Add("", Ui.IconText("arrow-down", T("Show {0} more", Math.Min(Page, all.Count - _most))), () => { var last = all[_most - 1].Path; _most += Page; Fill(last); }, null);
        if (_rows.Children.Count == 0)
        {
            var back = Ui.Button(Ui.IconText("arrow-left", T("Back")), () => OnNav(Nav.Back)); _rows.Children.AddRange([new Border { Margin = new(20, 8), Child = Ui.Paragraph(problem ?? T("This folder is empty.")) }, back]);
        }
        if (!had || Host?.Top != this) return;
        UpdateLayout(); var go = focus ?? Opening; go?.Focus(NavigationMethod.Directional); go?.BringIntoView();

        void Add(string path, Control content, Action open, FileEntry? entry)
        {
            var b = Ui.Button(content, open); b.Padding = new(20, 8); b.GotFocus += (_, _) => { _at = entry; _options.IsEnabled = entry is not null; };
            if (path == at) focus = b;
            _rows.Children.Add(b);
        }
    }
    static string Weight(long bytes) => bytes < 1048576 ? T("{0} KB", Math.Max(bytes > 0 ? 1 : 0, bytes / 1024)) : LauncherState.Size(bytes);

    void Open(FileEntry e, IReadOnlyList<FileEntry> all)
    {
        if (e.Kind == FileKind.Picture) { var pictures = all.Where(p => p.Kind == FileKind.Picture).ToList(); Host.Push(new ViewerScreen(_st, pictures, pictures.IndexOf(e))); }
        else FileWork.Open(_st, e.Path);
    }

    void Options(FileEntry e)
    {
        void Hold(bool move) { _held = (e.Path, move); _say(); }
        List<(string, bool, Action)> all = [];
        if (e.Kind != FileKind.Folder) all.Add((Words.OpenElsewhere, false, () => FileWork.Open(_st, e.Path)));
        all.AddRange([(T("Copy"), false, () => Hold(false)), (T("Move"), false, () => Hold(true)), (T("Rename"), false, () => Ask(T("New name"), e.Name, n => Do(() => Folders.Rename(e.Path, n), Path.Combine(Path.GetDirectoryName(e.Path)!, n)))), (T("Delete"), false, () => Delete(e))]);
        Host.Push(new PickerDialog(e.Name, all));
    }
    void Here()
    {
        if (_folder is not { } folder) return;
        List<(string, bool, Action)> all = [];
        if (_held is { } h && _stop is null) all.Add((T("Paste {0}", Called(h.Path)), false, () => Paste(h.Path, folder, h.Move)));
        if (_stop is { } s) all.Add((T("Stop copying"), false, s.Cancel));
        all.Add((T("New folder"), false, () => Ask(T("New folder"), "", n => { var to = Path.Combine(folder, n); if (Folders.Exists(to)) _st.Tell(T("There is already something with that name.")); else Do(() => Directory.CreateDirectory(to), to); })));
        if (_held is not null) all.Add((T("Forget what was copied"), false, () => { _held = null; _say(); }));
        Host.Push(new PickerDialog(T("This folder"), all));
    }
    void Ask(string title, string now, Action<string> then) => Dispatcher.UIThread.Post(() => Host.Push(new TextDialog(title, now, t => { t = t.Trim(); if (t == "" || t == now) return; if (!Folders.ValidName(t)) _st.Tell(Words.NotThatName); else if (now != "" && !string.Equals(now, t, StringComparison.OrdinalIgnoreCase) && Folders.Exists(Path.Combine(_folder!, t))) _st.Tell(T("There is already something with that name.")); else then(t); })));
    async void Do(Action work, string? at)
    {
        try { await Task.Run(work); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { _st.S.Log("Storage: " + e.Message); _st.Tell(FileWork.Why(e)); }
        Fill(at);
    }

    void Delete(FileEntry e)
    {
        var root = Path.GetPathRoot(e.Path);
        var keeps = Known.FirstOrDefault(p => p.Total > 0 && string.Equals(Path.GetPathRoot(p.Path), root, StringComparison.OrdinalIgnoreCase))?.Keeps ?? true;
        (string, Action?, bool) delete = (T("Delete"), async () => { var ok = await Task.Run(() => _st.S.System.Recycle(e.Path)); if (!ok) _st.Tell(Words.NotDeleted(e.Name)); Fill(null); }, true), cancel = (T("Cancel"), null, false);
        Dispatcher.UIThread.Post(() => Host.Push(new ConfirmDialog(T("Delete {0}?", e.Name), keeps ? Words.IntoTrash : T("This drive has no Recycle Bin. It cannot be brought back."),
            [.. keeps ? new[] { delete, cancel } : [cancel, delete]])));
    }

    async void Paste(string from, string folder, bool move)
    {
        if (_stop is not null) return;
        using var stop = _stop = new();
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(from));
        void Say(string text) { _progress = text; Moved?.Invoke(); }
        string? done = null;
        try
        {
            Say(T("Copying {0}", name));
            done = await Task.Run(() =>
            {
                var (all, last) = (Math.Max(1, Folders.SizeOf(from)), Environment.TickCount64);
                return Folders.Put(from, folder, move, n => { if (Environment.TickCount64 - last < 500) return; last = Environment.TickCount64; Say(T("Copying {0}", name) + $", {Math.Min(99, n * 100 / all)}%"); }, stop.Token);
            });
            _held = null; _st.Tell(move ? T("{0} was moved", name) : T("{0} was copied", name));
        }
        catch (OperationCanceledException) { _st.Tell(T("Copying was stopped. Nothing was left behind.")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _st.S.Log("Storage: " + e.Message); _st.Tell(FileWork.Why(e)); }
        finally { _stop = null; }
        _at = null; Say("");
        if (done is not null && _folder == folder) Fill(done);
    }

    public override bool OnNav(Nav nav)
    {
        switch (nav)
        {
            case Nav.Details: if (_at is { } e) Options(e); return true;
            case Nav.Favorite: Here(); return true;
            case Nav.Back when _folder is { } f:
                // Up to where this page began, and from a drive or one of the user's folders back to the list of them.
                if (f == _begun) return false;
                if (Known.Any(p => Same(p.Path, f)) || Path.GetDirectoryName(f) is not { } up) Go(null, Known.FirstOrDefault(p => Same(p.Path, f))?.Path); else Go(up, f);
                return true;
            default: return false;
        }
        static bool Same(string a, string b) => string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);
    }
}
