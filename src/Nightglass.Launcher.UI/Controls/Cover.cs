using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Nightglass.Core.Library;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>Game art, or a painted night scene with the title when a game has none.</summary>
public sealed class Cover : Border
{
    readonly Panel _layers = new();
    public Cover(Game game, ArtLoader art, double width, double height)
    {
        (Width, Height) = (width, height);
        CornerRadius = new(12); ClipToBounds = true; Child = _layers;
        var title = new TextBlock { Text = game.Title, FontWeight = FontWeight.ExtraBold, FontSize = width / 8.2, LineHeight = width / 7.6, TextWrapping = TextWrapping.Wrap, MaxLines = 4, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Brushes.White, Margin = new(width * .08), VerticalAlignment = VerticalAlignment.Bottom };
        _layers.Children.AddRange(
        [
            new Image { Source = NightScene.Get(game.Key, (int)(width * 1.5), (int)(height * 1.5)), Stretch = Stretch.UniformToFill },
            new Border { Background = new LinearGradientBrush { StartPoint = new(0, 1, RelativeUnit.Relative), EndPoint = new(0, 0, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#D9000008"), 0), new(Color.Parse("#00000008"), .62) } } },
            title
        ]);
        _ = LoadAsync(game, art, (int)(width * 2));
    }

    async Task LoadAsync(Game game, ArtLoader art, int pixels)
    {
        if (await art.CoverAsync(game, pixels) is { } image)
            Dispatcher.UIThread.Post(() => _layers.Children.Insert(_layers.Children.Count, new Image { Source = image, Stretch = Stretch.UniformToFill }));
    }
}

/// <summary>Decodes art off the interface thread at the size it is shown, and keeps a bounded number in memory.</summary>
public sealed class ArtLoader(string cacheFolder, Func<bool> downloadsAllowed, Action<string> log)
{
    const int Limit = 160;
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 12 << 20 };
    readonly SemaphoreSlim _slots = new(3);
    readonly Dictionary<string, Bitmap> _cache = [];
    readonly Queue<string> _order = new();

    public Task<Bitmap?> CoverAsync(Game g, int width) => LoadAsync(g.CoverPath, g.CoverUrl, width);
    public Task<Bitmap?> BackgroundAsync(Game g, int width) => LoadAsync(g.BackgroundPath, g.BackgroundUrl, width);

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
        var bytes = await Http.GetByteArrayAsync(uri);
        Directory.CreateDirectory(cacheFolder);
        await File.WriteAllBytesAsync(file + ".tmp", bytes);
        File.Move(file + ".tmp", file, true);
        return file;
    }
}
