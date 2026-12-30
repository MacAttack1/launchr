namespace Nightglass.Contracts;

/// <summary>How a game is started. Exactly one kind applies.</summary>
public enum LaunchKind { Executable, Uri, PackagedApp }

/// <param name="Target">Executable path, launch URI, or application user model ID.</param>
/// <param name="ProcessRoot">Folder, or one program, whose processes count as "the game is running". Null when unknown.</param>
public sealed record LaunchSpec(
    LaunchKind Kind, string Target, string Arguments = "", string? WorkingDirectory = null, string? ProcessRoot = null)
{
    /// <summary>One environment variable, as NAME=value. A program with one is a helper that works without a window of its own.</summary>
    public string? Variable { get; init; }
}

/// <summary>
/// NotInstalled: the account owns the game, and its launch entry asks the store to install it.
/// Downloading: not playable yet. UpdateRequired: installed, and its store brings it up to date before or when it starts.
/// </summary>
public enum InstallState { Installed, Downloading, UpdateRequired, NotInstalled }

/// <summary>One game as one storefront reports it.</summary>
public sealed record StoreGame(string StoreId, string GameId, string Title, LaunchSpec Launch)
{
    /// <summary>For a game that starts directly: how to start it through its store's own program instead. Null when that is not possible.</summary>
    public LaunchSpec? StoreLaunch { get; init; }
    public bool Playable => State is InstallState.Installed or InstallState.UpdateRequired;
    public string? InstallDirectory { get; init; }
    public InstallState State { get; init; } = InstallState.Installed;
    /// <summary>0..1 while downloading, otherwise null.</summary>
    public double? DownloadProgress { get; init; }
    public string? CoverPath { get; init; }
    public string? BackgroundPath { get; init; }
    public string? CoverUrl { get; init; }
    public string? BackgroundUrl { get; init; }
    public string? Description { get; init; }
    public string? ControllerSupport { get; init; }
    public TimeSpan? Playtime { get; init; }
    public DateTimeOffset? LastPlayed { get; init; }
    public AchievementCount? Achievements { get; init; }
}

public sealed record AchievementCount(int Unlocked, int Total);

/// <summary>
/// A storefront integration. Implementations only read what the store has written on this PC.
/// They never handle passwords, bypass ownership checks or modify store files. Downloads are a separate part: see IGameDownloader.
/// </summary>
public interface IStoreProvider
{
    string Id { get; }
    string DisplayName { get; }
    /// <summary>True when the store client, or its data, exists on this PC.</summary>
    bool IsPresent(IStoreHost host);
    IEnumerable<StoreGame> FindInstalledGames(IStoreHost host);
    /// <summary>Games the signed-in account owns but this PC does not have. Empty when the store keeps no readable list.</summary>
    IEnumerable<StoreGame> FindOwnedGames(IStoreHost host) => [];
    /// <summary>False for stores that only tell what is installed, so the interface does not promise more.</summary>
    bool ListsOwnedGames => false;
    /// <summary>
    /// For a store that writes its list only when it closes: how to close it, and how to put it back in the background.
    /// Null when that is not needed now.
    /// </summary>
    (LaunchSpec Quit, LaunchSpec Restart)? WriteList(IStoreHost host) => null;
    /// <summary>Opens the store client itself, in its ordinary window. <see cref="LaunchSpec.ProcessRoot"/> is the client's own folder. Null when the client cannot be opened.</summary>
    LaunchSpec? OpenClient(IStoreHost host);
}

/// <summary>Read-only view of the machine given to providers, so they can be tested off Windows.</summary>
public interface IStoreHost
{
    string ProgramData { get; }
    string LocalAppData { get; }
    string RoamingAppData { get; }
    IReadOnlyList<string> DriveRoots { get; }
    /// <summary>Subkey names. <paramref name="key"/> starts with HKLM32, HKLM64 or HKCU.</summary>
    IReadOnlyList<string> RegistrySubKeys(string key);
    string? RegistryValue(string key, string name);
    void Log(string message);
}
