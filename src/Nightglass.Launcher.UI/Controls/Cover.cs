using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Nightglass.Core.Library;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>
/// Game art, or a painted night scene with the title when a game has none. A game that is not on this device is grey, and
/// while it downloads its colours rise from the bottom.
/// </summary>
public sealed class Cover : Border
{
    readonly Panel _layers = new();
    readonly Game _game;
    readonly ArtLoader _art;
    readonly bool _grey;
    Panel? _colours;
    Border? _risen;
    double _share;
    int _turn;
    bool _filled;

    /// <param name="lazy">For long lists: the pictures exist only while the cover is on the screen or close to it. A cover of the Library takes about two megabytes.</param>
    public Cover(Game game, ArtLoader art, double width, double height, bool grey = false, bool lazy = false)
    {
        (Width, Height, _game, _art, _grey) = (width, height, game, art, grey);
        CornerRadius = Sky.Round(12); ClipToBounds = true; Child = _layers;
        if (!lazy) { Fill(); return; }
        EffectiveViewportChanged += (_, e) => { if (e.EffectiveViewport.Intersects(new Rect(Bounds.Size).Inflate(height * 1.5))) Fill(); else Empty(); };
        DetachedFromVisualTree += (_, _) => Empty();
    }

    void Empty() { if (!_filled) return; _filled = false; _turn++; _layers.Children.Clear(); (_colours, _risen) = (null, null); }
    void Fill()
    {
        if (_filled) return;
        _filled = true;
        var (width, height) = (Width, Height);
        var scene = NightScene.Get(_game.Key, (int)(width * 1.5), (int)(height * 1.5));
        Control[] Painted(Bitmap b) =>
        [
            new Image { Source = b, Stretch = Stretch.UniformToFill },
            new Border { Background = new LinearGradientBrush { StartPoint = new(0, 1, RelativeUnit.Relative), EndPoint = new(0, 0, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#D9000008"), 0), new(Color.Parse("#00000008"), .62) } } },
            new TextBlock { Text = _game.Title, FontWeight = FontWeight.ExtraBold, FontSize = width / 8.2, LineHeight = width / 7.6, TextWrapping = TextWrapping.Wrap, MaxLines = 4, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Brushes.White, Margin = new(width * .08), VerticalAlignment = VerticalAlignment.Bottom }
        ];
        _layers.Children.AddRange(Painted(_grey ? Greyscale.Of(scene) : scene));
        if (_grey)
        {
            _colours = new Panel { Width = width, Height = height, VerticalAlignment = VerticalAlignment.Bottom };
            _colours.Children.AddRange(Painted(scene));
            _risen = new Border { Height = 0, ClipToBounds = true, VerticalAlignment = VerticalAlignment.Bottom, Child = _colours, BorderBrush = Ui.Brush("Signal") };
            _layers.Children.Add(_risen);
            Risen = _share;
        }
        _ = LoadAsync(++_turn, (int)(width * 2));
    }

    /// <summary>How much of a grey cover has its colours, from 0 to 1.</summary>
    public double Risen { set { _share = value; if (_risen is { } r) { r.Height = Math.Round(Height * Math.Clamp(value, 0, 1)); r.BorderThickness = new(0, value is > 0 and < 1 ? 2 : 0, 0, 0); } } }

    async Task LoadAsync(int turn, int pixels)
    {
        if (await _art.CoverAsync(_game, pixels) is not { } image || turn != _turn) return;
        var under = _grey ? await Task.Run(() => Greyscale.Of(image)) : image;
        Dispatcher.UIThread.Post(() =>
        {
            if (turn != _turn) return;
            // The painted view has done its work, and would only take memory below the real cover.
            while (_layers.Children.Count > 0 && _layers.Children[0] != _risen) _layers.Children.RemoveAt(0);
            _layers.Children.Insert(0, new Image { Source = under, Stretch = Stretch.UniformToFill });
            if (_colours is null) return;
            _colours.Children.Clear(); _colours.Children.Add(new Image { Source = image, Stretch = Stretch.UniformToFill });
        });
    }
}

/// <summary>
/// Pictures lie outside the memory that .NET watches, so it sees no reason to clear away the ones that nobody shows any more.
/// This counts them and asks for it in time.
/// </summary>
public static class PictureMemory
{
    const long Step = 64L << 20;
    static long _made;
    public static long Size(Bitmap b) => (long)b.PixelSize.Width * b.PixelSize.Height * 4;
    public static T Made<T>(T b) where T : Bitmap { if (Interlocked.Add(ref _made, Size(b)) > Step) Tidy(); return b; }
    public static void Tidy() { Interlocked.Exchange(ref _made, 0); GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false); }
}

/// <summary>Keeps the pictures that were used last, up to a number of bytes. What is on the screen lives on through its control.</summary>
sealed class PictureCache<TKey>(long most) where TKey : notnull
{
    readonly Dictionary<TKey, LinkedListNode<(TKey Key, Bitmap Picture)>> _all = [];
    readonly LinkedList<(TKey Key, Bitmap Picture)> _order = new();
    long _size;

    public Bitmap? Find(TKey key)
    {
        lock (_all)
        {
            if (!_all.TryGetValue(key, out var n)) return null;
            _order.Remove(n); _order.AddLast(n);
            return n.Value.Picture;
        }
    }
    public void Add(TKey key, Bitmap picture)
    {
        lock (_all)
        {
            if (_all.ContainsKey(key)) return;
            _all[key] = _order.AddLast((key, picture)); _size += PictureMemory.Size(picture);
            while (_size > most && _order.First is { } old && old.Value.Picture != picture) { _order.RemoveFirst(); _all.Remove(old.Value.Key); _size -= PictureMemory.Size(old.Value.Picture); }
        }
    }
    public void Clear() { lock (_all) { _all.Clear(); _order.Clear(); _size = 0; } }
}

/// <summary>Pictures without colour, a little darker. Each is made once and lives as long as its original.</summary>
public static class Greyscale
{
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Bitmap, Bitmap> Made = [];
    public static Bitmap Of(Bitmap from) => Made.GetValue(from, Make);
    static unsafe Bitmap Make(Bitmap from)
    {
        var size = from.PixelSize;
        var to = new WriteableBitmap(size, from.Dpi, Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        using var pixels = to.Lock();
        from.CopyPixels(pixels, Avalonia.Platform.AlphaFormat.Premul);
        for (var y = 0; y < size.Height; y++)
        {
            var p = (byte*)pixels.Address + y * pixels.RowBytes;
            for (var x = 0; x < size.Width; x++, p += 4) p[0] = p[1] = p[2] = (byte)((p[0] * 29 + p[1] * 150 + p[2] * 77) * 3 >> 10); // three quarters of the brightness
        }
        return PictureMemory.Made(to);
    }
}

/// <summary>Decodes art off the interface thread at the size it is shown, and keeps the last ones in memory.</summary>
public sealed class ArtLoader(HttpClient http, string cacheFolder, Func<bool> downloadsAllowed, Action<string> log)
{
    readonly SemaphoreSlim _slots = new(3);
    readonly PictureCache<string> _cache = new(96L << 20);
    /// <summary>Gives the memory to a game that starts.</summary>
    public void Clear() => _cache.Clear();

    public Task<Bitmap?> CoverAsync(Game g, int width) => EitherAsync(g.CoverPath, g.CoverUrl, width);
    public Task<Bitmap?> BackgroundAsync(Game g, int width) => EitherAsync(g.BackgroundPath, g.BackgroundUrl, width);
    // A store may be writing or deleting its own copy right now.
    async Task<Bitmap?> EitherAsync(string? path, string? url, int width) => (path is null ? null : await LoadAsync(path, null, width)) ?? (url is null ? null : await LoadAsync(null, url, width));

    public Task<Bitmap?> PictureAsync(string url, int width) => LoadAsync(null, url, width);

    /// <summary>The strongest colour in a game's art, for its Play button.</summary>
    public async Task<Color> AccentAsync(Game g)
    {
        var small = await BackgroundAsync(g, 24) ?? await CoverAsync(g, 24);
        if (small is null) return NightScene.For(g.Key).Glow;
        try
        {
            var size = small.PixelSize;
            var pixels = new byte[size.Width * size.Height * 4];
            unsafe { fixed (byte* p = pixels) small.CopyPixels(new(size), (nint)p, pixels.Length, size.Width * 4); }
            var (best, score) = (Colors.White, -1.0);
            for (var i = 0; i < pixels.Length; i += 4)
            {
                var c = Color.FromRgb(pixels[i + 2], pixels[i + 1], pixels[i]); // Skia decodes to BGRA
                var hsv = c.ToHsv();
                if (hsv.S * hsv.V is var s && s > score) (best, score) = (c, s);
            }
            var h = best.ToHsv();
            return new HsvColor(1, h.H, Math.Min(h.S, .62), 1).ToRgb(); // light enough for dark text
        }
        catch (Exception e) { log($"Accent for {g.Key}: {e.Message}"); return NightScene.For(g.Key).Glow; }
    }

    async Task<Bitmap?> LoadAsync(string? path, string? url, int width)
    {
        if (path is null && url is null) return null;
        var key = $"{path ?? url}|{width}";
        if (_cache.Find(key) is { } hit) return hit;
        await _slots.WaitAsync();
        try
        {
            if (_cache.Find(key) is { } meanwhile) return meanwhile;
            path ??= await DownloadAsync(url!);
            if (path is null) return null;
            var image = await Task.Run(() => { using var s = File.OpenRead(path); return PictureMemory.Made(Bitmap.DecodeToWidth(s, width)); });
            _cache.Add(key, image);
            return image;
        }
        catch (Exception e) { log($"Art for {key}: {e.Message}"); return null; }
        finally { _slots.Release(); }
    }

    async Task<string?> DownloadAsync(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https") return null;
        var file = Path.Combine(cacheFolder, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(url)))[..32]);
        if (File.Exists(file)) return file;
        if (!downloadsAllowed()) return null;
        var bytes = await http.GetByteArrayAsync(uri);
        Directory.CreateDirectory(cacheFolder);
        await File.WriteAllBytesAsync(file + ".tmp", bytes);
        File.Move(file + ".tmp", file, true);
        return file;
    }
}
