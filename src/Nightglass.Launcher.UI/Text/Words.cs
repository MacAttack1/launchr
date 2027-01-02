using Nightglass.Core.Infrastructure;
namespace Nightglass.Launcher.UI.Text;

/// <summary>Texts that several pages use and that name the system underneath.</summary>
public static class Words
{
    public static string NotAllowed => Machine.Linux ? T("The system did not allow that change.") : T("Windows did not allow that change.");
    public static string KeyForGames => Machine.Linux ? T("A key for games") : T("A key for Windows and games");
    public static string Usual => Machine.Linux ? T("Device default") : T("Windows default");
    public static string Report => Machine.Linux ? T("A report shows why LAUNCHR or a game crashed. It holds LAUNCHR's logs and what the system noted about crashes, without your name. It is only saved on this device.")
        : T("A report shows why LAUNCHR or a game crashed. It holds LAUNCHR's logs and what Windows noted about crashes, without your name. It is only saved on this device.");
    public static string ProfileRefused => Machine.Linux ? T("This device does not have that power profile.") : T("Windows did not accept every setting in this profile.");
}
