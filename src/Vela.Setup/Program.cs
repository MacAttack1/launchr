using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;
using Vela.Core.Infrastructure;
using Vela.Core.Setup;

const string Service = "VelaWatchdog";
var target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Vela");
var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Vela");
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
        default:
            Console.WriteLine("""
                Vela setup

                  plan        Show every change without making any
                  install     Install Vela and use Gaming Mode for the signed-in account
                  uninstall   Undo every change and remove Vela
                  status      Show what is installed and which changes are active

                Options for plan and install
                  --auto-sign-in   Start without the sign-in screen. Only for an account that has no password.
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
    if (auto && !HasNoPassword(domain, name)) throw new InvalidOperationException($"{name} has a password. Vela does not store passwords, so automatic sign-in was not set up. Microsoft's free Autologon tool can do it with an encrypted password.");
    return new(target, sid, auto ? name : null, auto ? domain : null);
}

void ShowPlan(InstallOptions o)
{
    Console.WriteLine($"Files go to {target}\nA recovery service named {Service} is added\nA \"Gaming Mode\" shortcut is added to the desktop\n\nRegistry changes:");
    foreach (var c in InstallPlan.Build(o)) Console.WriteLine($"  {c.Reason}\n      {c.Key}\\{c.Name} = {c.Value?.Value}");
    Console.WriteLine("\nThe old values are saved first, and uninstall puts them back.");
}

int Install()
{
    if (Environment.OSVersion.Version.Build < 22000) throw new PlatformNotSupportedException("Vela needs Windows 11.");
    // Vela is not code-signed yet, and Smart App Control blocks unsigned programs. As the shell, that would be a black screen.
    switch (Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\CI\Policy", "VerifiedAndReputablePolicyState", 0))
    {
        case 1: throw new InvalidOperationException("Smart App Control is on and would block Vela, which is not code-signed. Nothing was changed.");
        case 2: Console.WriteLine("Note: Smart App Control is in evaluation. If Windows later turns it on, it will block this unsigned version of Vela.\n"); log.Info("Smart App Control is in evaluation"); break;
    }
    var options = Options();
    ShowPlan(options);
    if (!quiet)
    {
        Console.Write("\nType yes to continue: ");
        if (Console.ReadLine()?.Trim().ToLowerInvariant() != "yes") { Console.WriteLine("Nothing was changed."); return 1; }
        RestorePoint();
    }
    foreach (var needed in new[] { "Vela.Session.exe", "Vela.Launcher.exe", "Vela.Service.exe" })
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, needed))) throw new FileNotFoundException($"{needed} is missing next to the setup program.");

    RemoveService(); // releases files during an upgrade
    StopVela();
    CopyFiles(AppContext.BaseDirectory, target);
    AddService();
    Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Gaming Mode.lnk"), Path.Combine(target, "Vela.Session.exe"), "--gaming");
    foreach (var c in InstallPlan.Build(options)) { log.Info($@"Set {c.Key}\{c.Name}: {c.Reason}"); ledger.Apply(c); }
    if (options.AutoSignInUser is { } account)
        try { KeepBlankPassword(account); }
        catch (Exception e) { log.Error("Password expiry", e); Console.WriteLine($"Password expiry could not be turned off for {account}. Windows may ask for a new password in about 42 days."); }
    log.Info("Installed");
    Console.WriteLine("\nVela is installed. Restart to begin in Gaming Mode.");
    return 0;
}

int Uninstall()
{
    if (!quiet)
    {
        Console.Write("Remove Vela and restore the previous settings? Your games and saved library stay.\nIf you use a performance profile, first set Performance to Windows default in Vela, which puts your power settings back.\nType yes: ");
        if (Console.ReadLine()?.Trim().ToLowerInvariant() != "yes") { Console.WriteLine("Nothing was changed."); return 1; }
    }
    foreach (var note in ledger.RevertAll()) { Console.WriteLine(note); log.Info(note); }
    RemoveService();
    StopVela();
    File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Gaming Mode.lnk"));
    // Files in use, this program included, go at the next restart.
    if (Directory.Exists(target))
    {
        foreach (var f in Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories)) try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MoveFileEx(f, null, 4); }
        foreach (var d in Directory.EnumerateDirectories(target, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length).Append(target)) try { Directory.Delete(d); } catch (IOException) { MoveFileEx(d, null, 4); }
    }
    log.Info("Uninstalled");
    Console.WriteLine("Vela is removed. Restart to return to the normal Windows desktop.\nIf you used a performance profile, reset it with: powercfg /restoredefaultschemes (this also removes custom power plans).");
    return 0;
}

int Status()
{
    Console.WriteLine($"Files: {(File.Exists(Path.Combine(target, "Vela.Session.exe")) ? target : "not installed")}");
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
    Sc("create", Service, "binPath=", $"\"{Path.Combine(target, "Vela.Service.exe")}\"", "start=", "auto", "DisplayName=", "Vela recovery watchdog");
    Sc("description", Service, "Opens the Windows desktop if Gaming Mode and its own recovery have both failed.");
    Sc("failure", Service, "reset=", "86400", "actions=", "restart/5000/restart/5000/restart/30000");
    Sc("start", Service);
}

static void StopVela()
{
    foreach (var name in new[] { "Vela.Session", "Vela.Launcher" })
        foreach (var p in Process.GetProcessesByName(name)) using (p) { p.Kill(); p.WaitForExit(5000); }
}

// Windows expires local passwords after 42 days by default, and the prompt would interrupt automatic sign-in.
void KeepBlankPassword(string name)
{
    using var search = new ManagementObjectSearcher($"SELECT * FROM Win32_UserAccount WHERE LocalAccount = TRUE AND Name = '{name.Replace("\\", "\\\\").Replace("'", "\\'")}'");
    foreach (ManagementObject user in search.Get()) using (user) { user["PasswordExpires"] = false; user.Put(); log.Info($"Password expiry turned off for {name}"); }
}

static void RemoveService()
{
    if (!ServiceController.GetServices().Any(s => s.ServiceName == Service)) return;
    using (var s = new ServiceController(Service))
        if (s.Status != ServiceControllerStatus.Stopped) { s.Stop(); s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20)); }
    Sc("delete", Service);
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
        (p["Description"], p["RestorePointType"], p["EventType"]) = ("Before installing Vela", 0u, 100u);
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
