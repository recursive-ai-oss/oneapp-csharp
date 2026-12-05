using System.Net;
using System.Net.Sockets;

namespace OneApp.Cli.Tests;

[Collection("Console output")]
public sealed class DeadAppTests
{
    // A port that accepts a connection and closes it stands in for an app that has stopped behind a forwarded port.
    private static async Task<(int Exit, string Output)> Run(string[] argv)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var accepting = Task.Run(async () =>
        {
            while (true)
            {
                using var c = await listener.AcceptTcpClientAsync();
            }
        });

        var old = Console.Out;
        var sw = new StringWriter();
        Console.SetOut(sw);
        try
        {
            var exit = await Program.Main([.. argv, "--app", $"tcp:127.0.0.1:{port}"]);
            return (exit, sw.ToString());
        }
        finally
        {
            Console.SetOut(old);
            listener.Stop();
            try { await accepting; } catch (Exception) { }
        }
    }

    [Theory]
    [InlineData("tools")]
    [InlineData("call", "status")]
    [InlineData("query", "#a")]
    [InlineData("click", "#a")]
    [InlineData("tap", "#a")]
    [InlineData("capture")]
    public async Task EveryVerbAgainstAStoppedAppExitsThreeWithTheMessage(params string[] argv)
    {
        var (exit, output) = await Run(argv);
        Assert.Equal(3, exit);
        Assert.Contains("\"code\":\"connect_failed\"", output);
        Assert.Contains("Is the app still running?", output);
    }

    [Fact]
    public async Task ANoAppAddressExitsThree()
    {
        var old = Console.Out;
        var sw = new StringWriter();
        Console.SetOut(sw);
        try
        {
            Assert.Equal(3, await Program.Main(["call", "status", "--app", "unix:/nonexistent/none.sock"]));
        }
        finally
        {
            Console.SetOut(old);
        }

        Assert.Contains("connect_failed", sw.ToString());
    }
}
