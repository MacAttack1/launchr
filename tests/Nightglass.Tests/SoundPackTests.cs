using System.IO.Compression;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Music;
using Nightglass.Core.Themes;
namespace Nightglass.Tests;

public sealed class SoundPackTests : IDisposable
{
    readonly TempDir _d = new(); readonly AppSettings _s = new(); readonly MusicChoice _music; readonly SoundPacks _packs;
    static Theme Ps(string id) => BuiltInThemes.Consoles.First(t => t.Id == id);
    public SoundPackTests() { _music = new(_s, _d.Folder("music")); _packs = new(_s, _d.Folder("sounds"), _music); }
    public void Dispose() => _d.Dispose();
    string Kept(Theme t, Cue c) => SoundPacks.File(_packs.FolderOf(t)!, c) is { } f ? File.ReadAllText(f) : "";
    string Folder(string name, params string[] files) { var f = _d.Folder(name); foreach (var x in files) File.WriteAllText(Path.Combine(f, x), x); return f; }

    [Fact] public void Files_find_their_moment_by_the_names_they_usually_have()
    {
        var t = Ps("PS3");
        Assert.Equal(7, _packs.Import(t, Folder("a", "03 - SND Cursor.flac", "04 - SND Decide.flac", "07_-_SND_Cancel.flac", "06 - SND Option.flac", "01 - Coldboot Stereo.flac", "02 - Coldboot Multi.flac", "12 - SND Trophy.flac", "10 - SND System Ng.flac", "13 - SND Error.flac", "notes.txt")));
        Assert.Equal(("03 - SND Cursor.flac", "04 - SND Decide.flac", "07_-_SND_Cancel.flac", "06 - SND Option.flac"), (Kept(t, Cue.Move), Kept(t, Cue.Select), Kept(t, Cue.Back), Kept(t, Cue.Open)));
        Assert.Equal(("01 - Coldboot Stereo.flac", "12 - SND Trophy.flac", "10 - SND System Ng.flac"), (Kept(t, Cue.Start), Kept(t, Cue.Done), Kept(t, Cue.Fail)));
        Assert.Equal("a", _packs.NameOf(t)); Assert.Null(_packs.FolderOf(Ps("PS2")));
        t = Ps("PS4"); _packs.Import(t, Folder("b", "40. Src7 Cursol Refine C.mp3", "04. Src11 Decide Refine D.mp3", "03. Src10 Cancel Refine D.mp3", "09. Src16 Se Enter Menu.mp3", "43. Ps4 Startup.mp3", "21. Src27 Se Msg Trophy.mp3"));
        Assert.All(new[] { Cue.Move, Cue.Select, Cue.Back, Cue.Open, Cue.Start, Cue.Done }, c => Assert.NotEqual("", Kept(t, c))); Assert.Equal("", Kept(t, Cue.Fail));
        t = Ps("XboxFirst"); _packs.Import(t, Folder("c", "48 Global A Button Select.mp3", "49 Global B Button Back.mp3", "58 Global Scroll Beep.mp3"));
        Assert.StartsWith("58", Kept(t, Cue.Move)); Assert.StartsWith("48", Kept(t, Cue.Select));
    }

    [Fact] public void Music_in_a_pack_becomes_the_themes_music_and_a_second_pack_adds_to_the_first()
    {
        var t = Ps("PS2");
        _packs.Import(t, Folder("sounds in", "move.wav", "select.wav")); Assert.Null(_music.FileOf(t)); Assert.Equal(Tune.Depths, _music.Wish(t)!.Tune);
        _packs.Import(t, Folder("music in", "02. Menu.mp3", "select.wav"));
        Assert.Equal("move.wav", Kept(t, Cue.Move)); Assert.Equal("02. Menu.mp3", File.ReadAllText(_music.FileOf(t)!)); Assert.Equal(_music.FileOf(t), _music.Wish(t)!.File);
        _music.Choose(t, (Tune?)null); Assert.Null(_music.FileOf(t)); Assert.Empty(Directory.GetFiles(_d.Folder("music")));
        _packs.Remove(t); Assert.Null(_packs.FolderOf(t));
        _s.Music = false; Assert.Null(_music.Wish(t));
    }

    [Fact] public void Packs_of_the_device_become_the_default_of_their_theme_once()
    {
        var place = _d.Folder("packs"); var (ps4, ps3, ps2) = (Ps("PS4"), Ps("PS3"), Ps("PS2")); int Take() => _packs.TakeDefaults([place + "none", place], BuiltInThemes.All, _ => { });
        void Pack(string name) { using var z = ZipFile.Open(Path.Combine(place, name), ZipArchiveMode.Create); foreach (var n in new[] { "music.flac", "start.flac" }) { using var w = new StreamWriter(z.CreateEntry(n).Open()); w.Write(name); } }
        Pack("PS4 sounds.launchrsounds"); Pack("ps3.ngsounds"); Pack("PS2 mine.launchrsounds"); Directory.CreateDirectory(Path.Combine(place, "unpacked")); File.Move(Path.Combine(place, "PS4 sounds.launchrsounds"), Path.Combine(place, "unpacked", "PS4 sounds.launchrsounds")); Pack("XboxSeries.zip"); Pack("Holiday.launchrsounds"); File.WriteAllText(Path.Combine(place, "PS5 broken.launchrsounds"), "x");
        _music.Choose(ps2, Tune.Neon); // the user's own choice stays
        Assert.Equal(2, Take()); Assert.Equal("PS4 sounds.launchrsounds", File.ReadAllText(_music.Wish(ps4)!.File!)); Assert.Equal("PS4 sounds.launchrsounds", Kept(ps4, Cue.Start)); Assert.NotNull(_music.FileOf(ps3));
        Assert.Equal(Tune.Neon, _music.TuneOf(ps2)); Assert.Null(_packs.FolderOf(Ps("XboxSeries"))); Assert.Null(_packs.FolderOf(Ps("PS5"))); Assert.Null(_music.FileOf(Ps("PS5")));
        File.Delete(Path.Combine(place, "ps3.ngsounds")); Pack("ps3.launchrsounds"); Assert.Equal(1, Take()); Assert.Equal("ps3.launchrsounds", Kept(ps3, Cue.Start)); // a newer one of the same name
        _packs.Remove(ps4); _music.Choose(ps4, (Tune?)null); Assert.Equal(0, Take()); Assert.Null(_packs.FolderOf(ps4));
    }

    [Fact] public void A_zip_is_read_by_name_only_and_a_wrong_one_changes_nothing()
    {
        var t = Ps("PS5"); var zip = Path.Combine(_d.Folder("z"), "Mine.ngsounds");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create)) foreach (var n in new[] { "../../move.wav", "in/back.wav", "evil.exe" }) { using var w = new StreamWriter(z.CreateEntry(n).Open()); w.Write(n); }
        Assert.Equal(2, _packs.Import(t, zip)); Assert.Equal(2, Directory.GetFiles(_packs.FolderOf(t)!).Length); Assert.Equal("../../move.wav", Kept(t, Cue.Move));
        File.WriteAllText(Path.Combine(_d.Folder("z"), "bad.zip"), "x"); Assert.Throws<IOException>(() => _packs.Import(t, Path.Combine(_d.Folder("z"), "bad.zip"))); Assert.Equal("Mine", _packs.NameOf(t)); Assert.Equal("../../move.wav", Kept(t, Cue.Move));
        Assert.Throws<IOException>(() => _packs.Import(t, Folder("nothing", "holiday.mp3")));
        Folder("look/PS2 sounds", "cursor.mp3"); Folder("look/Photos", "a.jpg"); Assert.Equal(["Mine.ngsounds", "PS2 sounds"], SoundPacks.Look([_d.Folder("look"), _d.Folder("z"), "/none"]).Select(x => x.Name).Order());
    }
}
