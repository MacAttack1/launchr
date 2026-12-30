using System.Globalization;
using Nightglass.Contracts;
using Nightglass.Core.Library;
using Nightglass.Core.Performance;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>State and actions shared by the main window and the quick menu.</summary>
public sealed class LauncherState(LauncherServices services)
{
    public LauncherServices S => services;
    public ArtLoader Art { get; } = new(services.Info.Http, services.Paths.ArtCache, () => services.Settings.DownloadArtwork, services.Log);
    public (string Key, string Title)? Running { get; private set; }
    public OperatingMode Mode { get; private set; } = OperatingMode.Gaming;
    /// <summary>Kept here because a language change rebuilds the screens.</summary>
    public int SettingsGroup { get; set; }
    public event Action? Changed;
    public event Action<string>? Notice;
    PerformanceProfileOverride? _override;
    sealed record PerformanceProfileOverride(PerformanceProfile? Previous);

    /// <summary>Raised after the language changed, so every screen is written again.</summary>
    public event Action? Relabelled;
    public event Action<Game?, View>? BackdropWanted;
    public void ShowBehind(Game? game, View view) => BackdropWanted?.Invoke(game, view);

    public void UseLanguage(string? code) { services.Settings.Language = code; services.SaveSettings(); L.Use(code); Relabelled?.Invoke(); }
    public void UseSky(string id) { services.Settings.Sky = id; services.SaveSettings(); Sky.Use(id); }

    public void Tell(string text) => Notice?.Invoke(text);
    public void Raise() => Changed?.Invoke();

    public void Play(Game game)
    {
        if (Running is { } r) { Tell(r.Key == game.Key ? T("{0} is already running.", r.Title) : T("Close {0} before starting another game.", r.Title)); return; }
        if (Enum.TryParse<PerformanceProfile>(game.Record.PerformanceProfile, out var profile) && profile != services.System.ActiveProfile)
        {
            _override = new(services.System.ActiveProfile);
            if (!services.System.ApplyProfile(profile)) Tell(T("The performance profile for this game could not be applied."));
        }
        services.Windows.AllowNextForeground();
        Launching?.Invoke(game);
        Send(new LaunchGameRequest(game.Key, game.Title, game.EffectiveLaunch));
    }

    public void OpenStore(IStoreProvider store)
    {
        if (store.OpenClient(services.StoreHost) is not { } launch) { Tell(T("{0} could not be opened.", store.DisplayName)); return; }
        StoreWanted?.Invoke(store, launch);
    }

    /// <summary>Asks the store that owns the game to install it. The store shows its own questions, such as the drive.</summary>
    public void Install(Game game)
    {
        if (services.Stores.FirstOrDefault(s => s.Id == game.Preferred.StoreId) is not { } store) return;
        StoreWanted?.Invoke(store, game.Preferred.Launch with { ProcessRoot = store.OpenClient(services.StoreHost)?.ProcessRoot });
    }
    public void PlayOrOpen(Game game, ScreenHost host) { if (game.Installed) Play(game); else host.Push(new GameScreen(this, game)); }

    /// <summary>A store's window is wanted inside the launcher.</summary>
    public event Action<IStoreProvider, LaunchSpec>? StoreWanted;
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
        await RefreshAsync();
        if (Running is not null || folder is null || _listWritten.Contains(store.Id)) return;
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
        catch (Exception e) { services.Log($"Send {message.GetType().Name}: {e.Message}"); EndOverride(); LaunchSettled?.Invoke(); Tell(T("The background service is not answering. Restart the device if this continues.")); }
    }

    public void OnMessage(SessionMessage message)
    {
        if (message is GameStarted or GameEnded or RequestFailed or ModeChanged) LaunchSettled?.Invoke();
        switch (message)
        {
            case GameStarted g: Running = (g.GameKey, g.Title); break;
            case GameEnded g:
                if (Running is { } r && g.Seconds == 0) Tell(T("{0} did not start. Its store may need attention in Desktop Mode.", r.Title));
                Running = null;
                EndOverride();
                if (g.Seconds > 0) services.Library.RecordSession(g.GameKey, g.Seconds, DateTimeOffset.Now);
                _ = RefreshAsync(); // a store may have installed or updated something
                break;
            case ModeChanged m: Mode = m.Mode; break;
            case RequestFailed f: if (Running is null) EndOverride(); Tell(f.Message); break;
            default: return;
        }
        Raise();
    }

    void EndOverride()
    {
        if (_override is not { } o) return;
        _override = null;
        if (o.Previous is { } p) services.System.ApplyProfile(p); else services.System.RestoreOriginalPower();
    }

    public async Task RefreshAsync() { await Task.Run(() => services.Library.Refresh(services.Stores, services.StoreHost)); Raise(); }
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
    public static string State(Game g) => g.Preferred switch
    {
        { State: InstallState.Downloading, DownloadProgress: { } p } => T("Downloading, {0:P0}", p), { State: InstallState.Downloading } => T("Downloading"), { State: InstallState.UpdateRequired } => T("Update needed"), { State: InstallState.NotInstalled } => T("Not installed"), _ => ""
    };
}

public static class ProfileNames
{
    public static string Name(this PerformanceProfile p) => p switch { PerformanceProfile.BatterySaver => T("Battery saver"), PerformanceProfile.Balanced => T("Balanced"), PerformanceProfile.Performance => T("Performance"), _ => T("Maximum performance") };
}
