namespace Nightglass.Core.Setup;

/// <param name="UserSid">Account that gets Gaming Mode. Other accounts keep the normal desktop.</param>
/// <param name="AutoSignInUser">Set only for an account without a password, so no password is ever stored.</param>
public sealed record InstallOptions(string InstallFolder, string UserSid, string? AutoSignInUser = null, string? AutoSignInDomain = null);

/// <summary>Every registry change Nightglass makes, in one place. Windows services and security features are not touched.</summary>
public static class InstallPlan
{
    const string WinlogonPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";
    static RegistryData On(int n = 1) => new(ValueKind.Number, n.ToString());

    public static IReadOnlyList<RegistryChange> Build(InstallOptions o)
    {
        var user = $@"HKU\{o.UserSid}";
        var changes = new List<RegistryChange>
        {
            new($@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableFirstLogonAnimation", On(0), "Skip the \"getting things ready\" animation"),
            new(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\OOBE", "DisablePrivacyExperience", On(), "Skip the privacy questions at first sign-in. Windows' defaults stay as they are"),
            new(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\Personalization", "NoLockScreen", On(), "Skip the lock screen picture"),
            new($@"{user}\Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled", On(0), "Stop the \"finish setting up your device\" screen from covering Gaming Mode"),
        };
        if (o.AutoSignInUser is { } name)
        {
            changes.Add(new($@"HKLM\{WinlogonPath}", "DefaultUserName", new(ValueKind.Text, name), "Account to sign in automatically"));
            changes.Add(new($@"HKLM\{WinlogonPath}", "DefaultDomainName", new(ValueKind.Text, o.AutoSignInDomain ?? "."), "Account to sign in automatically"));
            changes.Add(new($@"HKLM\{WinlogonPath}", "DefaultPassword", new(ValueKind.Text, ""), "The account has no password, so none is stored"));
            changes.Add(new($@"HKLM\{WinlogonPath}", "AutoLogonCount", null, "Remove the installer's sign-in limit, which would turn automatic sign-in off again"));
            changes.Add(new($@"HKLM\{WinlogonPath}", "AutoAdminLogon", new(ValueKind.Text, "1"), "Start without the sign-in screen"));
        }
        // Last on purpose: until this is written, the machine still starts to the normal desktop.
        changes.Add(new($@"{user}\{WinlogonPath}", "Shell", new(ValueKind.Text, $"\"{o.InstallFolder.TrimEnd('\\')}\\Nightglass.Session.exe\""), "Start Nightglass instead of the desktop, for this account only"));
        return changes;
    }
}
