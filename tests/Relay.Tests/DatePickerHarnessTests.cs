#if ONEAPP_HARNESS
using System.Net.Sockets;
using System.Text.Json;
using OneApp;
using OnePlatform;
using RecursiveAI.OneModelContext;
using RecursiveAI.OneModelContext.Protocol;
using Relay;

namespace Relay.Tests;

/// <summary>The Deployments screen's date picker, used through the harness the way a person (or a tool) would: open it, move with the keys, pick, close; and its roles in the accessibility tree.</summary>
[Collection("Relay apps")]
public sealed class DatePickerHarnessTests : IDisposable
{
    private readonly string _dir = Path.Combine(OneApp.Harness.HarnessDirectory.Resolve(), "t" + Guid.NewGuid().ToString("N")[..8]);

    public DatePickerHarnessTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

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

    private static IEnumerable<JsonElement> Walk(JsonElement node)
    {
        yield return node;
        if (node.TryGetProperty("children", out var kids))
        {
            foreach (var kid in kids.EnumerateArray())
            {
                foreach (var n in Walk(kid))
                {
                    yield return n;
                }
            }
        }
    }

    private JsonElement Run(Func<Func<string, string, Task<JsonElement>>, Task<JsonElement>> script)
    {
        using var host = AppHost.Create(new AppOptions(new RelayApp { Screen = "deployments" })
        {
            Width = 1280,
            Height = 800,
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
            return await script(async (verb, args) =>
            {
                var result = await client.CallToolAsync(verb, JsonDocument.Parse(args).RootElement);
                var text = ((TextContent)result.Content[0]).Text;
                Assert.True(result.IsError != true, text);
                return JsonDocument.Parse(text).RootElement.Clone();
            });
        });
        return Finish(host, task);
    }

    [Fact]
    public void OpenMoveWithTheKeysPickAndEscapeCloses()
    {
        var log = Run(async call =>
        {
            await call("click", """{"selector":"#since-filter"}""");
            await call("wait", """{"selector":"[role=dialog] [role=grid]"}""");
            var focused = await call("query", """{"selector":"[role=dialog] button.day[tabindex='0']"}""");
            string first = focused.GetProperty("matches")[0].GetProperty("attributes").GetProperty("aria-label").GetString()!;
            // Today is the last day that can be picked: two days back, then a week up, which crosses into November.
            await call("press", """{"keys":"ArrowLeft"}""");
            await call("press", """{"keys":"ArrowLeft"}""");
            await call("press", """{"keys":"ArrowUp"}""");
            var moved = await call("query", """{"selector":"[role=dialog] button.day[tabindex='0']"}""");
            var movedDay = moved.GetProperty("matches")[0];
            await call("press", """{"keys":"Enter"}""");
            await call("wait", """{"ms":200}""");
            var closed = await call("query", """{"selector":"[role=dialog]"}""");
            var label = await call("query", """{"selector":"#since-filter [data-slot=date-picker-value]"}""");
            var count = await call("query", """{"selector":"#count"}""");

            // Reopen and close with Escape; the value stays.
            await call("click", """{"selector":"#since-filter"}""");
            await call("wait", """{"selector":"[role=dialog]"}""");
            await call("press", """{"keys":"Escape"}""");
            await call("wait", """{"ms":200}""");
            var closedAgain = await call("query", """{"selector":"[role=dialog]"}""");
            var labelAfter = await call("query", """{"selector":"#since-filter [data-slot=date-picker-value]"}""");
            var focus = await call("query", """{"selector":"#since-filter"}""");
            return JsonDocument.Parse(JsonSerializer.Serialize(new
            {
                first,
                movedTo = movedDay.GetProperty("attributes").GetProperty("aria-label").GetString(),
                movedFocused = movedDay.GetProperty("focused").GetBoolean(),
                closed = closed.GetProperty("count").GetInt32(),
                label = label.GetProperty("matches")[0].GetProperty("text").GetString(),
                count = count.GetProperty("matches")[0].GetProperty("text").GetString(),
                closedAgain = closedAgain.GetProperty("count").GetInt32(),
                labelAfter = labelAfter.GetProperty("matches")[0].GetProperty("text").GetString(),
                focusBack = focus.GetProperty("matches")[0].GetProperty("focused").GetBoolean(),
            })).RootElement.Clone();
        });
        Assert.Equal("Thursday, December 3, 2026", log.GetProperty("first").GetString());
        Assert.Equal("Tuesday, November 24, 2026", log.GetProperty("movedTo").GetString());
        Assert.True(log.GetProperty("movedFocused").GetBoolean());
        Assert.Equal(0, log.GetProperty("closed").GetInt32());
        Assert.Equal("Nov 24, 2026", log.GetProperty("label").GetString());
        Assert.Equal(0, log.GetProperty("closedAgain").GetInt32());
        Assert.Equal("Nov 24, 2026", log.GetProperty("labelAfter").GetString());
        Assert.True(log.GetProperty("focusBack").GetBoolean());
    }

    [Fact]
    public void TheAccessibilityTreeHasTheDialogGridRowsAndCells()
    {
        var tree = Run(async call =>
        {
            await call("click", """{"selector":"#since-filter"}""");
            await call("wait", """{"selector":"[role=dialog] [role=grid]"}""");
            await call("press", """{"keys":"ArrowLeft"}""");
            await call("press", """{"keys":"Enter"}""");
            await call("click", """{"selector":"#since-filter"}""");
            await call("wait", """{"selector":"[role=dialog] [role=grid]"}""");
            return await call("a11y", """{"selector":"[role=dialog]"}""");
        });
        var nodes = Walk(tree).ToList();
        string Role(JsonElement n) => n.TryGetProperty("role", out var r) ? r.GetString()! : "";
        Assert.Equal("dialog", Role(nodes[0]));
        Assert.Single(nodes, n => Role(n) == "grid");
        Assert.Equal(7, nodes.Count(n => Role(n) == "columnheader"));
        Assert.True(nodes.Count(n => Role(n) == "row") >= 5);
        Assert.True(nodes.Count(n => Role(n) == "gridcell") >= 28);
        Assert.Single(nodes, n => Role(n) == "gridcell" && n.TryGetProperty("selected", out var s) && s.GetBoolean());
    }
}
#endif
