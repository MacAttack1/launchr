using System.Globalization;
using Avalonia.Threading;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Downloads;
using Nightglass.Core.Library;
using Nightglass.Core.Performance;
using Nightglass.Core.Themes;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

public sealed record DriveSpace(string Root, string Name, long Free, long Total);

/// <summary>Why a store's window is open, when it is more than a look around.</summary>
/// <param name="Done">True as soon as the visit has reached its aim, so that the page can close by itself.</param>
/// <param name="Then">What goes on afterwards. Gets whether the aim was reached.</param>
public sealed record StoreVisit(Func<bool> Done, Action<bool> Then);

/// <summary>State and actions shared by the main window and the quick menu.</summary>
public sealed class LauncherState
{
    readonly LauncherServices services;
    public LauncherState(LauncherServices services)
    {
        this.services = services;
        ShareFolders = ReadShareFolders;
        Art = new(services.Info.Http, services.Paths.ArtCache, () => services.Settings.DownloadArtwork, services.Log);
        services.Downloads.Changed += list => Dispatcher.UIThread.Post(() => { if (list) Raise(); DownloadMoved?.Invoke(); });
        services.Downloads.Finished += i => Dispatcher.UIThread.Post(async () => { if (!Busy) Sounds.Play(Core.Music.Cue.Done); Tell(T("{0} is ready to play", i.Title)); await RefreshAsync(); });
        services.Downloads.Failed += i => Dispatcher.UIThread.Post(() => TellFailed(T("{0} could not be downloaded. Downloads shows why.", i.Title)));
    }
    public LauncherServices S => services;
    public ArtLoader Art { get; }
    public Core.Music.MusicChoice Music => field ??= new(services.Settings, services.Paths.Music);
    public Core.Music.SoundPacks Packs => field ??= new(services.Settings, services.Paths.Sounds, Music);
    public (string Key, string Title)? Running { get; private set; }
    public OperatingMode Mode { get; private set; } = OperatingMode.Gaming;
    /// <summary>Kept here because a language change rebuilds the screens.</summary>
    public int SettingsGroup { get; set; }
    /// <summary>What the overlay measured last. Null while it is off.</summary>
    public Core.Device.PerformanceSample? Measured { get; set; }
    public Core.Performance.SensorReading? Sensors { get; set; }
    public event Action? Changed;
    public event Action<string>? Notice;
    PerformanceProfileOverride? _override;
    sealed record PerformanceProfileOverride(PerformanceProfile? Previous);

    /// <summary>Raised after the language changed, so every screen is written again.</summary>
    public event Action? Relabelled;
    public event Action<Game?, View>? BackdropWanted;
    public void ShowBehind(Game? game, View view) => BackdropWanted?.Invoke(game, view);

    public void UseLanguage(string? code) { services.Settings.Language = code; services.SaveSettings(); L.Use(code); Relabelled?.Invoke(); }
    public void UseTheme(Theme theme) { services.Settings.Sky = theme.Id; services.Settings.SceneOnHome = null; services.SaveSettings(); Sky.Use(theme); Relabelled?.Invoke(); }
    /// <summary>Whether Home shows the theme's background, and not the game's picture: as the user chose, or else as the theme says.</summary>
    public bool SceneOnHome => services.Settings.SceneOnHome ?? Sky.Current.Theme.SceneOnHome;
    /// <summary>Folders through which themes come and go: Downloads, and every drive that can be taken out.</summary>
    public Func<IReadOnlyList<(string Name, string Path)>> ShareFolders { get; set; }
    List<(string, string)> ReadShareFolders()
    {
        var downloads = services.StoreHost.RegistryValue(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders", "{374DE290-123F-4565-9164-39C4925E467B}") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        var all = new List<(string, string)> { (T("Downloads"), downloads) };
        foreach (var d in DriveInfo.GetDrives()) try { if (d is { DriveType: DriveType.Removable, IsReady: true }) all.Add(($"{(d.VolumeLabel is { Length: > 0 } l ? l : T("Drive"))} ({d.Name.TrimEnd('\\')})", d.Name)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return all;
    }

    /// <summary>Sound packs that lie ready become the default of the theme they are named after.</summary>
    public void TakePacks() { if (Packs.TakeDefaults([Core.Infrastructure.AppPaths.DevicePacks, .. ShareFolders().Select(f => f.Path)], Core.Themes.BuiltInThemes.All, services.Log) > 0) services.SaveSettings(); }

    void TellFailed(string text) { if (!Busy) Sounds.Play(Core.Music.Cue.Fail); Tell(text); }
    public void Tell(string text) { lock (_notes) { _notes.Add((DateTime.Now, text)); if (_notes.Count > 40) _notes.RemoveAt(0); } Notice?.Invoke(text); }
    readonly List<(DateTime When, string Text)> _notes = [];
    /// <summary>What was told lately, oldest first.</summary>
    public IReadOnlyList<(DateTime When, string Text)> Notes { get { lock (_notes) return [.. _notes]; } }
    public void ClearNotes() { lock (_notes) _notes.Clear(); }
    /// <summary>What the graphics driver said last. Null until it was asked.</summary>
    public Core.Device.GraphicsState? Graphics { get; set; }

    /// <summary>The running game's entry in the library.</summary>
    public Game? RunningGame => Running is { } r ? services.Library.Games.FirstOrDefault(g => g.Key == r.Key) : null;
    /// <summary>The running game has a power profile of its own.</summary>
    public bool OwnProfile => RunningGame?.Record.PerformanceProfile is not null;
    /// <summary>From now on the running game uses its own power profile, beginning with the one in use, or again the one for everything.</summary>
    public void UseOwnProfile(bool on)
    {
        if (RunningGame is not { } g) return;
        if (on)
        {
            _override ??= new(services.System.ActiveProfile);
            var now = (services.System.ActiveProfile ?? PerformanceProfile.Balanced).ToString();
            services.Library.Update(g.Key, r => r.PerformanceProfile = now);
        }
        else { services.Library.Update(g.Key, r => r.PerformanceProfile = null); EndOverride(); }
    }
    /// <summary>A profile was chosen while the running game has its own: it is then meant for that game alone.</summary>
    public bool KeepForGame(PerformanceProfile? p)
    {
        if (!OwnProfile || RunningGame is not { } g) return false;
        services.Library.Update(g.Key, r => r.PerformanceProfile = p?.ToString());
        return true;
    }
    public void Raise() => Changed?.Invoke();

    /// <summary>A download got further. The list itself is unchanged.</summary>
    public event Action? DownloadMoved;
    /// <summary>True from the press on Play until the game has ended.</summary>
    public bool Busy => Running is not null || _starting is not null;
    Game? _starting, _played;

    /// <summary>The first look at the library, and everything that goes on by itself from then on.</summary>
    public async Task BeginAsync()
    {
        await RefreshAsync();
        services.Downloads.Start();
        foreach (var a in services.Accounts)
            try { await Task.Run(() => a.UpdateListAsync(force: false)); } catch (Exception e) { services.Log($"List of {a.StoreId}: {e.Message}"); }
        await RefreshQuietlyAsync();
    }

    public async void Play(Game game)
    {
        if (_starting is not null) return;
        if (Running is { } r) { Tell(r.Key == game.Key ? T("{0} is already running.", r.Title) : T("Close {0} before starting another game.", r.Title)); return; }
        if (Enum.TryParse<PerformanceProfile>(game.Record.PerformanceProfile, out var profile) && profile != services.System.ActiveProfile)
        {
            _override = new(services.System.ActiveProfile);
            if (!services.System.ApplyProfile(profile)) Tell(T("The performance profile for this game could not be applied."));
        }
        _starting = _played = game;
        if (!services.Settings.DownloadWhilePlaying) services.Downloads.Hold(true);
        Launching?.Invoke(game);
        // What the store's own program would do first: runtimes that the game needs, and saves from the cloud.
        if (!game.Record.ThroughStore && services.Account(game.Preferred.StoreId) is { SignedIn: true } account)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try { await Task.Run(() => account.BeforePlayAsync(game.Preferred, limit.Token)); }
            catch (Exception e) { services.Log($"Before {game.Title}: {e.Message}"); }
        }
        services.Windows.AllowNextForeground();
        Send(new LaunchGameRequest(game.Key, game.Title, game.EffectiveLaunch));
    }

    public void OpenStore(IStoreProvider store)
    {
        if (store.OpenClient(services.StoreHost) is not { } launch) { Tell(T("{0} could not be opened.", store.DisplayName)); return; }
        StoreWanted?.Invoke(store, launch, null);
    }

    public void Visit(IStoreProvider store, LaunchSpec launch) => StoreWanted?.Invoke(store, launch, null);
    public static string SignInProgram { get; } = Path.Combine(AppContext.BaseDirectory, Machine.Linux ? "Nightglass.SignIn.Linux" : "Nightglass.SignIn.exe");
    /// <summary>Shows the store's own sign-in page. For stores that LAUNCHR uses without their program.</summary>
    public void SignIn(IStoreProvider store, Action? then = null)
    {
        if (services.Account(store.Id) is not { } account) { OpenStore(store); return; }
        if (!services.System.Online) { Tell(T("Connect to the internet first.")); return; }
        StoreWanted?.Invoke(store, new(LaunchKind.Executable, SignInProgram, store.Id, ProcessRoot: SignInProgram), new(() => account.SignedIn, ok => { if (ok) then?.Invoke(); }));
    }

    /// <summary>
    /// Downloads a game, or brings it up to date, without leaving the launcher. Stores without a way to do that show their
    /// own window inside the launcher instead.
    /// </summary>
    public void Install(Game game)
    {
        var source = game.Preferred;
        if (!services.Downloads.CanDownload(source.StoreId)) { InstallInStore(game); return; }
        if (services.Account(source.StoreId) is { SignedIn: false } && Store(source.StoreId) is { } store) { SignIn(store, () => Queue(source, game)); return; }
        Queue(source, game);
    }
    void Queue(StoreGame source, Game game)
    {
        services.Downloads.Add(source, game.Key, Target());
        Tell(services.Downloads.Active is { } a && a.Id != source.StoreId + ":" + source.GameId ? T("{0} is in the queue", game.Title) : T("{0} is downloading", game.Title));
    }
    /// <summary>Drives that can take games, the one with Windows first.</summary>
    public Func<IReadOnlyList<DriveSpace>> Drives { get; set; } = ReadDrives;
    static List<DriveSpace> ReadDrives()
    {
        var windows = Path.GetPathRoot(Environment.SystemDirectory);
        var found = new List<DriveSpace>();
        foreach (var d in DriveInfo.GetDrives())
            try { if (d is { DriveType: DriveType.Fixed or DriveType.Removable, IsReady: true, TotalSize: > 16L << 30 }) found.Add(new(d.Name, $"{(d.VolumeLabel is { Length: > 0 } l ? l : T("Drive"))} ({d.Name.TrimEnd('\\')})", d.AvailableFreeSpace, d.TotalSize)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // taken out just now
        return [.. found.OrderByDescending(d => d.Root == windows)];
    }
    /// <summary>Where new games go: the chosen drive while it is there, otherwise the one with Windows.</summary>
    string Target() { var all = Drives(); return (all.FirstOrDefault(d => d.Root == services.Settings.DownloadDrive) ?? all.FirstOrDefault())?.Root ?? Path.GetPathRoot(Environment.SystemDirectory) ?? ""; }

    public IStoreProvider? Store(string id) => services.Stores.FirstOrDefault(s => s.Id == id);
    public DownloadItem? Download(Game game) => services.Downloads.Find(game.Sources);
    public Game? GameOf(DownloadItem item) => services.Library.Games.FirstOrDefault(g => g.Key == item.GameKey) ?? services.Library.Games.FirstOrDefault(g => g.Sources.Any(s => s.StoreId == item.StoreId && s.GameId == item.GameId));

    /// <summary>Signs in and tries again, for a download that needs an account.</summary>
    public void SignInFor(DownloadItem item) { if (Store(item.StoreId) is { } store) { if (services.Account(item.StoreId) is null) { StoreWanted?.Invoke(store, store.OpenClient(services.StoreHost) ?? new(LaunchKind.Uri, "steam://open/games"), new(() => false, _ => services.Downloads.Resume(item))); } else SignIn(store, () => services.Downloads.Resume(item)); } }

    /// <summary>Asks the store that owns the game to install it. The store shows its own questions, such as the drive.</summary>
    public void InstallInStore(Game game)
    {
        if (services.Stores.FirstOrDefault(s => s.Id == game.Preferred.StoreId) is not { } store) return;
        StoreWanted?.Invoke(store, game.Preferred.Launch with { ProcessRoot = store.OpenClient(services.StoreHost)?.ProcessRoot }, null);
    }
    /// <summary>Epic Games' titles refuse to start while they are out of date, so those are brought up to date first.</summary>
    public bool MustUpdate(Game g) => g.Installed && g.Preferred.State == InstallState.UpdateRequired && !g.Record.ThroughStore && services.Account(g.Preferred.StoreId) is { SignedIn: true };
    public void PlayOrOpen(Game game, ScreenHost host) { if (game.Installed && !MustUpdate(game)) Play(game); else host.Push(new GameScreen(this, game)); }

    /// <summary>A store's window is wanted inside the launcher.</summary>
    public event Action<IStoreProvider, LaunchSpec, StoreVisit?>? StoreWanted;
    public Action BringForward { get; set; } = () => { };
    /// <summary>False while the quick menu is open, which must stay in front.</summary>
    public bool MayRaise { get; set; } = true;

    readonly HashSet<string> _listWritten = [];
    /// <summary>
    /// Looks for games after a store was used. Steam writes down what the account owns when it closes, so after the first
    /// sign-in it is closed once in the background and started again without a window.
    /// </summary>
    public async Task ReadLibraryAsync(IStoreProvider store, string? folder)
    {
        if (services.Account(store.Id) is { SignedIn: true } account)
            try { await Task.Run(() => account.UpdateListAsync(force: true)); } catch (Exception e) { services.Log($"List of {store.DisplayName}: {e.Message}"); Tell(T("The list of games from {0} could not be read. Try again later.", store.DisplayName)); }
        await RefreshAsync();
        if (Busy || services.Downloads.Active?.StoreId == store.Id || folder is null || _listWritten.Contains(store.Id)) return;
        if (await Task.Run(() => store.WriteList(services.StoreHost)) is not { } list) return;
        _listWritten.Add(store.Id); // once is enough, also for an account without games
        services.Log($"{store.DisplayName} is restarted once so that it writes its list of games");
        await Task.Run(async () =>
        {
            services.StoreWindows.Start(list.Quit);
            for (var i = 0; i < 60 && services.StoreWindows.AnyRunning(folder); i++) await Task.Delay(500);
            if (services.StoreWindows.AnyRunning(folder)) services.Log($"{store.DisplayName} did not close in time");
        });
        await RefreshAsync();
        services.StoreWindows.Start(list.Restart);
    }

    public async void Send(SessionMessage message)
    {
        try { await services.Session.SendAsync(message); }
        catch (Exception e) { services.Log($"Send {message.GetType().Name}: {e.Message}"); Settle(); EndOverride(); LaunchSettled?.Invoke(); Tell(T("The background service is not answering. Restart the device if this continues.")); }
    }

    public void OnMessage(SessionMessage message)
    {
        if (message is GameStarted or GameEnded or RequestFailed or ModeChanged) LaunchSettled?.Invoke();
        switch (message)
        {
            case GameStarted g: Running = (g.GameKey, g.Title); Art.Clear(); NightScene.Clear(); PictureMemory.Tidy(); _starting = null; if (!services.Settings.DownloadWhilePlaying) services.Downloads.Hold(true); break;
            case GameEnded g:
                if (Running is { } r && g.Seconds == 0) Tell(_played is { Preferred.StoreLaunch: not null, Record.ThroughStore: false } p && p.Key == g.GameKey ? T("{0} did not start. In Manage you can start it through its store instead.", r.Title) : T("{0} did not start. Its store may need attention in Desktop Mode.", r.Title));
                Running = null;
                Settle();
                if (g.Seconds > 0 && _played is { Record.ThroughStore: false } ended && ended.Key == g.GameKey && services.Account(ended.Preferred.StoreId) is { SignedIn: true } account) AfterPlay(account, ended.Preferred);
                EndOverride();
                if (g.Seconds > 0) services.Library.RecordSession(g.GameKey, g.Seconds, DateTimeOffset.Now);
                _ = RefreshAsync(); // a store may have installed or updated something
                break;
            case ModeChanged m: Mode = m.Mode; break;
            case RequestFailed f: if (Running is null) { Settle(); EndOverride(); } TellFailed(f.Message); break;
            default: return;
        }
        Raise();
    }

    void Settle() { _starting = null; if (Running is null) services.Downloads.Hold(false); }
    async void AfterPlay(IStoreAccount account, StoreGame game) { try { await Task.Run(() => account.AfterPlayAsync(game)); } catch (Exception e) { services.Log($"After {game.Title}: {e.Message}"); } }

    void EndOverride()
    {
        if (_override is not { } o) return;
        _override = null;
        if (o.Previous is { } p) services.System.ApplyProfile(p); else services.System.RestoreOriginalPower();
    }

    /// <summary>Done when nothing moves over the whole screen, so that the pages may be drawn again.</summary>
    public Task Calm { get; set; } = Task.CompletedTask;
    public async Task RefreshAsync() { await Task.Run(() => services.Library.Refresh(services.Stores, services.StoreHost)); if (Calm.IsCompleted) Raise(); else _ = Later(); async Task Later() { await Calm; Raise(); } }
    /// <summary>For regular looks: the screens are only drawn again when something changed.</summary>
    public async Task RefreshQuietlyAsync() { if (await Task.Run(() => services.Library.Refresh(services.Stores, services.StoreHost))) Raise(); }

    public void ToggleFavorite(Game g) { services.Library.Update(g.Key, r => r.Favorite = !r.Favorite); Tell(g.Record.Favorite ? T("{0} added to favourites", g.Title) : T("{0} removed from favourites", g.Title)); Raise(); }
    public string StoreName(string id) => id == "manual" ? T("Added by you") : services.Stores.FirstOrDefault(s => s.Id == id)?.DisplayName ?? id;

    /// <summary>The game came up, failed or was refused, so nothing has to cover the wait any more.</summary>
    public event Action? LaunchSettled;
    public event Action<Game>? Launching;

    public static string Day(Game g, DateTimeOffset now)
    {
        if (g.LastPlayed is not { } t) return T("Never");
        var days = (now.LocalDateTime.Date - t.LocalDateTime.Date).Days;
        return days switch { <= 0 => T("Today"), 1 => T("Yesterday"), < 7 => T("{0} days ago", days), _ => t.LocalDateTime.ToString(t.Year == now.Year ? "d MMMM" : "d MMM yyyy", CultureInfo.CurrentCulture) };
    }
    /// <summary>What a download is doing, in a few words.</summary>
    public string Say(DownloadItem i) => i.State switch
    {
        DownloadState.Running => ProgressPanel.Now(this, i) is var (what, share) && share is { } f ? i.Phase == DownloadPhase.Installing ? T("Installing, {0:P0}", Math.Floor(f * 100) / 100) : T("Downloading, {0:P0}", Math.Floor(f * 100) / 100) : what,
        DownloadState.Waiting => services.Downloads.Held ? T("Waits until your game ends") : services.Downloads.Offline ? T("Waits for the internet") : i.Tries > 0 ? T("Tries again soon") : T("In the queue"),
        DownloadState.Paused => T("Paused"), DownloadState.Done => T("Ready to play"),
        _ => i.Problem switch
        {
            DownloadProblem.SignIn => T("Sign in to {0} first", StoreName(i.StoreId)), DownloadProblem.Space => T("Not enough free space"),
            DownloadProblem.NotStarted => T("{0} did not take the download", StoreName(i.StoreId)), _ => T("The download stopped")
        }
    };
    public static string Size(double bytes) => bytes >= 1e9 ? T("{0} GB", (bytes / 1073741824).ToString("0.0", CultureInfo.CurrentCulture)) : T("{0} MB", (bytes / 1048576).ToString("0", CultureInfo.CurrentCulture));
    public static string State(Game g) => g.Preferred switch
    {
        { State: InstallState.Downloading, DownloadProgress: { } p } => T("Downloading, {0:P0}", p), { State: InstallState.Downloading } => T("Downloading"), { State: InstallState.UpdateRequired } => T("Update needed"), { State: InstallState.NotInstalled } => T("Not installed"), _ => ""
    };
}

public static class ProfileNames
{
    public static string Name(this PerformanceProfile p) => p switch { PerformanceProfile.BatterySaver => T("Battery saver"), PerformanceProfile.Balanced => T("Balanced"), PerformanceProfile.Performance => T("Performance"), _ => T("Maximum performance") };
}
