using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Nightglass.Core.Themes;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>
/// The theme in use, ready for drawing. Every brush in Theme.axaml is one shared object, so changing its colour repaints
/// the whole interface. Shapes and letters are read when a page is built, so pages are built again after a change.
/// </summary>
public sealed class Sky(Theme theme)
{
    public Theme Theme => theme;
    public Color Deep { get; } = Color.Parse(theme.Background);
    public Color Raised { get; } = Color.Parse(theme.Surface);
    public Color Lamp { get; } = Color.Parse(theme.Accent);
    public Color OnLamp { get; } = Color.Parse(theme.OnAccent);
    public Color High { get; } = Color.Parse(theme.Top);
    public Color Horizon { get; } = Color.Parse(theme.Glow);
    public Color Ink { get; } = Color.Parse(theme.Text);
    public bool Light { get; } = theme.Light;
    public Bitmap? Picture { get; private set; }

    public void LoadPicture(int width)
    {
        if (theme.Picture is not { } file) return;
        try { using var s = File.OpenRead(file); Picture = Bitmap.DecodeToWidth(s, width); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { } // the colours alone still make a theme
    }

    public static Sky Current { get; private set; } = new(BuiltInThemes.Colours[0]);
    public static event Action? Changed;

    public static void Use(Theme theme)
    {
        var before = Current;
        Current = new(theme);
        if (before.Theme.Picture == theme.Picture) Current.Picture = before.Picture; else Current.LoadPicture(1920);
        var app = Application.Current!;
        void Set(string name, Color c) { if (app.FindResource(name) is SolidColorBrush b) b.Color = c; }
        static Color A(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
        var now = Current;
        Set("Deep", now.Deep); Set("Signal", now.Lamp); Set("OnSignal", now.OnLamp);
        Set("Raised", A(now.Raised, now.Light ? (byte)0xE0 : (byte)0xB0)); Set("Hover", now.Raised); Set("Glass", A(now.Raised, now.Light ? (byte)0xD0 : (byte)0x8C)); Set("Panel", A(now.Deep, 0xF2));
        Set("Canvas", now.Ink); Set("Mist", Color.Parse(theme.Quiet)); Set("Flare", Color.Parse(now.Light ? "#B3261E" : "#FF8F80")); Set("Track", A(now.Ink, 0x38));
        if (app.FindResource("Edge") is LinearGradientBrush edge) { var c = now.Light ? Colors.Black : Colors.White; byte[] strength = now.Light ? [0x24, 0x14, 0x20] : [0x59, 0x14, 0x26]; for (var i = 0; i < 3; i++) edge.GradientStops[i].Color = A(c, strength[i]); }
        foreach (var (name, size) in new[] { ("RoundKey", 10.0), ("RoundRow", 14), ("RoundPanel", 22), ("RoundTab", 22), ("RoundPill", 33) }) app.Resources[name] = Round(size);
        app.Resources["Face"] = new FontFamily(theme.Font switch { Lettering.Plain => "Segoe UI Variable Display, Segoe UI Variable, Segoe UI, sans-serif", Lettering.Technical => "Bahnschrift, Segoe UI, sans-serif",
            Lettering.Pixel => "avares://Nightglass.Launcher.UI/Assets#Jersey 15, Segoe UI", Lettering.Round => "avares://Nightglass.Launcher.UI/Assets#Fredoka, Segoe UI", Lettering.Sign => "avares://Nightglass.Launcher.UI/Assets#Archivo, Segoe UI", Lettering.Book => "avares://Nightglass.Launcher.UI/Assets#Fraunces, Georgia", _ => "avares://Nightglass.Launcher.UI/Assets#Bricolage Grotesque, Segoe UI Variable, Segoe UI, sans-serif" });
        Changed?.Invoke();
    }

    /// <summary>A corner that is <paramref name="size"/> wide in LAUNCHR's own shape.</summary>
    public static CornerRadius Round(double size) => new(Math.Round(size * Current.Theme.Corners, 1));
}
