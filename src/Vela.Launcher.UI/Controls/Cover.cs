using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Vela.Core.Library;
namespace Vela.Launcher.UI.Controls;

/// <summary>
/// Game art. Without any, the game flies a signal flag: a pattern picked from its title, so each game keeps
/// a recognisable look and an incomplete library does not read as broken.
/// </summary>
public sealed class Cover : Panel
{
    public Cover(Game game, ArtLoader art, double width, double height)
    {
        (Width, Height) = (width, height);
        ClipToBounds = true;
        Children.Add(new SignalFlag(game.Key));
        Children.Add(new Border
        {
            Background = Ui.Brush("Deep"), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom, Padding = new(12, 10),
            Child = new TextBlock { Text = game.Title, FontWeight = FontWeight.SemiBold, FontSize = 19, LineHeight = 22, TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Ui.Brush("Canvas") }
        });
        _ = LoadAsync(game, art, (int)(width * 2));
    }

    async Task LoadAsync(Game game, ArtLoader art, int pixels)
    {
        if (await art.CoverAsync(game, pixels) is { } image)
            Dispatcher.UIThread.Post(() => Children.Add(new Image { Source = image, Stretch = Stretch.UniformToFill }));
    }
}

public sealed class SignalFlag(string seed) : Control
{
    static readonly Color[] Colors = [Color.Parse("#1D5FA8"), Color.Parse("#FFC933"), Color.Parse("#D9453A"), Color.Parse("#F2EEE3")];
    // Pairs that contrast on real flags.
    static readonly (int, int)[] Pairs = [(0, 3), (2, 3), (1, 0), (2, 1), (0, 1), (3, 0), (3, 2)];

    public override void Render(DrawingContext c)
    {
        uint hash = 2166136261;
        foreach (var ch in seed) hash = (hash ^ ch) * 16777619;
        var (a, b) = Pairs[hash % (uint)Pairs.Length];
        IBrush ground = new SolidColorBrush(Colors[a]), mark = new SolidColorBrush(Colors[b]);
        var (w, h) = (Bounds.Width, Bounds.Height);
        c.FillRectangle(ground, new(0, 0, w, h));
        void Shape(params Point[] p) => c.DrawGeometry(mark, null, new PolylineGeometry(p, true));
        switch (hash / 7 % 7)
        {
            case 0: c.FillRectangle(mark, new(0, h / 3, w, h / 3)); break;
            case 1: c.FillRectangle(mark, new(w * .38, 0, w * .24, h)); c.FillRectangle(mark, new(0, h * .4, w, h * .16)); break;
            case 2: Shape(new(0, 0), new(w, h), new(0, h)); break;
            case 3: c.FillRectangle(mark, new(w / 4, h / 4, w / 2, h / 2)); break;
            case 4: Shape(new(w / 2, h * .12), new(w * .9, h / 2), new(w / 2, h * .88), new(w * .1, h / 2)); break;
            case 5: for (var i = 0; i < 6; i += 2) c.FillRectangle(mark, new(w * i / 6, 0, w / 6, h)); break;
            default: c.FillRectangle(mark, new(0, 0, w / 2, h / 2)); c.FillRectangle(mark, new(w / 2, h / 2, w / 2, h / 2)); break;
        }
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
