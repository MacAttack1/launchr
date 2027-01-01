using System.IO.Pipes;
using System.Management;
using System.Text;
using Microsoft.Win32;
using Nightglass.Core.Device;
namespace Nightglass.Platform.Windows;

/// <summary>Talks to the device's own firmware through the interface that Lenovo's program uses as well. Needs administrator rights, so the service does this.</summary>
public static class LenovoPower
{
    /// <summary>Null on devices without these modes.</summary>
    public static int? Read(Action<string> log) => With(log, g => Mode(g));
    /// <summary>Returns the mode that the device reports afterwards.</summary>
    public static int? Set(int mode, Action<string> log) => mode is < 1 or > 3 ? null : With(log, g =>
    {
        using var input = g.GetMethodParameters("SetSmartFanMode");
        input["Data"] = mode;
        using var _ = g.InvokeMethod("SetSmartFanMode", input, null);
        return Mode(g);
    });

    static int? Mode(ManagementObject g) { using var r = g.InvokeMethod("GetSmartFanMode", null, null); return r?["Data"] is { } d ? Convert.ToInt32(d) : null; }
    static int? With(Action<string> log, Func<ManagementObject, int?> use)
    {
        try
        {
            using var search = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM LENOVO_GAMEZONE_DATA");
            using var found = search.Get();
            foreach (ManagementObject g in found) using (g) return use(g);
        }
        catch (ManagementException e) when (e.ErrorCode is ManagementStatus.InvalidClass or ManagementStatus.NotFound or ManagementStatus.InvalidNamespace or ManagementStatus.NotSupported) { } // another maker's device
        catch (Exception e) { log($"Lenovo power mode: {e.Message}"); }
        return null;
    }
}

/// <summary>Asks LAUNCHR's service for the device's power mode.</summary>
static class PowerLink
{
    /// <param name="mode">Null to only ask.</param>
    public static int? Ask(int? mode, Action<string> log)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", DevicePower.Pipe, PipeDirection.InOut, PipeOptions.Asynchronous, System.Security.Principal.TokenImpersonationLevel.Identification);
            pipe.Connect(1500);
            pipe.Write(Encoding.ASCII.GetBytes(DevicePower.Request(mode) + "\n"));
            using var reader = new StreamReader(pipe, Encoding.ASCII);
            using var limit = new CancellationTokenSource(5000);
            return DevicePower.ReadAnswer(reader.ReadLineAsync(limit.Token).AsTask().GetAwaiter().GetResult());
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException or OperationCanceledException) { log("The service did not answer about the power mode: " + e.Message); return null; }
    }
}

public static class ThisDevice
{
    public static DeviceModel Model { get; } = Read();
    static DeviceModel Read()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        string V(string name) => k?.GetValue(name) as string ?? "";
        return new(V("SystemManufacturer"), V("SystemProductName"), V("SystemFamily") + " " + V("SystemVersion"));
    }
}
