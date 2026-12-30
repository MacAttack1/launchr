using System.Globalization;
using System.Text.Json.Serialization;
namespace Nightglass.Core.Themes;

/// <summary>What is drawn behind the pages. All of these are drawn by LAUNCHR itself.</summary>
public enum Scene { Stars, Waves, Silk, Drift, Towers, Core, Blades, Tiles, Plain, Rods, Road, Arcade, Contours, Window, Shop }
/// <summary>The shape of the games on Home.</summary>
public enum TileShape { Tall, Square }
/// <summary>How the pages are arranged and how one moves between them.</summary>
public enum Arrangement
{
    /// <summary>LAUNCHR's own: tabs above a row of large covers.</summary>
    Nightglass,
    /// <summary>Small squares along the top, the chosen game fills the screen.</summary>
    Strip,
    /// <summary>A shelf of large squares with a row of functions above it.</summary>
    Shelf,
    /// <summary>Categories from left to right, their contents from top to bottom.</summary>
    Cross,
    /// <summary>A short menu, and settings as a ring of glass blocks that turns.</summary>
    Blocks,
    /// <summary>Round shortcuts at the top, tiles of two sizes at the foot.</summary>
    Mosaic,
    /// <summary>Pages that slide over each other like fans.</summary>
    Blades,
    /// <summary>A glowing ball with the menu around it.</summary>
    Orb,
    /// <summary>Covers that stand along a road and turn towards the viewer in the middle.</summary>
    Flow,
    /// <summary>A table of high scores next to the screen of an arcade cabinet.</summary>
    Scores,
    /// <summary>A path across a map, with a stop for every game.</summary>
    Map,
    /// <summary>Game cases side by side on a shelf. The chosen one is taken out.</summary>
    Cases,
    /// <summary>A video rental store: signs hang over the aisles, and the games are tapes on shelves.</summary>
    Store
}
/// <summary>Quiet music for the menus. None of it is a recording of a console.</summary>
public enum Tune
{
    None,
    /// <summary>Single notes in a lot of air.</summary>
    Glimmer,
    /// <summary>Soft keys that float up and down.</summary>
    Tide,
    /// <summary>Slow strings and a harp far away.</summary>
    Ribbon,
    /// <summary>A dark, wide room with glass and wind.</summary>
    Depths,
    /// <summary>Calm chords over a low beat.</summary>
    Lounge,
    /// <summary>Light wood and warm chords.</summary>
    Sunroom,
    /// <summary>A machine that hums, with signals.</summary>
    Reactor,
    /// <summary>A road at night, with a pulse and a bright, running pattern.</summary>
    Neon,
    /// <summary>Square waves from an arcade, played softly.</summary>
    Coin,
    /// <summary>A walk outside: plucked strings and a flute-like tune.</summary>
    Trail,
    /// <summary>An old piano in a warm room with rain outside.</summary>
    Lamplight,
    /// <summary>What a video store plays over its loudspeakers in the evening.</summary>
    Checkout
}
public enum Lettering { Nightglass, Plain, Technical, Pixel, Round, Book, Sign }

/// <summary>
/// How the whole interface looks. A theme is only a description: colours, a few choices and at most one picture. It can
/// never bring a program along, so themes from other people are safe to use.
/// </summary>
public sealed record Theme
{
    public string Name { get; init; } = "";
    public string? Author { get; init; }
    /// <summary>Behind everything, and the panels of dialogs.</summary>
    public string Background { get; init; } = "#090D22";
    /// <summary>The highest part of the background.</summary>
    public string Top { get; init; } = "#070A1C";
    /// <summary>The light in the background.</summary>
    public string Glow { get; init; } = "#3B4FA6";
    /// <summary>Buttons and panels.</summary>
    public string Surface { get; init; } = "#1D2650";
    /// <summary>What is chosen, and progress.</summary>
    public string Accent { get; init; } = "#8FEBD2";
    public string Text { get; init; } = "#F5F3EC";
    /// <summary>Less important text.</summary>
    public string Quiet { get; init; } = "#B4BBD8";
    public Scene Scene { get; init; }
    /// <summary>0 for square corners, 1 for LAUNCHR's own.</summary>
    public double Corners { get; init; } = 1;
    public TileShape Tiles { get; init; }
    public Lettering Font { get; init; }
    public Arrangement Layout { get; init; }
    public Tune Music { get; init; }
    /// <summary>True to keep the theme's background on Home, false to show the chosen game's picture there.</summary>
    public bool SceneOnHome { get; init; }

    // Where it is kept. Not part of the file that people share.
    [JsonIgnore] public string Id { get; init; } = "";
    [JsonIgnore] public string? Picture { get; init; }
    [JsonIgnore] public bool Own { get; init; }

    [JsonIgnore] public bool Light => Rgb.Parse(Background)!.Value.Brightness > .4;
    /// <summary>Text on the accent colour.</summary>
    [JsonIgnore] public string OnAccent => Rgb.Parse(Accent)!.Value.Brightness > .3 ? "#0A0C12" : "#FFFFFF";

    /// <summary>The same theme with everything put right that would make the interface unreadable.</summary>
    public Theme Repaired()
    {
        static string Colour(string? given, string fallback) => Rgb.Parse(given)?.ToString() ?? fallback;
        var d = new Theme();
        var t = this with
        {
            Name = Short(Name, 40) is { Length: > 0 } n ? n : "Theme", Author = Short(Author, 60) is { Length: > 0 } a ? a : null,
            Background = Colour(Background, d.Background), Top = Colour(Top, Colour(Background, d.Background)), Glow = Colour(Glow, Colour(Surface, d.Glow)), Surface = Colour(Surface, d.Surface),
            Accent = Colour(Accent, d.Accent), Text = Colour(Text, d.Text), Quiet = Colour(Quiet, Colour(Text, d.Quiet)),
            Corners = double.IsFinite(Corners) ? Math.Clamp(Corners, 0, 1.5) : 1,
            Scene = Enum.IsDefined(Scene) ? Scene : Scene.Stars, Tiles = Enum.IsDefined(Tiles) ? Tiles : TileShape.Tall, Font = Enum.IsDefined(Font) ? Font : Lettering.Nightglass, Layout = Enum.IsDefined(Layout) ? Layout : Arrangement.Nightglass, Music = Enum.IsDefined(Music) ? Music : Tune.None,
        };
        var (back, surface) = (Rgb.Parse(t.Background)!.Value, Rgb.Parse(t.Surface)!.Value);
        double Worst(string text) => Math.Min(Rgb.Parse(text)!.Value.Contrast(back), Rgb.Parse(text)!.Value.Contrast(surface));
        var strong = Worst("#FFFFFF") >= Worst("#0A0C12") ? "#FFFFFF" : "#0A0C12";
        // A surface between light and dark can be read with neither, so it moves towards the background.
        for (var i = 0; i < 12 && Worst(strong) < 4.5; i++) { surface = surface.Towards(back, .25); strong = Worst("#FFFFFF") >= Worst("#0A0C12") ? "#FFFFFF" : "#0A0C12"; }
        t = t with { Surface = surface.ToString() };
        if (Worst(t.Text) < 4.5) t = t with { Text = strong };
        var quiet = Rgb.Parse(t.Quiet)!.Value;
        for (var i = 0; i < 12 && Worst(quiet.ToString()) < 3; i++) quiet = quiet.Towards(Rgb.Parse(t.Text)!.Value, .25);
        var accent = Rgb.Parse(t.Accent)!.Value;
        for (var i = 0; i < 12 && accent.Contrast(back) < 2; i++) accent = accent.Towards(Rgb.Parse(strong)!.Value, .15);
        return t with { Quiet = quiet.ToString(), Accent = accent.ToString() };
    }
    static string Short(string? s, int most) { s = new string([.. (s ?? "").Where(c => !char.IsControl(c))]).Trim(); return s.Length > most ? s[..most].Trim() : s; }
}

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb? Parse(string? s) => s is ['#', ..] && s.Length == 7 && int.TryParse(s.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var n) ? new((byte)(n >> 16), (byte)(n >> 8), (byte)n) : null;
    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";
    /// <summary>How bright it looks, 0 to 1, as in the web's rules for readable text.</summary>
    public double Brightness { get { static double L(byte v) => v / 255.0 is var c && c <= .03928 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4); return .2126 * L(R) + .7152 * L(G) + .0722 * L(B); } }
    public double Contrast(Rgb o) => (Math.Max(Brightness, o.Brightness) + .05) / (Math.Min(Brightness, o.Brightness) + .05);
    public Rgb Towards(Rgb o, double t) => new((byte)Math.Round(R + (o.R - R) * t), (byte)Math.Round(G + (o.G - G) * t), (byte)Math.Round(B + (o.B - B) * t));
}

/// <summary>The themes that come with LAUNCHR.</summary>
public static class BuiltInThemes
{
    static Theme Sky(string id, string back, string surface, string accent, string top, string glow, Scene scene = Scene.Stars) => new() { Id = id, Name = id, Background = back, Surface = surface, Accent = accent, Top = top, Glow = glow, Scene = scene };

    public static readonly IReadOnlyList<Theme> Colours =
    [
        Sky("Midwatch", "#090D22", "#1D2650", "#8FEBD2", "#070A1C", "#3B4FA6"),
        Sky("Aurora", "#04151A", "#113640", "#B9F08A", "#03101A", "#17806F"),
        Sky("Ember", "#1A0C17", "#40203A", "#FFB584", "#140817", "#A8415C"),
        Sky("Moonless", "#000000", "#1B1D22", "#E9ECF3", "#000000", "#23262E"),
        Sky("Harbour", "#061A2E", "#123A5E", "#FFD36B", "#04121F", "#1F78B4"),
        Sky("Orchid", "#170B2B", "#38205F", "#F2A6FF", "#0F0720", "#7A3CC2"),
        Sky("Cherry", "#1D070C", "#4A1722", "#FF8FA3", "#140408", "#B3213F"),
        Sky("Honey", "#171003", "#44320D", "#FFC83D", "#0F0A02", "#A56A0C"),
        Sky("Fern", "#0A1710", "#1D4030", "#F4E9A8", "#06100B", "#3C8A5A"),
        Sky("Slate", "#14181D", "#2C343D", "#7CC7FF", "#0E1115", "#4A5B6C", Scene.Plain),
        Sky("Daybreak", "#EEF1F7", "#D3DBEA", "#1F5FD0", "#FBFCFF", "#F6C9A8", Scene.Plain) with { Text = "#141A2A", Quiet = "#4A546C" },
    ];

    /// <summary>
    /// In the manner of consoles that people remember: their colours, shapes and kind of background. Everything in them is
    /// drawn for LAUNCHR. They hold no logo, picture, sound or font of any console maker.
    /// </summary>
    public static readonly IReadOnlyList<Theme> Consoles =
    [
        new() { Id = "PS5", Layout = Arrangement.Strip, Music = Tune.Glimmer, Name = "PS5 style", Background = "#0A0D14", Top = "#151C2B", Glow = "#2B4C8C", Surface = "#232A38", Accent = "#F2F5FA", Text = "#FFFFFF", Quiet = "#AEB6C6", Scene = Scene.Drift, Corners = 1.1, Tiles = TileShape.Square, Font = Lettering.Plain },
        new() { Id = "PS4", Layout = Arrangement.Shelf, Music = Tune.Tide, Name = "PS4 style", Background = "#06265E", Top = "#0F56B0", Glow = "#2E8BE6", Surface = "#17468F", Accent = "#8FD6FF", Text = "#FFFFFF", Quiet = "#C3D8F5", Scene = Scene.Waves, Corners = .2, Tiles = TileShape.Square, Font = Lettering.Plain, SceneOnHome = true },
        new() { Id = "PS3", Layout = Arrangement.Cross, Music = Tune.Ribbon, Name = "PS3 style", Background = "#1B1426", Top = "#3C2B55", Glow = "#8E6CB8", Surface = "#3A2C50", Accent = "#EADCFF", Text = "#FFFFFF", Quiet = "#CBBEDD", Scene = Scene.Silk, Corners = .5, Tiles = TileShape.Tall, Font = Lettering.Plain, SceneOnHome = true },
        new() { Id = "PS2", Layout = Arrangement.Blocks, Music = Tune.Depths, Name = "PS2 style", Background = "#0C0A1C", Top = "#2A2250", Glow = "#6A5AA8", Surface = "#241E48", Accent = "#6FD0FF", Text = "#F0F0FA", Quiet = "#B0ACCE", Scene = Scene.Rods, Corners = 0, Tiles = TileShape.Tall, Font = Lettering.Technical, SceneOnHome = true },
        new() { Id = "XboxSeries", Layout = Arrangement.Mosaic, Music = Tune.Lounge, Name = "Xbox Series style", Background = "#0E1110", Top = "#171C19", Glow = "#107C10", Surface = "#272D2A", Accent = "#3FD13F", Text = "#FFFFFF", Quiet = "#B3BDB7", Scene = Scene.Tiles, Corners = .45, Tiles = TileShape.Square, Font = Lettering.Plain },
        new() { Id = "Xbox360", Layout = Arrangement.Blades, Music = Tune.Sunroom, Name = "Xbox 360 style", Background = "#E6EAE3", Top = "#FAFBF8", Glow = "#A9D65A", Surface = "#CBD3C6", Accent = "#3E7D0E", Text = "#1B2117", Quiet = "#48523F", Scene = Scene.Blades, Corners = .7, Tiles = TileShape.Tall, Font = Lettering.Plain, SceneOnHome = true },
        new() { Id = "XboxFirst", Layout = Arrangement.Orb, Music = Tune.Reactor, Name = "First Xbox style", Background = "#020702", Top = "#061206", Glow = "#4FA80F", Surface = "#12300F", Accent = "#B6F23A", Text = "#EFFFE0", Quiet = "#A3C68C", Scene = Scene.Core, Corners = .3, Tiles = TileShape.Tall, Font = Lettering.Technical, SceneOnHome = true },
    ];

    /// <summary>LAUNCHR's own worlds: each has its own arrangement, background, letters and music.</summary>
    public static readonly IReadOnlyList<Theme> Worlds =
    [
        new() { Id = "NightDrive", Layout = Arrangement.Flow, Music = Tune.Neon, Name = "Night Drive", Background = "#12061F", Top = "#1A0A3C", Glow = "#FF3D8B", Surface = "#3A1763", Accent = "#2CE8E0", Text = "#FFFFFF", Quiet = "#D9BFEF", Scene = Scene.Road, Corners = .35, Tiles = TileShape.Tall, Font = Lettering.Technical, SceneOnHome = true },
        new() { Id = "Arcade", Layout = Arrangement.Scores, Music = Tune.Coin, Name = "Arcade", Background = "#07071A", Top = "#0B0B2A", Glow = "#5B3BFF", Surface = "#20205A", Accent = "#FFE14A", Text = "#F2F5FF", Quiet = "#A9B4F0", Scene = Scene.Arcade, Corners = 0, Tiles = TileShape.Square, Font = Lettering.Pixel, SceneOnHome = true },
        new() { Id = "Overworld", Layout = Arrangement.Map, Music = Tune.Trail, Name = "Overworld", Background = "#BFE0DC", Top = "#D8EFEA", Glow = "#6FB9B4", Surface = "#F6EBCB", Accent = "#C8401A", Text = "#1E2F33", Quiet = "#46585A", Scene = Scene.Contours, Corners = 1.3, Tiles = TileShape.Square, Font = Lettering.Round, SceneOnHome = true },
        new() { Id = "GameRoom", Layout = Arrangement.Cases, Music = Tune.Lamplight, Name = "Game Room", Background = "#1B100A", Top = "#2E1C11", Glow = "#E09A4E", Surface = "#4A2D1B", Accent = "#FFC67E", Text = "#FFF2E0", Quiet = "#DDBF9E", Scene = Scene.Window, Corners = .4, Tiles = TileShape.Tall, Font = Lettering.Book, SceneOnHome = true },
    ];

    static Theme Shop(string id, string name, string back, string top, string glow, string surface, string accent, string text, string quiet) => new()
    { Id = id, Name = name, Layout = Arrangement.Store, Music = Tune.Checkout, Background = back, Top = top, Glow = glow, Surface = surface, Accent = accent, Text = text, Quiet = quiet, Scene = Scene.Shop, Corners = .3, Tiles = TileShape.Tall, Font = Lettering.Sign, SceneOnHome = true };
    /// <summary>The four looks of No Late Fees, a launcher in the shape of a video rental store from the nineties.</summary>
    public static readonly IReadOnlyList<Theme> Stores =
    [
        Shop("NoLateFees", "No Late Fees", "#06103A", "#0A1A52", "#2EE6FF", "#16307F", "#FFD21F", "#F4F6FF", "#9AA6D6"),
        Shop("NoLateFeesNeon", "Neon Nights", "#12052A", "#1D0A3D", "#B26BFF", "#3A2A5C", "#FF2E88", "#FBEFFF", "#B9A2DF"),
        Shop("NoLateFeesMall", "Mall Arcade", "#0A3D41", "#0F5257", "#FFE14D", "#0B6168", "#FF4FA3", "#F2FFFD", "#A2D6D2"),
        Shop("NoLateFeesHorror", "Horror Section", "#0B0404", "#120707", "#7DFF4D", "#3B1512", "#C1121F", "#F6E9E0", "#B08F80"),
    ];
    public static IEnumerable<Theme> All => Worlds.Concat(Stores).Concat(Colours).Concat(Consoles);
}
