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
    readonly Panel? _colours;
    readonly Border? _risen;
    readonly bool _grey;

    public Cover(Game game, ArtLoader art, double width, double height, bool grey = false)
    {
        (Width, Height, _grey) = (width, height, grey);
        CornerRadius = Sky.Round(12); ClipToBounds = true; Child = _layers;
        var scene = NightScene.Get(game.Key, (int)(width * 1.5), (int)(height * 1.5));
        Control[] Painted(Bitmap b) =>
        [
            new Image { Source = b, Stretch = Stretch.UniformToFill },
            new Border { Background = new LinearGradientBrush { StartPoint = new(0, 1, RelativeUnit.Relative), EndPoint = new(0, 0, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#D9000008"), 0), new(Color.Parse("#00000008"), .62) } } },
            new TextBlock { Text = game.Title, FontWeight = FontWeight.ExtraBold, FontSize = width / 8.2, LineHeight = width / 7.6, TextWrapping = TextWrapping.Wrap, MaxLines = 4, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Brushes.White, Margin = new(width * .08), VerticalAlignment = VerticalAlignment.Bottom }
        ];
        _layers.Children.AddRange(Painted(grey ? Greyscale.Of(scene) : scene));
        if (grey)
        {
            _colours = new Panel { Width = width, Height = height, VerticalAlignment = VerticalAlignment.Bottom };
            _colours.Children.AddRange(Painted(scene));
            _risen = new Border { Height = 0, ClipToBounds = true, VerticalAlignment = VerticalAlignment.Bottom, Child = _colours, BorderBrush = Ui.Brush("Signal") };
            _layers.Children.Add(_risen);
        }
        _ = LoadAsync(game, art, (int)(width * 2));
    }

    /// <summary>How much of a grey cover has its colours, from 0 to 1.</summary>
    public double Risen { set { if (_risen is { } r) { r.Height = Math.Round(Height * Math.Clamp(value, 0, 1)); r.BorderThickness = new(0, value is > 0 and < 1 ? 2 : 0, 0, 0); } } }

    async Task LoadAsync(Game game, ArtLoader art, int pixels)
    {
        if (await art.CoverAsync(game, pixels) is not { } image) return;
        var under = _grey ? await Task.Run(() => Greyscale.Of(image)) : image;
        Dispatcher.UIThread.Post(() =>
        {
            _layers.Children.Insert(_risen is null ? _layers.Children.Count : _layers.Children.IndexOf(_risen), new Image { Source = under, Stretch = Stretch.UniformToFill });
            _colours?.Children.Add(new Image { Source = image, Stretch = Stretch.UniformToFill });
        });
    }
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
        return to;
    }
}

/// <summary>Decodes art off the interface thread at the size it is shown, and keeps a bounded number in memory.</summary>
public sealed class ArtLoader(HttpClient http, string cacheFolder, Func<bool> downloadsAllowed, Action<string> log)
{
    const int Limit = 160;
    readonly SemaphoreSlim _slots = new(3);
    readonly Dictionary<string, Bitmap> _cache = [];
    readonly Queue<string> _order = new();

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
        lock (_cache) if (_cache.TryGetValue(key, out var hit)) return hit;
        await _slots.WaitAsync();
        try
        {
            path ??= await DownloadAsync(url!);
            if (path is null) return null;
            var image = await Task.Run(() => { using var s = File.OpenRead(path); return Bitmap.DecodeToWidth(s, width); });
            lock (_cache)
            {
                if (_cache.TryAdd(key, image)) _order.Enqueue(key);
                while (_order.Count > Limit) _cache.Remove(_order.Dequeue()); // still-visible images stay alive through their controls
            }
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
