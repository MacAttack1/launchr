using System.Globalization;
using Vela.Contracts;
using Vela.Core.Library;
using Vela.Core.Performance;
using Vela.Launcher.UI.Controls;
namespace Vela.Launcher.UI.Screens;

/// <summary>State and actions shared by the main window and the quick menu.</summary>
public sealed class LauncherState(LauncherServices services)
{
    public LauncherServices S => services;
    public ArtLoader Art { get; } = new(services.Paths.ArtCache, () => services.Settings.DownloadArtwork, services.Log);
    public (string Key, string Title)? Running { get; private set; }
    public OperatingMode Mode { get; private set; } = OperatingMode.Gaming;
    public event Action? Changed;
    public event Action<string>? Notice;
    PerformanceProfileOverride? _override;
    sealed record PerformanceProfileOverride(PerformanceProfile? Previous);

    public void Tell(string text) => Notice?.Invoke(text);
    public void Raise() => Changed?.Invoke();

    public void Play(Game game)
    {
        if (Running is { } r) { Tell(r.Key == game.Key ? $"{r.Title} is already running." : $"Close {r.Title} before starting another game."); return; }
        if (Enum.TryParse<PerformanceProfile>(game.Record.PerformanceProfile, out var profile) && profile != services.System.ActiveProfile)
        {
            _override = new(services.System.ActiveProfile);
            if (!services.System.ApplyProfile(profile)) Tell("The performance profile for this game could not be applied.");
        }
        services.Windows.AllowNextForeground();
        Tell($"Starting {game.Title}");
        Send(new LaunchGameRequest(game.Key, game.Title, game.EffectiveLaunch));
    }

    public void OpenStore(IStoreProvider store)
    {
        if (store.OpenClient(services.StoreHost) is not { } launch) { Tell($"{store.DisplayName} could not be opened."); return; }
        services.Windows.AllowNextForeground();
        Send(new LaunchGameRequest("store:" + store.Id, store.DisplayName, launch));
    }

    public async void Send(SessionMessage message)
    {
        try { await services.Session.SendAsync(message); }
        catch (Exception e) { services.Log($"Send {message.GetType().Name}: {e.Message}"); EndOverride(); Tell("Vela's background service is not answering. Restart the device if this continues."); }
    }

    public void OnMessage(SessionMessage message)
    {
        switch (message)
        {
            case GameStarted g: Running = (g.GameKey, g.Title); break;
            case GameEnded g:
                if (Running is { } r && g.Seconds == 0) Tell($"{r.Title} did not start. Its store may need attention in Desktop Mode.");
                Running = null;
                EndOverride();
                if (g.Seconds > 0 && !g.GameKey.StartsWith("store:", StringComparison.Ordinal)) services.Library.RecordSession(g.GameKey, g.Seconds, DateTimeOffset.Now);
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

    public void ToggleFavorite(Game g) { services.Library.Update(g.Key, r => r.Favorite = !r.Favorite); Tell(g.Record.Favorite ? $"{g.Title} added to favourites" : $"{g.Title} removed from favourites"); Raise(); }
    public string StoreName(string id) => id == "manual" ? "Added by you" : services.Stores.FirstOrDefault(s => s.Id == id)?.DisplayName ?? id;

    public static string Played(Game g) => g.Playtime.TotalMinutes < 1 ? "" : g.Playtime.TotalHours < 2 ? $"{g.Playtime.TotalMinutes:0} minutes played" : $"{g.Playtime.TotalHours:0} hours played";
    public static string Last(Game g, DateTimeOffset now)
    {
        if (g.LastPlayed is not { } t) return "Not played yet";
        var days = (now.LocalDateTime.Date - t.LocalDateTime.Date).Days;
        return days switch { <= 0 => "Last played today", 1 => "Last played yesterday", < 7 => $"Last played {days} days ago", _ => "Last played " + t.LocalDateTime.ToString("d MMMM yyyy", CultureInfo.CurrentCulture) };
    }
    public static string State(Game g) => g.Preferred switch
    {
        { State: InstallState.Downloading, DownloadProgress: { } p } => $"Downloading, {p:P0}", { State: InstallState.Downloading } => "Downloading", { State: InstallState.UpdateRequired } => "Update needed", _ => ""
    };
}

public static class ProfileNames
{
    public static string Name(this PerformanceProfile p) => p switch { PerformanceProfile.BatterySaver => "Battery saver", PerformanceProfile.MaximumPerformance => "Maximum performance", _ => p.ToString() };
}
