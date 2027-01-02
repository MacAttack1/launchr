namespace Nightglass.Core.Setup;

/// <param name="Name">The package's name, as Windows knows it.</param>
/// <param name="Family">With this, the Microsoft Store finds the app again.</param>
public sealed record WindowsExtra(string Name, string Title, string? Family = null)
{
    public string? StorePage => Family is null ? null : "ms-windows-store://pdp/?PFN=" + Uri.EscapeDataString(Family);
}
/// <param name="Tuned">The settings against advertising and background work are on.</param>
public sealed record ExtrasFound(IReadOnlyList<WindowsExtra> Installed, IReadOnlyList<WindowsExtra> Removed, bool Tuned);

/// <summary>
/// Apps that come with Windows 11 and that a gaming device does not need. Only names on this list are ever removed. Never on it: the
/// Microsoft Store, Xbox and its services, Edge and WebView2, security, drivers, makers' programs, OneDrive, and apps that hold
/// the user's own work, such as Sticky Notes or Photos.
/// </summary>
public static class Bloatware
{
    public static IReadOnlyList<WindowsExtra> Apps { get; } =
    [
        new("Clipchamp.Clipchamp", "Clipchamp"), new("Microsoft.BingNews", "News"), new("Microsoft.BingWeather", "Weather"), new("Microsoft.BingSearch", "Bing Search"),
        new("Microsoft.Copilot", "Copilot"), new("Microsoft.Windows.Ai.Copilot.Provider", "Copilot provider"), new("Microsoft.MicrosoftOfficeHub", "Microsoft 365 Copilot"), new("Microsoft.M365Companions", "Microsoft 365 companions"),
        new("Microsoft.OutlookForWindows", "Outlook (new)"), new("microsoft.windowscommunicationsapps", "Mail and Calendar"), new("Microsoft.People", "People"), new("MSTeams", "Microsoft Teams"), new("MicrosoftTeams", "Microsoft Teams (old)"),
        new("Microsoft.Todos", "Microsoft To Do"), new("Microsoft.PowerAutomateDesktop", "Power Automate"), new("Microsoft.Windows.DevHome", "Dev Home"), new("Microsoft.YourPhone", "Phone Link"), new("MicrosoftWindows.CrossDevice", "Cross-device experience"),
        new("Microsoft.MicrosoftSolitaireCollection", "Solitaire Collection"), new("Microsoft.Getstarted", "Get Started"), new("Microsoft.WindowsFeedbackHub", "Feedback Hub"), new("Microsoft.WindowsMaps", "Maps"),
        new("MicrosoftCorporationII.MicrosoftFamily", "Microsoft Family"), new("Microsoft.ZuneVideo", "Films & TV"), new("Microsoft.Microsoft3DViewer", "3D Viewer"), new("Microsoft.MixedReality.Portal", "Mixed Reality Portal"), new("Microsoft.SkypeApp", "Skype"), new("Microsoft.549981C3F5F10", "Cortana"),
        new("MicrosoftWindows.Client.WebExperience", "Widgets"), new("Microsoft.WidgetsPlatformRuntime", "Widgets platform"), new("Microsoft.StartExperiencesApp", "Start Experiences (widgets feed)"),
    ];
    /// <summary>
    /// Advertised apps of other companies. Only a fresh installation removes them: on a device in use, nobody can tell whether the
    /// user put them there.
    /// </summary>
    public static IReadOnlyList<WindowsExtra> Advertised { get; } =
    [
        new("SpotifyAB.SpotifyMusic", "Spotify"), new("BytedancePte.Ltd.TikTok", "TikTok"), new("FACEBOOK.FACEBOOK", "Facebook"), new("Facebook.InstagramBeta", "Instagram"), new("5319275A.WhatsAppDesktop", "WhatsApp"), new("7EE7776C.LinkedInforWindows", "LinkedIn"),
        new("AmazonVideo.PrimeVideo", "Prime Video"), new("Disney.37853FC22B2CE", "Disney+"), new("4DF9E0F8.Netflix", "Netflix"), new("king.com.CandyCrushSaga", "Candy Crush Saga"), new("king.com.CandyCrushSodaSaga", "Candy Crush Soda Saga"),
    ];

    static RegistryData N(int n) => new(ValueKind.Number, n.ToString());
    /// <summary>Settings that keep the apps from coming back and stop work in the background. Each old value is kept and put back by "restore".</summary>
    public static IReadOnlyList<RegistryChange> Settings(string userSid)
    {
        var user = $@"HKU\{userSid}\Software";
        var content = $@"{user}\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
        List<RegistryChange> all =
        [
            new(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", N(1), "Do not install advertised apps"),
            new(@"HKLM\SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", N(0), "No widgets and news feed in the background"),
            new(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", N(1), "Recall does not save pictures of the screen"),
            new(@"HKLM\SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", N(0), "Edge does not stay in memory for a faster start"),
            new(@"HKLM\SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", N(0), "Edge ends when its window is closed"),
            new($@"{user}\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", N(1), "No Copilot in Windows"),
            new($@"{user}\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_IrisRecommendations", N(0), "No tips and advertised apps in Start"),
        ];
        foreach (var name in new[] { "SilentInstalledAppsEnabled", "PreInstalledAppsEnabled", "OemPreInstalledAppsEnabled", "ContentDeliveryAllowed", "SoftLandingEnabled", "SystemPaneSuggestionsEnabled", "SubscribedContent-310093Enabled", "SubscribedContent-338388Enabled", "SubscribedContent-338389Enabled", "SubscribedContent-338393Enabled", "SubscribedContent-353694Enabled", "SubscribedContent-353696Enabled" })
            all.Add(new(content, name, N(0), "No suggestions and no apps installed unasked"));
        return all;
    }

    /// <summary>
    /// For Windows PowerShell, which has the commands for this. It writes one line for each app: what happened, its name, its family or the
    /// reason. An app that does not go is reported and the rest goes on.
    /// </summary>
    public static string Script(IEnumerable<WindowsExtra> apps) => """
        $ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
        $kept = @(); try { $kept = @(Get-AppxProvisionedPackage -Online) } catch { "FAILED|provisioned|$($_.Exception.Message -replace '\s+', ' ')" }
        foreach ($name in @(NAMES)) {
            $there = @(Get-AppxPackage -AllUsers -Name $name | Where-Object { -not $_.NonRemovable -and -not $_.IsFramework }); $ready = @($kept | Where-Object DisplayName -eq $name)
            if (-not $there -and -not $ready) { continue }
            $family = if ($there) { $there[0].PackageFamilyName } else { ($ready[0].PackageName -split '_')[0] + '_' + ($ready[0].PackageName -split '_')[-1] }
            try {
                foreach ($p in $ready) { Remove-AppxProvisionedPackage -Online -AllUsers -PackageName $p.PackageName | Out-Null }
                foreach ($p in @(Get-AppxPackage -AllUsers -Name $name)) { Remove-AppxPackage -Package $p.PackageFullName -AllUsers }
                "REMOVED|$name|$family"
            } catch { "FAILED|$name|$($_.Exception.Message -replace '\s+', ' ')" }
        }
        """.Replace("NAMES", string.Join(", ", apps.Select(a => $"'{a.Name.Replace("'", "''")}'")));

    /// <summary>Reads a line of the script. Null for anything else.</summary>
    public static (bool Gone, WindowsExtra App, string Detail)? Read(string line)
    {
        if (line.Trim().Split('|', 3) is not [var what and ("REMOVED" or "FAILED"), var name, var detail]) return null;
        var title = Apps.Concat(Advertised).FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Title ?? name;
        return (what == "REMOVED", new(name, title, what == "REMOVED" ? detail : null), detail);
    }

    /// <summary>What was removed, for the way back. Everyone may read it, so that the launcher can show it.</summary>
    public static string ListFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Nightglass", "removed-apps.json");
}
