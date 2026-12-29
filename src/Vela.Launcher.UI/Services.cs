using Vela.Contracts;
using Vela.Core.Device;
using Vela.Core.Infrastructure;
using Vela.Core.Library;
namespace Vela.Launcher.UI;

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

public sealed record LauncherServices(
    GameLibrary Library, IReadOnlyList<IStoreProvider> Stores, IStoreHost StoreHost, ISystemControls System, ISessionLink Session,
    IWindowPlatform Windows, VelaPaths Paths, VelaSettings Settings, Action<string> Log)
{
    public void SaveSettings() => JsonStore.Save(Paths.Settings, Settings);
}

public enum Nav { Up, Down, Left, Right, Accept, Back, Details, Favorite, PreviousTab, NextTab, Menu }
