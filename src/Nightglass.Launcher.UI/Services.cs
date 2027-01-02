using Nightglass.Contracts;
using Nightglass.Core.Device;
using Nightglass.Core.Downloads;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Library;
using Nightglass.Core.Updates;
using Nightglass.Core.Windows;
namespace Nightglass.Launcher.UI;

/// <summary>Connection to the session host.</summary>
public interface ISessionLink
{
    event Action<SessionMessage>? Received;
    Task SendAsync(SessionMessage message);
}

/// <summary>Window tricks only the operating system can do.</summary>
public interface IWindowPlatform
{
    /// <summary>Lets the program that is about to start come to the front.</summary>
    void AllowNextForeground();
    void Activate(nint window);
    nint Foreground { get; }
    void MakeClickThrough(nint window);
    /// <summary>Puts a window above the others again, without making it active.</summary>
    void Raise(nint window);
    /// <summary>The program whose window is in front, or 0.</summary>
    int ForegroundProcess { get; }
    /// <summary>Goes back to the game that runs behind the launcher. Windows has its own ways for that.</summary>
    void ShowGame() { }
    /// <summary>The window system shows one program at a time, decides about keys by itself and draws the pointer, as gamescope does.</summary>
    bool OneAtATime => false;
    /// <summary>A program that is neither LAUNCHR nor a store covers the whole screen.</summary>
    bool ScreenTaken => false;
    /// <summary>The name of the game in this window. Null when it is LAUNCHR, a store or the desktop.</summary>
    string? GameIn(nint window) => null;
    void Close(nint window, bool force) { }
    /// <summary>LAUNCHR steps back for a game: what runs in it gets the processor first, and memory it does not need is given back.</summary>
    void Rest(bool rest) { }
}

/// <summary>Another program's windows while they are shown inside the launcher: where they go, and input into them.</summary>
public interface IStoreWindows
{
    /// <summary>Call before the program starts.</summary>
    /// <param name="folder">Where the store's programs are. Null when only new windows count.</param>
    void Begin(string? folder);
    /// <summary>Puts the windows in place and returns how many the user can see.</summary>
    /// <param name="area">Pixels on the screen, or null to only bring new windows forward.</param>
    int Arrange(Box? area, bool mayRaise);
    /// <param name="minimise">False when the user goes on with the windows, on the desktop.</param>
    void End(bool minimise);
    /// <summary>True when the window in front is neither LAUNCHR nor a program in this folder.</summary>
    bool OtherInFront(string? except);
    bool AnyRunning(string folder);
    void Start(LaunchSpec launch);

    (int X, int Y) Pointer { get; }
    void MovePointer(int x, int y);
    void Wheel(int amount);
    void Button(bool left, bool down);
    void Type(string text);
    void Press(PadKey key);
    /// <summary>Lets a window show keys without taking the typing focus away from the program in front.</summary>
    void NeverActivate(nint window);
}
public enum PadKey { Enter, Delete, Tab, BackTab, Escape, Up, Down, Left, Right }

/// <summary>Installs game stores through Windows' package manager.</summary>
public interface IStoreInstaller
{
    Task<StoreInstallResult> InstallAsync(IReadOnlyList<string> storeIds);
    /// <summary>Installs or removes the driver for the processor's temperature. Windows asks the user first.</summary>
    Task<StoreInstallResult> SensorDriverAsync(bool remove);
    /// <summary>The apps of Windows that a gaming device does not need: which are there, and which were removed.</summary>
    Task<Nightglass.Core.Setup.ExtrasFound> ExtrasAsync() => Task.FromResult(new Nightglass.Core.Setup.ExtrasFound([], [], false));
    /// <summary>Removes them, or puts back the settings that were changed with them. Windows asks the user first.</summary>
    Task<StoreInstallResult> ChangeExtrasAsync(bool restore) => Task.FromResult(StoreInstallResult.SomeFailed);
    /// <summary>Installs Discord, for the friends menu. Only when the user asks for it.</summary>
    Task<StoreInstallResult> DiscordAsync() => Task.FromResult(StoreInstallResult.SomeFailed);
}
public enum StoreInstallResult { Done, SomeFailed, NotReady, Declined }

public sealed record LauncherServices(
    GameLibrary Library, IReadOnlyList<IStoreProvider> Stores, IStoreHost StoreHost, ISystemControls System, ISessionLink Session,
    IWindowPlatform Windows, IStoreWindows StoreWindows, AppPaths Paths, AppSettings Settings, UpdateFiles Updates, IStoreInstaller Installer, GameInfoLoader Info,
    DownloadQueue Downloads, IReadOnlyList<IStoreAccount> Accounts, Nightglass.Core.Themes.ThemeStore Themes, Action<string> Log)
{
    /// <summary>Null for stores that are used through their own program.</summary>
    public IStoreAccount? Account(string storeId) => Accounts.FirstOrDefault(a => a.StoreId == storeId);
    /// <summary>Null where nothing reports frame times.</summary>
    public Nightglass.Core.Performance.IFrameFeed? Frames { get; init; }
    public void SaveSettings() => JsonStore.Save(Paths.Settings, Settings);
}

public enum Nav { Up, Down, Left, Right, Accept, Back, Details, Favorite, PreviousTab, NextTab, Menu, Areas }
