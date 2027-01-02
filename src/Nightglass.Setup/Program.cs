using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Setup;
using Nightglass.Core.Stores;
using Nightglass.Core.Updates;

const string Service = "NightglassWatchdog";
var target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Nightglass");
var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Nightglass");
var log = new Log(Path.Combine(data, "logs"), "setup");
var ledger = new ChangeLedger(Path.Combine(data, "install-state.json"), new WindowsRegistry());
var quiet = args.Contains("--quiet");

try
{
    switch (args.FirstOrDefault())
    {
        case "plan": ShowPlan(Options()); return 0;
        case "install": return Install();
        case "uninstall": return Uninstall();
        case "status": return Status();
        case "rollback": return Rollback();
        case "firmware-updates": return FirmwareUpdates(args.ElementAtOrDefault(1));
        case "bloatware": return Extras(args.ElementAtOrDefault(1));
        case "install-stores": return InstallStores(args[1..]);
        case StorePackages.SensorDriver: return SensorDriver(args.Contains("remove"));
        default:
            Console.WriteLine("""
                LAUNCHR setup

                  plan        Show every change without making any
                  install     Install LAUNCHR and use Gaming Mode for the signed-in account
                  uninstall   Undo every change and remove LAUNCHR
                  status      Show what is installed and which changes are active
                  rollback    Go back to the version before the last update, at the next restart
                  firmware-updates hold | allow
                              Whether Windows Update may install BIOS and firmware updates by itself.
                              A device installed from the LAUNCHR ISO starts with hold.
                  bloatware list | remove | restore
                              Remove apps that Windows 11 brings along and a gaming device does not need, such as
                              Copilot, Teams, News and Widgets, and stop advertised apps from coming back.
                              restore puts the settings back and opens the Store page of each removed app.
                  install-stores steam epic ...
                              Install game stores with Windows' package manager

                  sensor-driver [remove]
                              Install or remove PawnIO, the driver for the processor's temperature

                Options for plan and install
                  --auto-sign-in   Start without the sign-in screen. Only for an account that has no password.
                  --hold-firmware  Keep Windows Update from installing BIOS and firmware updates by itself
                  --remove-bloatware  Also remove the apps that "bloatware list" shows
                  --quiet          Do not ask for confirmation

                To reach the desktop at any time, hold Shift while signing in or press Ctrl+Alt+Shift+D.
                """);
            return 1;
    }
}
catch (Exception e) { log.Error("Setup failed", e); Console.Error.WriteLine($"Setup stopped: {e.Message}\nDetails are in {log.FilePath}"); return 2; }

InstallOptions Options()
{
    // The elevated prompt can belong to another administrator, so use whoever is signed in at the screen.
    var (domain, name) = SignedInUser();
    var sid = ((SecurityIdentifier)new NTAccount(domain, name).Translate(typeof(SecurityIdentifier))).Value;
    var auto = args.Contains("--auto-sign-in");
    if (auto && !HasNoPassword(domain, name)) throw new InvalidOperationException($"{name} has a password. LAUNCHR does not store passwords, so automatic sign-in was not set up. Microsoft's free Autologon tool can do it with an encrypted password.");
    return new(target, sid, auto ? name : null, auto ? domain : null, args.Contains("--hold-firmware"));
}

void ShowPlan(InstallOptions o)
{
    Console.WriteLine($"Files go to {target}\nA recovery service named {Service} is added\nA \"Gaming Mode\" shortcut is added to the desktop\n\nRegistry changes:");
    if (args.Contains("--remove-bloatware")) foreach (var c in Bloatware.Settings(o.UserSid)) Console.WriteLine($"  {c.Reason}\n      {c.Key}\\{c.Name} = {c.Value?.Value}");
    foreach (var c in InstallPlan.Build(o)) Console.WriteLine($"  {c.Reason}\n      {c.Key}\\{c.Name} = {c.Value?.Value}");
    Console.WriteLine("\nThe old values are saved first, and uninstall puts them back.");
}

int Install()
{
    if (Environment.OSVersion.Version.Build < 22000) throw new PlatformNotSupportedException("LAUNCHR needs Windows 11.");
    // LAUNCHR is not code-signed yet, and Smart App Control blocks unsigned programs. As the shell, that would be a black screen.
    switch (Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\CI\Policy", "VerifiedAndReputablePolicyState", 0))
    {
        case 1: throw new InvalidOperationException("Smart App Control is on and would block LAUNCHR, which is not code-signed. Nothing was changed.");
        case 2: Console.WriteLine("Note: Smart App Control is in evaluation. If Windows later turns it on, it will block this unsigned version of LAUNCHR.\n"); log.Info("Smart App Control is in evaluation"); break;
    }
    var options = Options();
    ShowPlan(options);
    if (!quiet)
    {
        Console.Write("\nType yes to continue: ");
        if (Console.ReadLine()?.Trim().ToLowerInvariant() != "yes") { Console.WriteLine("Nothing was changed."); return 1; }
        RestorePoint();
    }
    foreach (var needed in new[] { "Nightglass.Session.exe", "Nightglass.Launcher.exe", "Nightglass.Service.exe" })
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, needed))) throw new FileNotFoundException($"{needed} is missing next to the setup program.");

    RemoveService(Service); // releases files during an upgrade
    StopPrograms(Product.Id);
    MoveFromVela();
    CopyFiles(AppContext.BaseDirectory, target);
    AddService();
    Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Gaming Mode.lnk"), Path.Combine(target, "Nightglass.Session.exe"), "--gaming");
    foreach (var c in InstallPlan.Build(options)) { log.Info($@"Set {c.Key}\{c.Name}: {c.Reason}"); ledger.Apply(c, ours: options.HoldFirmware && InstallPlan.Firmware.Contains(c)); }
    if (options.AutoSignInUser is { } account)
        try { KeepBlankPassword(account); }
        catch (Exception e) { log.Error("Password expiry", e); Console.WriteLine($"Password expiry could not be turned off for {account}. Windows may ask for a new password in about 42 days."); }
    if (args.Contains("--remove-bloatware"))
        try { RemoveExtras(fresh: args.Contains("--hold-firmware")); }
        catch (Exception e) { log.Error("Bloatware", e); Console.WriteLine("Windows' extra apps were not all removed. Settings, System can do it later."); }
    log.Info("Installed");
    Console.WriteLine("\nNightglass is installed. Restart to begin in Gaming Mode.");
    return 0;
}

int FirmwareUpdates(string? choice)
{
    if (choice is not ("hold" or "allow")) { Console.WriteLine("Say hold or allow."); return 1; }
    if (choice == "hold") foreach (var c in InstallPlan.Firmware) ledger.Apply(c);
    else foreach (var note in ledger.Revert(InstallPlan.Firmware)) Console.WriteLine(note);
    log.Info($"Firmware updates: {choice}");
    Console.WriteLine(choice == "hold" ? "Windows Update no longer installs BIOS and firmware updates by itself. Get them from the maker's support page." : "Windows Update may install BIOS and firmware updates again.");
    return 0;
}

int Extras(string? choice)
{
    switch (choice)
    {
        case "list":
            Console.WriteLine("These apps are removed when they are there:");
            foreach (var a in Bloatware.Apps) Console.WriteLine($"  {a.Title}  ({a.Name})");
            Console.WriteLine("\nThese settings are changed, and the old values are kept:");
            foreach (var reason in Bloatware.Settings("user").Select(c => c.Reason).Distinct()) Console.WriteLine("  " + reason);
            Console.WriteLine("\nNot touched: Microsoft Store, Xbox, Edge, OneDrive, Photos, Sticky Notes, security, drivers and your maker's programs.");
            return 0;
        case "remove":
            if (!quiet)
            {
                Extras("list");
                Console.Write("\nData that is only in these apps is lost, such as Outlook accounts set up on this device. Apps can come back from the Microsoft Store.\nType yes to continue: ");
                if (Console.ReadLine()?.Trim().ToLowerInvariant() != "yes") { Console.WriteLine("Nothing was changed."); return 1; }
            }
            return RemoveExtras(fresh: false);
        case "restore":
            foreach (var note in ledger.Revert(Bloatware.Settings(UserSid()))) Console.WriteLine(note);
            log.Info("Bloatware: settings restored");
            Console.WriteLine("The settings are back as they were.");
            foreach (var a in JsonStore.Load(Bloatware.ListFile, () => new List<WindowsExtra>()))
            {
                Console.WriteLine($"  {a.Title}: {a.StorePage}");
                if (!quiet && a.StorePage is { } page) { Process.Start(new ProcessStartInfo(page) { UseShellExecute = true })?.Dispose(); Console.Write("    Its page is open in the Store. Press Enter for the next one."); Console.ReadLine(); }
            }
            return 0;
        default: Console.WriteLine("Say list, remove or restore."); return 1;
    }
}

int RemoveExtras(bool fresh)
{
    foreach (var c in Bloatware.Settings(UserSid())) ledger.Apply(c);
    var removed = JsonStore.Load(Bloatware.ListFile, () => new List<WindowsExtra>());
    var (gone, left) = (0, 0);
    Console.WriteLine("Removing Windows' extra apps. This takes a few minutes.");
    var script = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(Bloatware.Script(fresh ? Bloatware.Apps.Concat(Bloatware.Advertised) : Bloatware.Apps)));
    var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"), ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand", script]) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
    start.Environment.Remove("PSModulePath"); // a newer PowerShell leaves its own here, and then the commands are not found
    using var p = Process.Start(start)!;
    while (p.StandardOutput.ReadLine() is { } line)
    {
        if (Bloatware.Read(line) is not { } r) { if (line.Trim().Length > 0) log.Info("PowerShell: " + line.Trim()); continue; }
        if (!r.Gone) { left++; log.Info($"Kept {r.App.Name}: {r.Detail}"); Console.WriteLine($"  {r.App.Title} stays: {r.Detail}"); continue; }
        gone++; log.Info($"Removed {r.App.Name}"); Console.WriteLine($"  {r.App.Title} removed");
        removed.RemoveAll(a => a.Name == r.App.Name); removed.Add(r.App); JsonStore.Save(Bloatware.ListFile, removed);
    }
    p.WaitForExit();
    log.Info($"Bloatware: {gone} removed, {left} left, code {p.ExitCode}");
    Console.WriteLine($"{gone} apps removed{(left > 0 ? $", {left} could not be removed. The log says why: {log.FilePath}" : "")}.");
    return p.ExitCode != 0 || left > 0 ? 4 : 0;
}

string UserSid()
{
    try { var (domain, name) = SignedInUser(); return ((SecurityIdentifier)new NTAccount(domain, name).Translate(typeof(SecurityIdentifier))).Value; }
    catch (InvalidOperationException) { using var me = WindowsIdentity.GetCurrent(); return me.User!.Value; }
}

int Uninstall()
{
    if (!quiet)
    {
        Console.Write("Remove LAUNCHR and restore the previous settings? Your games and saved library stay.\nIf you use a performance profile, first set Performance to Windows default in LAUNCHR, which puts your power settings back.\nType yes: ");
        if (Console.ReadLine()?.Trim().ToLowerInvariant() != "yes") { Console.WriteLine("Nothing was changed."); return 1; }
    }
    foreach (var note in ledger.RevertAll()) { Console.WriteLine(note); log.Info(note); }
    RemoveService(Service);
    StopPrograms(Product.Id);
    File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Gaming Mode.lnk"));
    DeleteFolder(target);
    DeleteFolder(UpdateFiles.ForThisDevice().Folder);
    log.Info("Uninstalled");
    Console.WriteLine("LAUNCHR is removed. Restart to return to the normal Windows desktop.\nIf you used a performance profile, reset it with: powercfg /restoredefaultschemes (this also removes custom power plans).");
    return 0;
}

// Up to 0.1.3 this product was called Vela. Its settings are undone by its own ledger, so nothing of it stays active.
void MoveFromVela()
{
    const string old = "Vela";
    var oldTarget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), old);
    var oldLedger = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), old, "install-state.json");
    if (!Directory.Exists(oldTarget) && !File.Exists(oldLedger)) return;
    log.Info("Replacing Vela");
    RemoveService(old + "Watchdog");
    foreach (var note in new ChangeLedger(oldLedger, new WindowsRegistry()).RevertAll()) log.Info(note);
    StopPrograms(old);
    var (domain, name) = SignedInUser();
    var sid = ((SecurityIdentifier)new NTAccount(domain, name).Translate(typeof(SecurityIdentifier))).Value;
    if (Registry.GetValue($@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{sid}", "ProfileImagePath", null) is string profile)
    {
        // Favourites, playtime, buttons and settings move along.
        var (from, to) = (Path.Combine(profile, "AppData", "Local", old), Path.Combine(profile, "AppData", "Local", Product.Id));
        if (Directory.Exists(from) && !Directory.Exists(to)) try { Directory.Move(from, to); } catch (IOException e) { log.Error("Moving the library", e); Console.WriteLine($"The old library stays in {from}."); }
    }
    DeleteFolder(oldTarget);
    Console.WriteLine($"Vela is replaced by {Product.Name}. Your library and settings are kept.");
}

// Files in use, this program included, go at the next restart.
static void DeleteFolder(string folder)
{
    if (!Directory.Exists(folder)) return;
    foreach (var f in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MoveFileEx(f, null, 4); }
    foreach (var d in Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length).Append(folder)) try { Directory.Delete(d); } catch (IOException) { MoveFileEx(d, null, 4); }
}

int Rollback()
{
    var files = UpdateFiles.ForThisDevice();
    if (!File.Exists(Path.Combine(files.Previous, "Nightglass.Session.exe"))) { Console.WriteLine("There is no earlier version to go back to."); return 1; }
    var count = Updater.Schedule(files.Previous, target, (from, to) => { if (!MoveFileEx(from, to, 1 | 4)) throw new System.ComponentModel.Win32Exception(); });
    files.Automatic = false; // otherwise the same update would come straight back
    files.Status = new(UpdateState.NotChecked);
    log.Info($"Rollback scheduled, {count} files");
    Console.WriteLine("The earlier version returns at the next restart. Automatic updates are now off; turn them on again in Settings, Updates.");
    return 0;
}

int SensorDriver(bool remove)
{
    if (Winget() is not { } winget) return 3;
    using var p = Process.Start(new ProcessStartInfo(winget, remove ? StorePackages.RemoveArguments(StorePackages.SensorDriverPackage) : StorePackages.Arguments(StorePackages.SensorDriverPackage)) { UseShellExecute = false })!;
    p.WaitForExit();
    log.Info($"winget {StorePackages.SensorDriverPackage}{(remove ? " (remove)" : "")}: {p.ExitCode}");
    return p.ExitCode == 0 ? 0 : 4;
}

string? Winget()
{
    var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "winget.exe");
    if (!File.Exists(winget)) { log.Error("winget is not available"); Console.WriteLine("Windows' package manager is not ready yet. It arrives with the first Microsoft Store updates."); return null; }
    return winget;
}

int InstallStores(string[] wanted)
{
    if (Winget() is not { } winget) return 3;
    var failed = 0;
    foreach (var id in wanted)
    {
        if (!StorePackages.Winget.TryGetValue(id, out var package)) { Console.WriteLine($"Unknown store: {id}"); failed++; continue; }
        Console.WriteLine($"\nInstalling {package}");
        using var p = Process.Start(new ProcessStartInfo(winget, StorePackages.Arguments(package)) { UseShellExecute = false })!;
        p.WaitForExit();
        log.Info($"winget {package}: {p.ExitCode}");
        if (p.ExitCode != 0) failed++;
    }
    return failed == 0 ? 0 : 4;
}

int Status()
{
    Console.WriteLine($"Files: {(File.Exists(Path.Combine(target, "Nightglass.Session.exe")) ? target : "not installed")}");
    using var s = ServiceController.GetServices().FirstOrDefault(x => x.ServiceName == Service);
    Console.WriteLine($"Recovery service: {s?.Status.ToString() ?? "not installed"}");
    var registry = new WindowsRegistry();
    foreach (var a in ledger.Applied) Console.WriteLine($"  [{(registry.Read(a.Key, a.Name) == a.After ? "active" : "changed since")}] {a.Reason}");
    return 0;
}

static void CopyFiles(string from, string to)
{
    foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
    {
        var destination = Path.Combine(to, Path.GetRelativePath(from, file));
        if (Path.GetFullPath(file).Equals(Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(file, destination, overwrite: true);
    }
}

void AddService()
{
    Sc("create", Service, "binPath=", $"\"{Path.Combine(target, "Nightglass.Service.exe")}\"", "start=", "auto", "DisplayName=", "LAUNCHR recovery watchdog");
    Sc("description", Service, "Opens the Windows desktop if Gaming Mode and its own recovery have both failed.");
    Sc("failure", Service, "reset=", "86400", "actions=", "restart/5000/restart/5000/restart/30000");
    Sc("start", Service);
}

static void StopPrograms(string product)
{
    foreach (var name in new[] { product + ".Session", product + ".Launcher" })
        foreach (var p in Process.GetProcessesByName(name)) using (p) { p.Kill(); p.WaitForExit(5000); }
}

// Windows expires local passwords after 42 days by default, and the prompt would interrupt automatic sign-in.
void KeepBlankPassword(string name)
{
    using var search = new ManagementObjectSearcher($"SELECT * FROM Win32_UserAccount WHERE LocalAccount = TRUE AND Name = '{name.Replace("\\", "\\\\").Replace("'", "\\'")}'");
    foreach (ManagementObject user in search.Get()) using (user) { user["PasswordExpires"] = false; user.Put(); log.Info($"Password expiry turned off for {name}"); }
}

static void RemoveService(string name)
{
    if (!ServiceController.GetServices().Any(s => s.ServiceName == name)) return;
    using (var s = new ServiceController(name))
        if (s.Status != ServiceControllerStatus.Stopped) { s.Stop(); s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20)); }
    Sc("delete", name);
}

static void Sc(params string[] arguments)
{
    using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
    var output = p.StandardOutput.ReadToEnd();
    p.WaitForExit();
    if (p.ExitCode != 0) throw new InvalidOperationException($"sc {arguments[0]} failed: {output.Trim()}");
}

static void Shortcut(string path, string exe, string arguments)
{
    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
    var link = shell.CreateShortcut(path);
    link.TargetPath = exe; link.Arguments = arguments; link.Description = "Return to Gaming Mode"; link.Save();
}

void RestorePoint()
{
    try
    {
        using var restore = new ManagementClass(@"\\.\root\default", "SystemRestore", null);
        using var p = restore.GetMethodParameters("CreateRestorePoint");
        (p["Description"], p["RestorePointType"], p["EventType"]) = ("Before installing LAUNCHR", 0u, 100u);
        var result = Convert.ToUInt32(restore.InvokeMethod("CreateRestorePoint", p, null)["ReturnValue"]);
        Console.WriteLine(result == 0 ? "A restore point was created." : "No restore point was created, because System Restore is off. Uninstall still works.");
    }
    catch (Exception e) { log.Error("Restore point", e); Console.WriteLine("No restore point was created. Uninstall still works."); }
}

static (string Domain, string Name) SignedInUser()
{
    static string Query(uint session, int what)
    {
        if (!WTSQuerySessionInformation(0, session, what, out var p, out _)) throw new System.ComponentModel.Win32Exception();
        try { return Marshal.PtrToStringUni(p) ?? ""; } finally { WTSFreeMemory(p); }
    }
    var id = (uint)Process.GetCurrentProcess().SessionId;
    var name = Query(id, 5);
    return name.Length > 0 ? (Query(id, 7), name) : throw new InvalidOperationException("Nobody is signed in at this screen.");
}

// Windows refuses blank passwords for this kind of sign-in, and the error tells "blank but correct" from "wrong".
static bool HasNoPassword(string domain, string name)
{
    if (LogonUser(name, domain, "", 2, 0, out var token)) { CloseHandle(token); return true; }
    return Marshal.GetLastWin32Error() == 1327; // ERROR_ACCOUNT_RESTRICTION
}

[DllImport("wtsapi32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool WTSQuerySessionInformation(nint server, uint session, int info, out nint buffer, out int size);
[DllImport("wtsapi32")] static extern void WTSFreeMemory(nint p);
[DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool LogonUser(string user, string domain, string password, int type, int provider, out nint token);
[DllImport("kernel32")] static extern bool CloseHandle(nint h);
[DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool MoveFileEx(string from, string? to, int flags);

sealed class WindowsRegistry : IRegistryStore
{
    static (RegistryKey Root, string Path) Split(string key)
    {
        var i = key.IndexOf('\\');
        var hive = key[..i] switch { "HKLM" => RegistryHive.LocalMachine, "HKU" => RegistryHive.Users, var h => throw new ArgumentException(h) };
        return (RegistryKey.OpenBaseKey(hive, RegistryView.Registry64), key[(i + 1)..]);
    }
    public RegistryData? Read(string key, string name)
    {
        var (root, path) = Split(key);
        using (root) using (var k = root.OpenSubKey(path))
            return k?.GetValue(name) switch { null => null, int n => new(ValueKind.Number, n.ToString()), var v => new(ValueKind.Text, v.ToString()!) };
    }
    public void Write(string key, string name, RegistryData d)
    {
        var (root, path) = Split(key);
        using (root) using (var k = root.CreateSubKey(path))
            if (d.Kind == ValueKind.Number) k.SetValue(name, int.Parse(d.Value), RegistryValueKind.DWord); else k.SetValue(name, d.Value, RegistryValueKind.String);
    }
    public void Delete(string key, string name)
    {
        var (root, path) = Split(key);
        using (root) using (var k = root.OpenSubKey(path, writable: true)) k?.DeleteValue(name, throwOnMissingValue: false);
    }
}
