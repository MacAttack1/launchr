using Nightglass.Core.Infrastructure;
namespace Nightglass.Launcher.UI.Text;

/// <summary>Texts that several pages use and that name the system underneath.</summary>
public static class Words
{
    public static string NotAllowed => Machine.Linux ? T("The system did not allow that change.") : T("Windows did not allow that change.");
    public static string OpenElsewhere => Machine.Linux ? T("Open with another program") : T("Open with Windows");
    public static string PlayingNow => Machine.Linux ? T("Playing now") : T("Playing in Windows");
    public static string NotHere => Machine.Linux ? T("The system does not allow that here.") : T("Windows does not allow that here.");
    public static string NotThatName => Machine.Linux ? T("That name is not allowed.") : T("Windows does not allow that name.");
    public static string NoPictures => Machine.Linux ? T("There are no pictures in the Pictures folder yet. Screenshots that you take with LAUNCHR land here.") : T("There are no pictures in Windows' Pictures folder yet. Screenshots that you take with LAUNCHR land here.");
    public static string NotDeleted(string name) => Machine.Linux ? T("{0} could not be deleted. A program may be using it, or it belongs to the system.", name) : T("Windows did not delete {0}. A program may be using it, or it belongs to Windows.", name);
    public static string IntoTrash => Machine.Linux ? T("It goes into the trash, from where you can take it back in Desktop Mode.") : T("It goes into the Recycle Bin, from where you can take it back in Desktop Mode.");
    public static string KeyForGames => Machine.Linux ? T("A key for games") : T("A key for Windows and games");
    public static string Usual => Machine.Linux ? T("Device default") : T("Windows default");
    public static string Report => Machine.Linux ? T("A report shows why LAUNCHR or a game crashed. It holds LAUNCHR's logs and what the system noted about crashes, without your name. It is only saved on this device.")
        : T("A report shows why LAUNCHR or a game crashed. It holds LAUNCHR's logs and what Windows noted about crashes, without your name. It is only saved on this device.");
    public static string ProfileRefused => Machine.Linux ? T("This device does not have that power profile.") : T("Windows did not accept every setting in this profile.");
}
