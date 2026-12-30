using Nightglass.Contracts;
using Nightglass.Core.Device;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Library;
using Nightglass.Core.Updates;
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
}

/// <summary>Installs game stores through Windows' package manager.</summary>
public interface IStoreInstaller
{
    Task<StoreInstallResult> InstallAsync(IReadOnlyList<string> storeIds);
}
public enum StoreInstallResult { Done, SomeFailed, NotReady, Declined }

public sealed record LauncherServices(
    GameLibrary Library, IReadOnlyList<IStoreProvider> Stores, IStoreHost StoreHost, ISystemControls System, ISessionLink Session,
    IWindowPlatform Windows, AppPaths Paths, AppSettings Settings, UpdateFiles Updates, IStoreInstaller Installer, GameInfoLoader Info, Action<string> Log)
{
    public void SaveSettings() => JsonStore.Save(Paths.Settings, Settings);
}

public enum Nav { Up, Down, Left, Right, Accept, Back, Details, Favorite, PreviousTab, NextTab, Menu, Areas }
