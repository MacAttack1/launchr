namespace Nightglass.Contracts;

/// <summary>How a game is started. Exactly one kind applies.</summary>
public enum LaunchKind { Executable, Uri, PackagedApp }

/// <param name="Target">Executable path, launch URI, or application user model ID.</param>
/// <param name="ProcessRoot">Folder whose processes count as "the game is running". Null when unknown.</param>
public sealed record LaunchSpec(
    LaunchKind Kind, string Target, string Arguments = "", string? WorkingDirectory = null, string? ProcessRoot = null);

public enum InstallState { Installed, Downloading, UpdateRequired }

/// <summary>One game as one storefront reports it.</summary>
public sealed record StoreGame(string StoreId, string GameId, string Title, LaunchSpec Launch)
{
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
/// They never handle passwords, bypass ownership checks or modify store files.
/// </summary>
public interface IStoreProvider
{
    string Id { get; }
    string DisplayName { get; }
    /// <summary>True when the store client, or its data, exists on this PC.</summary>
    bool IsPresent(IStoreHost host);
    IEnumerable<StoreGame> FindInstalledGames(IStoreHost host);
    /// <summary>Opens the store client itself. Null when the client cannot be opened.</summary>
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
