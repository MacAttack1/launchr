using Nightglass.Core.Input;
using Nightglass.Core.Modes;
using Nightglass.Core.Performance;
using Nightglass.Core.Setup;
namespace Nightglass.Tests;

public class SetupTests
{
    sealed class MemoryRegistry : IRegistryStore
    {
        public Dictionary<(string, string), RegistryData> Data = [];
        public RegistryData? Read(string k, string n) => Data.GetValueOrDefault((k, n));
        public void Write(string k, string n, RegistryData d) => Data[(k, n)] = d;
        public void Delete(string k, string n) => Data.Remove((k, n));
    }
    static InstallOptions Options(string? auto = null) => new(@"C:\Program Files\Nightglass", "S-1-5-21-1", auto, "PC");

    [Fact] public void A_fresh_device_keeps_its_firmware_until_the_user_allows_updates()
    {
        using var d = new TempDir(); var r = new MemoryRegistry();
        Assert.DoesNotContain(InstallPlan.Build(Options()), InstallPlan.Firmware.Contains); // an existing Windows keeps its own rule
        foreach (var c in InstallPlan.Firmware) r.Write(c.Key, c.Name, c.Value!); // the answer file was there first
        var l = new ChangeLedger(d.File("l.json"), r);
        foreach (var c in InstallPlan.Build(Options() with { HoldFirmware = true })) l.Apply(c, ours: InstallPlan.Firmware.Contains(c));
        var others = l.Applied.Count - InstallPlan.Firmware.Count;
        Assert.Empty(l.Revert(InstallPlan.Firmware)); Assert.Equal(others, l.Applied.Count);
        Assert.DoesNotContain(r.Data.Keys, k => k.Item1.Contains("DeviceInstall"));
    }
    [Fact] public void Uninstall_restores_the_exact_starting_point_even_after_a_reinstall()
    {
        using var d = new TempDir(); var r = new MemoryRegistry();
        var shell = (@"HKU\S-1-5-21-1\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon", "Shell");
        var anim = (@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableFirstLogonAnimation");
        r.Data[anim] = new(ValueKind.Number, "1");
        var before = r.Data.ToDictionary();
        for (var i = 0; i < 2; i++) foreach (var c in InstallPlan.Build(Options("Player"))) new ChangeLedger(d.File("l.json"), r).Apply(c);
        Assert.Equal("\"C:\\Program Files\\Nightglass\\Nightglass.Session.exe\"", r.Data[shell].Value);
        Assert.Equal("0", r.Data[anim].Value);
        Assert.Empty(new ChangeLedger(d.File("l.json"), r).RevertAll());
        Assert.Equal(before, r.Data);
    }

    [Fact] public void Uninstall_leaves_values_someone_else_changed()
    {
        using var d = new TempDir(); var r = new MemoryRegistry(); var l = new ChangeLedger(d.File("l.json"), r);
        l.Apply(new("HKLM\\K", "V", new(ValueKind.Text, "ours"), "why"));
        r.Write("HKLM\\K", "V", new(ValueKind.Text, "theirs"));
        Assert.Single(l.RevertAll()); Assert.Equal("theirs", r.Read("HKLM\\K", "V")!.Value);
    }

    [Fact] public void Shell_is_changed_last_and_only_for_one_user()
    {
        var plan = InstallPlan.Build(Options("Player"));
        Assert.Equal("Shell", plan[^1].Name); Assert.StartsWith("HKU\\", plan[^1].Key);
        Assert.DoesNotContain(plan, c => c.Key.StartsWith("HKLM") && c.Name == "Shell");
        Assert.DoesNotContain(InstallPlan.Build(Options()), c => c.Name == "AutoAdminLogon");
    }

    [Fact] public void Watchdog_waits_then_rescues_once()
    {
        var w = new WatchdogPolicy(); var t = DateTimeOffset.UnixEpoch;
        Assert.False(w.Observe(1, false, false, t)); Assert.False(w.Observe(1, false, false, t.AddSeconds(10)));
        Assert.True(w.Observe(1, false, false, t.AddSeconds(21))); Assert.False(w.Observe(1, false, false, t.AddSeconds(24)));
        Assert.False(w.Observe(1, true, false, t.AddSeconds(90))); Assert.False(w.Observe(null, false, false, t.AddSeconds(200)));
        Assert.False(w.Observe(2, false, false, t.AddSeconds(201)));
    }

    [Fact] public void Blank_screen_and_basic_adapters_are_recognised()
    {
        Assert.True(BlankScreen.IsBlank([0, 0xFF000000])); Assert.False(BlankScreen.IsBlank([0, 0x332B0C])); Assert.False(BlankScreen.IsBlank([]));
        Assert.True(BlankScreen.NeedsBasicDrawing(["VirtualBox Graphics Adapter (WDDM)"])); Assert.True(BlankScreen.NeedsBasicDrawing(["Microsoft Basic Display Adapter"]));
        Assert.False(BlankScreen.NeedsBasicDrawing(["AMD Radeon(TM) Graphics"])); Assert.False(BlankScreen.NeedsBasicDrawing(["Microsoft Basic Display Adapter", "NVIDIA GeForce RTX 4070"])); Assert.False(BlankScreen.NeedsBasicDrawing([]));
    }

    [Fact] public void Every_profile_covers_every_managed_setting()
    {
        foreach (var p in Enum.GetValues<PerformanceProfile>()) Assert.Equal(PerformanceProfiles.Managed.Order(), PerformanceProfiles.For(p).Select(s => s.Setting).Order());
    }

    [Fact] public void Hid_detector_finds_buttons_and_ignores_streams()
    {
        var d = new HidButtonDetector(); var t = DateTimeOffset.UnixEpoch.AddHours(1);
        var (_, down) = d.OnReport("A", [0x5A, 0xA6], t);
        Assert.Equal("hid:A:5AA6", down);
        Assert.Equal((null, null), d.OnReport("A", [0x5A, 0xA6], t.AddMilliseconds(10)));
        Assert.Equal((down, null), d.OnReport("A", [0x5A, 0], t.AddMilliseconds(200)));
        d.OnReport("Gyro", [1, 0], t);
        for (byte i = 1; i < 50; i++) Assert.Equal((null, null), d.OnReport("Gyro", [1, i], t.AddMilliseconds(i * 4)));
    }

    /// <summary>What must stay on every device is on no list, and the script names every app that is.</summary>
    [Fact] public void Bloatware_never_holds_what_games_or_people_need()
    {
        var all = Bloatware.Apps.Concat(Bloatware.Advertised).ToList();
        foreach (var keep in new[] { "Store", "Xbox", "Gaming", "Edge", "WebView", "OneDrive", "Photos", "StickyNotes", "SecHealth", "VCLibs", "UI.Xaml", "Lenovo", "DesktopAppInstaller", "Calculator", "Notepad", "Codec", "VideoExtension", "ImageExtension", "AMD", "Nvidia", "Intel", "Realtek" })
            Assert.DoesNotContain(all, a => a.Name.Contains(keep, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(all.Count, all.Select(a => a.Name.ToLowerInvariant()).Distinct().Count());
        var script = Bloatware.Script(Bloatware.Apps); Assert.All(Bloatware.Apps, a => Assert.Contains($"'{a.Name}'", script)); Assert.DoesNotContain("SpotifyAB", script); Assert.DoesNotContain("NAMES", script);
        Assert.Equal((true, new("MSTeams", "Microsoft Teams", "MSTeams_8wekyb3d8bbwe"), "MSTeams_8wekyb3d8bbwe"), Bloatware.Read("REMOVED|MSTeams|MSTeams_8wekyb3d8bbwe\r"));
        Assert.Equal((false, "a|b"), Bloatware.Read("FAILED|MSTeams|a|b") is { } f ? (f.Gone, f.Detail) : default); Assert.Null(Bloatware.Read("WARNING: something"));
        Assert.Equal("ms-windows-store://pdp/?PFN=MSTeams_8wekyb3d8bbwe", new WindowsExtra("MSTeams", "x", "MSTeams_8wekyb3d8bbwe").StorePage);
    }
    [Fact] public void Settings_against_bloatware_can_be_undone()
    {
        using var d = new TempDir(); var r = new MemoryRegistry(); var l = new ChangeLedger(d.File("l.json"), r); var all = Bloatware.Settings("S-1-5-21-1");
        r.Write(all[0].Key, all[0].Name, new(ValueKind.Number, "0")); foreach (var c in all) l.Apply(c);
        Assert.All(all, c => Assert.Equal(c.Value, r.Read(c.Key, c.Name)));
        Assert.Empty(l.Revert(all)); Assert.Equal(new RegistryData(ValueKind.Number, "0"), r.Read(all[0].Key, all[0].Name)); Assert.All(all.Skip(1), c => Assert.Null(r.Read(c.Key, c.Name)));
    }
    [Fact] public void A_report_holds_the_logs_without_names()
    {
        using var d = new TempDir(); Directory.CreateDirectory(d.File("logs")); File.WriteAllText(Path.Combine(d.File("logs"), "launcher.log"), @"C:\Users\Dana\AppData dana@example.com on DANA-PC, Danaos stays, S-1-5-21-12-34-56-1001");
        var zip = Nightglass.Core.Infrastructure.SupportReport.Write(d.File("out"), [d.File("logs"), d.File("none")], [("device.txt", "Dana's device")], [("Dana", "(user)"), ("DANA-PC", "(device)")], new(2027, 1, 1, 12, 0, 0));
        using var z = System.IO.Compression.ZipFile.OpenRead(zip); string Text(string n) { using var s = new StreamReader(z.GetEntry(n)!.Open()); return s.ReadToEnd(); }
        Assert.Equal(@"C:\Users\(user)\AppData (address) on (device), Danaos stays, (account)", Text("logs1/launcher.log")); Assert.Equal("(user)'s device", Text("device.txt"));
    }
}
