#if ONEAPP_HARNESS
using System.Net.Sockets;
using System.Text.Json;
using OneApp;
using OnePlatform;
using RecursiveAI.OneModelContext;
using RecursiveAI.OneModelContext.Protocol;
using Relay;

namespace Relay.Tests;

/// <summary>Every Relay screen, in both themes and two window sizes, passes the harness's layout check with no findings.</summary>
[Collection("Relay apps")]
public sealed class LayoutTests : IDisposable
{
    private readonly string _dir = Path.Combine(OneApp.Harness.HarnessDirectory.Resolve(), "t" + Guid.NewGuid().ToString("N")[..8]);

    public LayoutTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    public static TheoryData<int, int, bool, string> Cases()
    {
        var data = new TheoryData<int, int, bool, string>();
        foreach (var (w, h) in new[] { (960, 996), (1280, 800), (1200, 800), (390, 844) })
        {
            foreach (var dark in new[] { false, true })
            {
                foreach (var screen in new[] { "overview", "deployments", "services", "settings", "dialog", "palette" })
                {
                    // The button that opens the deploy dialog is not shown on a phone-width window.
                    if (w > 400 || screen != "dialog")
                    {
                        data.Add(w, h, dark, screen);
                    }
                }
            }
        }

        return data;
    }

    // The app's loop runs here, on the test thread, while the client talks from another task.
    private static JsonElement Finish(AppHost host, Task<JsonElement> task)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            host.Step(5);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), "the script did not finish");
        }

        return task.GetAwaiter().GetResult();
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheScreenHasNoLayoutFindings(int width, int height, bool dark, string screen)
    {
        var start = screen is "dialog" or "palette" ? "overview" : screen;
        using var host = AppHost.Create(new AppOptions(new RelayApp { Dark = dark, Screen = start })
        {
            Width = width,
            Height = height,
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Harness = "unix:" + Path.Combine(_dir, "app.sock"),
        });
        host.Step(0);

        var task = Task.Run(async () =>
        {
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(host.HarnessAddress![5..]));
            await using var client = await ContextClient.ConnectAsync(ContextTransport.Stream(new NetworkStream(socket, ownsSocket: true)));

            async Task<JsonElement> Call(string verb, string args = "{}")
            {
                var result = await client.CallToolAsync(verb, JsonDocument.Parse(args).RootElement);
                var text = ((TextContent)result.Content[0]).Text;
                Assert.True(result.IsError != true, text);
                return JsonDocument.Parse(text).RootElement.Clone();
            }

            if (screen == "dialog")
            {
                await Call("click", """{"selector":"#new-deployment"}""");
                await Call("wait", """{"ms":300}""");
                Assert.NotEmpty((await Call("query", """{"selector":"[role=dialog]"}""")).GetProperty("matches").EnumerateArray());
            }
            else if (screen == "palette")
            {
                await Call("press", """{"keys":"Ctrl+K"}""");
                await Call("wait", """{"ms":300}""");
            }

            return await Call("layout_check", """{"limit":50}""");
        });
        var check = Finish(host, task);
        Assert.True(check.GetProperty("count").GetInt32() == 0, $"{screen} {width}x{height} {(dark ? "dark" : "light")}: " + check.GetProperty("findings"));
    }
}
#endif
