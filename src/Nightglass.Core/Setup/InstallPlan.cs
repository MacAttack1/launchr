namespace Nightglass.Core.Setup;

/// <param name="UserSid">Account that gets Gaming Mode. Other accounts keep the normal desktop.</param>
/// <param name="HoldFirmware">For a fresh installation: Windows Update leaves the device's BIOS and other firmware alone.</param>
/// <param name="AutoSignInUser">Set only for an account without a password, so no password is ever stored.</param>
public sealed record InstallOptions(string InstallFolder, string UserSid, string? AutoSignInUser = null, string? AutoSignInDomain = null, bool HoldFirmware = false);

/// <summary>Every registry change LAUNCHR makes, in one place. Windows services and security features are not touched.</summary>
public static class InstallPlan
{
    const string WinlogonPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";
    static RegistryData On(int n = 1) => new(ValueKind.Number, n.ToString());

    const string Restrictions = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\DeviceInstall\Restrictions";
    /// <summary>
    /// Makers deliver BIOS updates through Windows Update as drivers of the class Firmware, and Windows installs them unasked. An
    /// update of that kind can go wrong, so it should not run in the middle of an installation. Only this class is held back: graphics, Wi-Fi
    /// and all other drivers still come. The ISO's answer file sets the same values earlier, before Windows is online.
    /// </summary>
    public static IReadOnlyList<RegistryChange> Firmware { get; } =
    [
        new($@"{Restrictions}\DenyDeviceClasses", "1", new(ValueKind.Text, "{f2e7dd72-6468-4e36-b6f1-6488f42c1b52}"), "Keep Windows Update from installing BIOS and firmware updates unasked. Other drivers still come"),
        new(Restrictions, "DenyDeviceClassesRetroactive", On(0), "Firmware that is already there stays"),
        new(Restrictions, "DenyDeviceClasses", On(), "Turn the rule for firmware updates on"),
    ];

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
        if (o.HoldFirmware) changes.AddRange(Firmware);
        if (o.AutoSignInUser is { } name)
        {
            changes.Add(new($@"HKLM\{WinlogonPath}", "DefaultUserName", new(ValueKind.Text, name), "Account to sign in automatically"));
            changes.Add(new($@"HKLM\{WinlogonPath}", "DefaultDomainName", new(ValueKind.Text, o.AutoSignInDomain ?? "."), "Account to sign in automatically"));
            changes.Add(new($@"HKLM\{WinlogonPath}", "DefaultPassword", new(ValueKind.Text, ""), "The account has no password, so none is stored"));
            changes.Add(new($@"HKLM\{WinlogonPath}", "AutoLogonCount", null, "Remove the installer's sign-in limit, which would turn automatic sign-in off again"));
            changes.Add(new($@"HKLM\{WinlogonPath}", "AutoAdminLogon", new(ValueKind.Text, "1"), "Start without the sign-in screen"));
        }
        // Last on purpose: until this is written, the machine still starts to the normal desktop.
        changes.Add(new($@"{user}\{WinlogonPath}", "Shell", new(ValueKind.Text, $"\"{o.InstallFolder.TrimEnd('\\')}\\Nightglass.Session.exe\""), "Start LAUNCHR instead of the desktop, for this account only"));
        return changes;
    }
}
