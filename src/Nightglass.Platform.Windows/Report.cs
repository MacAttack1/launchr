using System.Diagnostics;
using Microsoft.Win32;
using Nightglass.Core.Device;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Platform.Windows;

public static class Report
{
    const string Days = "TimeCreated[timediff(@SystemTime) <= 604800000]"; // a week

    public static string Save(string folder, AppPaths paths, DeviceSummary device)
    {
        var about = $"""
            {Product.Name} {Product.Version}
            {device.Model}
            {device.Processor}
            {device.Graphics}
            {device.Memory}, {Memory()}
            {device.Windows}
            {device.Storage}
            Page file: {PageFile()}
            Display adapters: {string.Join(", ", Screen.Adapters())}
            """;
        return SupportReport.Write(folder, [paths.Logs, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Nightglass", "logs")],
        [
            ("device.txt", about),
            ("crashed programs.txt", Events("Application", $"*[System[Provider[@Name='Application Error' or @Name='Application Hang' or @Name='.NET Runtime' or @Name='Windows Error Reporting'] and {Days}]]")),
            // 2004: memory ran out. 4101: the graphics driver stopped. 41 and 1001: the device itself stopped.
            ("windows.txt", Events("System", $"*[System[(Level=1 or Level=2 or EventID=2004 or EventID=4101 or EventID=1001) and {Days}]]")),
        ], [(Environment.UserName, "(user)"), (Environment.MachineName, "(device)")], DateTime.Now);
    }

    public static string Memory()
    {
        var m = new Native.MEMORYSTATUSEX { length = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        static double Gb(ulong n) => n / 1073741824.0;
        return Native.GlobalMemoryStatusEx(ref m) ? FormattableString.Invariant($"{Gb(m.availPhys):0.0} of {Gb(m.totalPhys):0.0} GB memory free, {Gb(m.availPage):0.0} of {Gb(m.totalPage):0.0} GB with the page file") : "memory unknown";
    }
    static string PageFile() => Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "PagingFiles", null) is string[] all && string.Join("; ", all) is { Length: > 0 } text ? text : "none";

    static string Events(string log, string query)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wevtutil.exe"), ["qe", log, "/q:" + query, "/c:120", "/rd:true", "/f:text"]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
            var wrong = p.StandardError.ReadToEndAsync();
            var text = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            return text.Length > 0 ? text : wrong.Result.Length > 0 ? wrong.Result : "Nothing in the last week.";
        }
        catch (Exception e) { return e.Message; }
    }
}
