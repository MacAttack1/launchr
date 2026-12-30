using System.IO.Compression;
using Nightglass.Core.Themes;
namespace Nightglass.Tests;

public sealed class ThemeTests : IDisposable
{
    readonly TempDir _d = new(); readonly ThemeStore _s; readonly List<string> _log = [];
    public ThemeTests() => _s = new(_d.Folder("themes"), _log.Add);
    public void Dispose() => _d.Dispose();
    static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 16, 0, 0, 0, 9, .. new byte[20]];
    string Pack(string json, byte[]? picture = null, string name = "picture.png", string file = "x.ngtheme")
    {
        var path = Path.Combine(_d.Folder("down"), file); File.Delete(path);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using (var w = new StreamWriter(zip.CreateEntry("theme.json").Open())) w.Write(json);
        if (picture is not null) { using var s = zip.CreateEntry(name).Open(); s.Write(picture); }
        return path;
    }
    ThemeProblem Refused(string file) => Assert.Throws<ThemeException>(() => _s.Import(file)).Problem;

    [Fact] public void Every_built_in_theme_can_be_read_as_it_is()
    {
        Assert.Equal(26, BuiltInThemes.All.Count());
        Assert.Equal(BuiltInThemes.All.Count(), BuiltInThemes.All.DistinctBy(t => t.Id).Count());
        foreach (var t in BuiltInThemes.All) Assert.Equal(t, t.Repaired());
    }
    [Fact] public void A_theme_is_shared_as_one_file_and_comes_back_the_same()
    {
        var picture = Path.Combine(_d.Folder("pics"), "a.jpeg"); File.WriteAllBytes(picture, Png); // named wrongly on purpose
        var mine = _s.Save(BuiltInThemes.Consoles[1] with { Name = "Bay: *Blue*", Author = "Sam", Corners = .7 }, picture);
        Assert.True(mine.Own); Assert.EndsWith(".png", mine.Picture); Assert.Equal(mine, Assert.Single(_s.List()));
        var file = _s.Export(mine, _d.Folder("out")); Assert.Equal("Bay Blue.launchrtheme", Path.GetFileName(file)); Assert.EndsWith("Bay Blue 2.launchrtheme", _s.Export(mine, _d.Folder("out")));
        Assert.Equal(2, ThemeStore.Look([_d.Folder("out"), _d.Folder("out"), "/not/there"]).Count);
        var other = new ThemeStore(_d.Folder("other"), _log.Add); var got = other.Import(file);
        Assert.Equal(mine with { Id = "", Picture = null }, got with { Id = "", Picture = null }); Assert.Equal(Png, File.ReadAllBytes(got.Picture!));
        Assert.Equal(got.Id, other.Import(file).Id); Assert.Single(other.List()); // the same theme again replaces itself
        Assert.Null(other.Save(got, "").Picture); other.Delete(got); Assert.Empty(Directory.GetFiles(_d.Folder("other")));
    }
    [Fact] public void A_theme_file_chooses_the_layout()
    {
        Assert.Equal(Arrangement.Blocks, _s.Import(Pack("""{ "nightglassTheme": 1, "name": "A", "layout": "blocks", "scene": "rods" }""")).Layout);
        Assert.Equal(Arrangement.Nightglass, _s.Import(Pack("""{ "nightglassTheme": 1, "name": "B" }""")).Layout);
        Assert.Equal(ThemeProblem.NotATheme, Refused(Pack("""{ "nightglassTheme": 1, "name": "C", "layout": "something else" }""")));
        Assert.Equal(7, BuiltInThemes.Consoles.Select(t => t.Layout).Distinct().Count());
        foreach (var kind in new Func<Theme, object>[] { t => t.Layout, t => t.Scene, t => t.Font, t => t.Music }) Assert.Equal(4, BuiltInThemes.Worlds.Select(kind).Distinct().Count()); // each world has its own of everything
        Assert.Equal((Arrangement.Nightglass, Lettering.Nightglass), _s.Import(Pack("""{ "launchrTheme": 1, "name": "C", "layout": "launchr", "font": "LAUNCHR" }""", file: "c.launchrtheme")) is var own ? (own.Layout, own.Font) : default);
    }
    [Fact] public void Built_in_themes_are_copied_and_never_changed()
    {
        var copy = _s.Save(BuiltInThemes.Colours[0] with { Name = "Mine" }); Assert.StartsWith("my-", copy.Id);
        _s.Delete(BuiltInThemes.Colours[0]); Assert.Equal("Midwatch", _s.Find("Midwatch")!.Name); Assert.Equal("Mine", _s.Find(copy.Id)!.Name); Assert.Null(_s.Find("my-gone"));
        copy = _s.Save(copy with { Name = "Mine 2" }); Assert.Equal("Mine 2", Assert.Single(_s.List()).Name);
    }
    [Fact] public void A_theme_that_nobody_could_read_is_put_right()
    {
        var t = _s.Import(Pack("""{ "nightglassTheme": 1, "name": "Fog\n", "background": "#808080", "surface": "#7F7F7F", "text": "#818181", "quiet": "red", "accent": "#808080", "corners": 99, "scene": "waves", }"""));
        Assert.Equal(("Fog", 1.5, Scene.Waves), (t.Name, t.Corners, t.Scene));
        Rgb C(string s) => Rgb.Parse(s)!.Value;
        Assert.True(C(t.Text).Contrast(C(t.Background)) >= 4.5); Assert.True(C(t.Text).Contrast(C(t.Surface)) >= 4.5); Assert.True(C(t.Quiet).Contrast(C(t.Background)) >= 3); Assert.True(C(t.Accent).Contrast(C(t.Background)) >= 2);
    }
    [Fact] public void Anything_that_is_not_a_theme_is_refused_and_leaves_nothing()
    {
        Assert.Equal(ThemeProblem.NotATheme, Refused(Pack("""{ "name": "x" }"""))); Assert.Equal(ThemeProblem.NotATheme, Refused(Pack("[1]"))); Assert.Equal(ThemeProblem.NotATheme, Refused(Pack("""{ "nightglassTheme": 1, "scene": "fire" }""")));
        Assert.Equal(ThemeProblem.TooNew, Refused(Pack("""{ "nightglassTheme": 2 }""")));
        Assert.Equal(ThemeProblem.BadPicture, Refused(Pack("""{ "nightglassTheme": 1 }""", "MZ program"u8.ToArray())));
        var huge = (byte[])Png.Clone(); huge[17] = 1; Assert.Equal(ThemeProblem.BadPicture, Refused(Pack("""{ "nightglassTheme": 1 }""", huge)));
        Assert.Equal(ThemeProblem.TooLarge, Refused(Pack("""{ "nightglassTheme": 1 }""" + new string(' ', 70000))));
        Assert.Equal(ThemeProblem.TooLarge, Refused(Pack("""{ "nightglassTheme": 1 }""", new byte[21 << 20]))); // small in the zip, large outside
        _d.Write("down/y.ngtheme", "no zip"); Assert.Equal(ThemeProblem.NotATheme, Refused(Path.Combine(_d.Folder("down"), "y.ngtheme")));
        Assert.Empty(_s.List());
        _s.Import(Pack("""{ "nightglassTheme": 1, "name": "ok" }""", Png, "../../evil.png")); Assert.Null(Assert.Single(_s.List()).Picture); Assert.Empty(Directory.GetFiles(_d.Folder("themes"), "*evil*"));
    }

    [Fact]
    public void The_example_in_the_guide_works()
    {
        var root = AppContext.BaseDirectory; while (!Directory.Exists(Path.Combine(root, "src"))) root = Path.GetDirectoryName(root)!;
        var guide = File.ReadAllText(Path.Combine(root, "docs", "THEMES.md")).Replace("\r", "");
        var from = guide.IndexOf("```json\n") + 8;
        var dir = Directory.CreateTempSubdirectory().FullName; var file = Path.Combine(dir, "theme.json"); File.WriteAllText(file, guide[from..guide.IndexOf("```", from)]);
        var t = new ThemeStore(Path.Combine(dir, "themes"), _ => { }).Import(file);
        Assert.Equal(("Low Tide", "#FFC27A", Scene.Waves, .6, TileShape.Square, true), (t.Name, t.Accent, t.Scene, t.Corners, t.Tiles, t.SceneOnHome));
        foreach (var layout in Enum.GetNames<Arrangement>().Skip(1)) Assert.Contains($"| `{layout.ToLowerInvariant()}` |", guide);
        foreach (var word in Enum.GetNames<Tune>().Concat(Enum.GetNames<Lettering>().Skip(1))) Assert.Contains($"`{word.ToLowerInvariant()}`", guide);
        foreach (var scene in Enum.GetNames<Scene>()) Assert.Contains($"`{scene.ToLowerInvariant()}`", guide);
        Directory.Delete(dir, true);
    }
}
