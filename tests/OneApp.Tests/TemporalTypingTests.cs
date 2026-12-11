#if ONEAPP_HARNESS
using System.Net.Sockets;
using System.Text.Json;
using OnePlatform;
using RecursiveAI.OneModelContext;
using RecursiveAI.OneModelContext.Protocol;

namespace OneApp.Tests;

/// <summary>
/// Digits typed into date and time inputs fill the active segment and move on, as they do in Chrome: from a keyboard (a key with its character), from
/// key events alone, and through the harness <c>type</c> verb. Text inserted without any key event is ignored, as Chrome ignores it. A <c>&gt;</c> in the
/// typed string is the Right arrow, which moves to the next segment where typing does not.
/// </summary>
[Collection("Harness listeners")]
public sealed class TemporalTypingTests : IDisposable
{
    private readonly string _dir = Path.Combine(OneApp.Harness.HarnessDirectory.Resolve(), "t" + Guid.NewGuid().ToString("N")[..8]);

    public TemporalTypingTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static AppHost Open(string type, string? harness = null) =>
        AppHost.Create(new AppOptions($"<input id=\"f\" type=\"{type}\" style=\"width:240px;height:36px\">")
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 400,
            Height = 200,
            Harness = harness,
        });

    private static Key KeyOf(char c) => c is >= '0' and <= '9' ? (c == '0' ? Key.Digit0 : (Key)((int)Key.Digit1 + (c - '1'))) : (Key)((int)Key.A + (char.ToUpperInvariant(c) - 'A'));

    private static void Send(AppHost host, string text, bool withText)
    {
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        foreach (var c in text)
        {
            if (c == '>')
            {
                inj.KeyPress(id, Key.ArrowRight);
            }
            else if (withText)
            {
                inj.Key(id, KeyOf(c), true);
                inj.Text(id, c.ToString());
                inj.Key(id, KeyOf(c), false);
            }
            else
            {
                inj.KeyPress(id, KeyOf(c));
            }

            host.Step(0);
        }
    }

    private static string Value(AppHost host) => host.Page!.GetValue(host.Page.FindElement("f"));

    [Theory]
    [InlineData("date", "12122027", "2027-12-12")]
    [InlineData("date", "1", "")]
    [InlineData("date", "5", "")]
    [InlineData("time", "0945PM", "21:45")]
    [InlineData("time", "0945AM", "09:45")]
    [InlineData("time", "945p", "21:45")]
    [InlineData("datetime-local", "12122027>0945PM", "2027-12-12T21:45")]
    [InlineData("month", "12>2027", "2027-12")]
    [InlineData("week", "502027", "2027-W50")]
    public void TypedDigitsFillTheSegmentsInOrder(string type, string typed, string expected)
    {
        foreach (var withText in new[] { true, false })
        {
            using var host = Open(type);
            host.Step(0);
            host.Platform.Injector.KeyPress(host.Window.Id, Key.Tab);
            host.Step(0);
            Send(host, typed, withText);
            Assert.True(Value(host) == expected, $"{type} typed '{typed}' (character with the key: {withText}): '{Value(host)}'");
        }
    }

    [Fact]
    public void TextInsertedWithoutKeysIsIgnoredAsChromeDoesIt()
    {
        using var host = Open("date");
        host.Step(0);
        host.Platform.Injector.KeyPress(host.Window.Id, Key.Tab);
        host.Platform.Injector.Text(host.Window.Id, "12122027");
        host.Step(0);
        Assert.Equal("", Value(host));
    }

    [Fact]
    public async Task TheTypeVerbAndThePressVerbFillADateAndATime()
    {
        var captures = Path.Combine(_dir, "shots");
        using var host = Open("date", "unix:" + Path.Combine(_dir, "app.sock"));
        host.Step(0);
        var task = Task.Run(async () =>
        {
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(host.HarnessAddress![5..]));
            await using var client = await ContextClient.ConnectAsync(ContextTransport.Stream(new NetworkStream(socket, ownsSocket: true)));
            async Task<JsonElement> Call(string verb, string args)
            {
                var result = await client.CallToolAsync(verb, JsonDocument.Parse(args).RootElement);
                var text = ((TextContent)result.Content[0]).Text;
                Assert.True(result.IsError != true, text);
                return JsonDocument.Parse(text).RootElement.Clone();
            }

            string Val(JsonElement q) => q.GetProperty("matches")[0].GetProperty("value").GetString()!;

            await Call("focus", """{"selector":"#f"}""");
            await Call("type", """{"text":"12122027"}""");
            var typed = Val(await Call("query", """{"selector":"#f"}"""));
            await Call("capture", JsonSerializer.Serialize(new { path = Path.Combine(captures, "date-typed.png"), selector = "#f" }));
            await Call("press", """{"keys":"Backspace"}""");
            var cleared = Val(await Call("query", """{"selector":"#f"}"""));
            await Call("press", """{"keys":"1"}""");
            await Call("press", """{"keys":"3"}""");
            await Call("press", """{"keys":"0"}""");
            await Call("press", """{"keys":"1"}""");
            var pressed = Val(await Call("query", """{"selector":"#f"}"""));
            return JsonSerializer.SerializeToElement(new { typed, cleared, pressed });
        });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            host.Step(5);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), "the script did not finish");
        }

        var r = await task;
        Assert.Equal("2027-12-12", r.GetProperty("typed").GetString());
        Assert.True(File.Exists(Path.Combine(captures, "date-typed.png")));
        File.Copy(Path.Combine(captures, "date-typed.png"), Path.Combine(AppContext.BaseDirectory, "date-typed.png"), overwrite: true);
        Assert.Equal("", r.GetProperty("cleared").GetString());
        Assert.Equal("1301-12-12", r.GetProperty("pressed").GetString());
    }
}
#endif
