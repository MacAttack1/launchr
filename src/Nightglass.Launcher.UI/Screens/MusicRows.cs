using Nightglass.Core.Music;
using Nightglass.Core.Themes;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>The rows about menu music, in Settings and in the theme maker.</summary>
static class MusicRows
{
    /// <summary>The pieces keep their names in every language.</summary>
    public static string Say(Tune t) => t switch
    {
        Tune.Glimmer => "Glimmer (PS5)", Tune.Tide => "Tide (PS4)", Tune.Ribbon => "Ribbon (PS3)", Tune.Depths => "Depths (PS2)", Tune.Lounge => "Lounge (Xbox Series)", Tune.Sunroom => "Sunroom (Xbox 360)", Tune.Reactor => "Reactor (Xbox)", Tune.Neon => "Neon", Tune.Coin => "Coin", Tune.Trail => "Trail", Tune.Lamplight => "Lamplight", Tune.Checkout => "Checkout (No Late Fees)", _ => T("None")
    };

    public static ValueRow Loudness(LauncherState st)
    {
        var s = st.S.Settings;
        ValueRow row = null!;
        void Show() { row.Percent = s.Music ? s.MusicVolume : 0; row.Value = s.Music && s.MusicVolume > 0 ? $"{s.MusicVolume}%" : T("Off"); st.S.SaveSettings(); st.Raise(); }
        row = new ValueRow(T("Menu music"), s.Music && s.MusicVolume > 0 ? $"{s.MusicVolume}%" : T("Off"), bar: true, icon: "music") { Percent = s.Music ? s.MusicVolume : 0, Adjust = d => { s.MusicVolume = Math.Clamp((int)row.Percent + d, 0, 100); s.Music = true; Show(); } };
        row.Click += (_, _) => { if (s.Music && s.MusicVolume > 0) s.Music = false; else { s.Music = true; if (s.MusicVolume == 0) s.MusicVolume = 70; } Show(); };
        return row;
    }

    static Theme Now => Sky.Current.Theme;
    public static string Chosen(LauncherState st) => st.Music.FileOf(Now) is { } f ? Path.GetFileNameWithoutExtension(f) : Say(st.Music.TuneOf(Now));

    public static void Choose(LauncherState st, ScreenHost host, Action done)
    {
        var (music, theme) = (st.Music, Now);
        var own = music.FileOf(theme);
        void Take(Action change) { change(); st.S.SaveSettings(); st.Raise(); done(); }
        List<(string, bool, Action)> all = [.. Enum.GetValues<Tune>().Select(t => (Say(t), own is null && t == music.TuneOf(theme), (Action)(() => Take(() => music.Choose(theme, t == theme.Music ? null : t)))))];
        if (own is not null) all.Insert(0, (Path.GetFileNameWithoutExtension(own), true, () => { }));
        all.Add((T("A file of your own"), false, () => Avalonia.Threading.Dispatcher.UIThread.Post(() => Files(st, host, theme, done))));
        host.Push(new PickerDialog(T("Music for this theme"), all));
    }

    /// <summary>The user's own sounds for moving, choosing and so on.</summary>
    public static void ChooseSounds(LauncherState st, ScreenHost host, Action done)
    {
        var theme = Now;
        void Own() { st.Packs.Remove(theme); st.S.SaveSettings(); Sounds.Use(null); done(); }
        var name = st.Packs.NameOf(theme);
        List<(string, bool, Action)> all = [(Core.Infrastructure.Product.Name, name is null, Own)];
        if (name is not null) all.Add((name, true, () => { }));
        var found = SoundPacks.Look(st.ShareFolders().Select(p => p.Path).Append(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)));
        all.AddRange(found.Take(40).Select(f => (T("Import {0}", f.Name), false, (Action)(() => Take(f.Path, f.Name)))));
        if (found.Count == 0) all.Add((T("How to use your own sounds"), false, () => Avalonia.Threading.Dispatcher.UIThread.Post(() => host.Push(new ConfirmDialog(T("Your own sounds"), T("Put a zip file or a folder with sounds into Downloads, Music or on a USB stick. Name the files move, select, back, open, start, done, fail and music. Leave out what you do not have."), (T("Done"), null, false))))));
        host.Push(new PickerDialog(T("Sounds for this theme"), all));
        async void Take(string path, string label)
        {
            try { var n = await Task.Run(() => st.Packs.Import(theme, path)); st.S.SaveSettings(); Sounds.Use(st.Packs.FolderOf(theme), again: true); st.Raise(); done(); st.Tell(T("{0} sounds are in use now.", n)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { st.S.Log($"Sound pack: {e.Message}"); st.Tell(T("{0} could not be used.", label)); }
        }
    }

    static void Files(LauncherState st, ScreenHost host, Theme theme, Action done)
    {
        var found = new List<FileInfo>();
        foreach (var f in st.ShareFolders().Select(p => p.Path).Append(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            try { if (Directory.Exists(f)) found.AddRange(new DirectoryInfo(f).EnumerateFiles().Where(i => MusicChoice.Kinds.Contains(i.Extension.ToLowerInvariant()))); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (found.Count == 0) { host.Push(new ConfirmDialog(T("No music found"), T("Put an MP3, M4A, FLAC, WAV or WMA file into Music or Downloads, or plug in a USB stick or SD card that has one."), (T("Done"), null, false))); return; }
        host.Push(new PickerDialog(T("A file of your own"), found.OrderByDescending(f => f.LastWriteTimeUtc).Take(60).Select(f => (f.Name, false, (Action)(() => Copy(f))))));
        async void Copy(FileInfo f)
        {
            try { await Task.Run(() => st.Music.Choose(theme, f.FullName)); st.S.SaveSettings(); st.Raise(); done(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { st.S.Log($"Own music: {e.Message}"); st.Tell(T("{0} could not be used.", f.Name)); }
        }
    }
}
