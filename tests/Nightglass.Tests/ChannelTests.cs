using System.IO.Pipes;
using System.Text;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Tests;

public class ChannelTests
{
    [Fact] public async Task Round_trips_and_skips_garbage()
    {
        var name = "nightglass-test-" + Guid.NewGuid().ToString("N");
        await using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await Task.WhenAll(server.WaitForConnectionAsync(), client.ConnectAsync());
        using var a = new MessageChannel(server); using var b = new MessageChannel(client);
        await client.WriteAsync(Encoding.UTF8.GetBytes("not json\n{\"type\":\"format c\"}\n"));
        var sent = new LaunchGameRequest("k", "T", new(LaunchKind.Executable, "x.exe", "-a"));
        await b.SendAsync(sent);
        Assert.Equal(sent, await a.ReceiveAsync());
        await a.SendAsync(new ActionTriggered(SystemAction.PowerMenu));
        Assert.Equal(new ActionTriggered(SystemAction.PowerMenu), await b.ReceiveAsync());
        await client.DisposeAsync();
        Assert.Null(await a.ReceiveAsync());
    }
}
