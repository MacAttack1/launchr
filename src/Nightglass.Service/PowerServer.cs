using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Nightglass.Core.Device;
using Nightglass.Core.Infrastructure;
using Nightglass.Platform.Windows;

/// <summary>
/// Switches Lenovo's own power modes, which Windows allows only to administrators. The person at the device can ask for one of the
/// three modes that the maker built in, and for nothing else.
/// </summary>
sealed class PowerServer(Log log)
{
    readonly SemaphoreSlim _one = new(1);

    public async Task RunAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                var rules = new PipeSecurity();
                rules.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
                rules.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
                rules.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
                pipe = NamedPipeServerStreamAcl.Create(DevicePower.Pipe, PipeDirection.InOut, 4, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, rules);
                await pipe.WaitForConnectionAsync(stop);
                _ = ServeAsync(pipe, stop);
            }
            catch (OperationCanceledException) { pipe?.Dispose(); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                pipe?.Dispose();
                try { await Task.Delay(5000, stop); } catch (OperationCanceledException) { return; }
            }
        }
    }

    async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken stop)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop); limit.CancelAfter(10000);
        try
        {
            await using var _ = pipe;
            var line = new StringBuilder(); var one = new byte[1];
            while (line.Length < 8 && await pipe.ReadAsync(one, limit.Token) > 0 && one[0] != '\n') line.Append((char)one[0]);
            if (DevicePower.ReadRequest(line.ToString()) is not { } wanted) return;
            await _one.WaitAsync(limit.Token);
            int? now;
            try { now = await Task.Run(() => wanted == 0 ? LenovoPower.Read(log.Info) : LenovoPower.Set(wanted, log.Info)); } finally { _one.Release(); }
            if (wanted != 0) log.Info($"Power mode {wanted} was asked for, the device is at {now?.ToString() ?? "none"}");
            await pipe.WriteAsync(Encoding.ASCII.GetBytes(DevicePower.Answer(now) + "\n"), limit.Token);
            pipe.WaitForPipeDrain();
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
        catch (Exception e) { log.Error("Power mode", e); }
    }
}
