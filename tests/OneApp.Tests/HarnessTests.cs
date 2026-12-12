#if ONEAPP_HARNESS
using System.Net.Sockets;
using System.Text.Json;
using OneApp;
using OnePlatform;
using RecursiveAI.OneModelContext;
using RecursiveAI.OneModelContext.Protocol;

namespace OneApp.Tests;

/// <summary>Drives the Hello sample over MCP on a real socket, with the app loop on the test thread as in a running app.</summary>
// One collection for every test that listens: each app writes its discovery file as <pid>.json, and these apps share the test process's pid.
[Collection("Harness listeners")]
public sealed class HarnessTests : IDisposable
{
    private readonly string _dir = Path.Combine(OneApp.Harness.HarnessDirectory.Resolve(), "t" + Guid.NewGuid().ToString("N")[..8]);
    private readonly HelloApp _hello = new();

    public HarnessTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    /// <summary>A socket path short enough for every platform, inside this test's own folder.</summary>
    internal string SocketPath(string name) => Path.Combine(_dir, name + ".sock");

    internal AppHost Start(string? harness = null, string? html = null, bool wrapTab = true) =>
        AppHost.Create(new AppOptions(html ?? HelloApp.LoadHtml())
        {
            Title = "Hello",
            Width = 800,
            Height = 560,
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Setup = html is null ? _hello.Wire : null,
            Harness = harness ?? "unix:" + Path.Combine(_dir, "app.sock"),
            WrapTabNavigation = wrapTab,
        });

    internal static async Task<ContextClient> ConnectAsync(string address, string? token)
    {
        Socket socket;
        if (address.StartsWith("unix:", StringComparison.Ordinal))
        {
            socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(address[5..]));
        }
        else
        {
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            var parts = address.Split(':');
            await socket.ConnectAsync(System.Net.IPAddress.Parse(parts[1]), int.Parse(parts[2]));
        }

        var stream = new NetworkStream(socket, ownsSocket: true);
        if (token is not null)
        {
            await stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(token + "\n"));
        }

        return await ContextClient.ConnectAsync(ContextTransport.Stream(stream));
    }

    // The app's loop runs here, on the test thread, while the client talks from another task.
    internal static T Drive<T>(AppHost host, string? token, Func<Session, Task<T>> script, Action<AppHost>? turn = null)
    {
        var task = Task.Run(async () =>
        {
            await using var client = await ConnectAsync(host.HarnessAddress!, token);
            return await script(new Session(client));
        });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            if (turn is null)
            {
                host.Step(5);
            }
            else
            {
                turn(host);
                Thread.Sleep(2);
            }

            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), "the script did not finish");
        }

        return task.GetAwaiter().GetResult();
    }

    private static T Finished<T>(Task<T> task) => task.GetAwaiter().GetResult();

    internal sealed class Session(ContextClient client)
    {
        public ContextClient Client { get; } = client;

        public async Task<(bool IsError, JsonElement Json, bool HasImage)> Call(string verb, string args = "{}")
        {
            var result = await Client.CallToolAsync(verb, JsonDocument.Parse(args).RootElement);
            var text = ((TextContent)result.Content[0]).Text;
            return (result.IsError == true, JsonDocument.Parse(text).RootElement.Clone(), result.Content.Any(c => c is ImageContent));
        }
    }

    [Fact]
    public void EveryVerbTheAppOffersHasACommandInTheTool()
    {
        using var host = Start();
        Drive(host, null, async s =>
        {
            var offered = (await s.Client.ListToolsAsync()).Select(t => t.Name).Order(StringComparer.Ordinal).ToArray();
            // A verb added to the app must be added to OneApp.Cli's VerbNames, which is what 'oneapp <verb>' and its help are built from.
            Assert.Equal(offered, OneApp.Cli.VerbNames.All.Order(StringComparer.Ordinal).ToArray());
            return true;
        });
    }

    [Fact]
    public void HelloIsDrivenOverMcp()
    {
        using var host = Start();
        var shots = Path.Combine(_dir, "hello.png");
        Drive(host, null, async s =>
        {
            var tools = await s.Client.ListToolsAsync();
            Assert.Contains(tools, t => t.Name == "click");
            Assert.Contains(tools, t => t.Name == "a11y");

            for (var i = 0; i < 3; i++)
            {
                var click = await s.Call("click", """{"selector":"#count"}""");
                Assert.False(click.IsError);
            }

            Assert.Equal("Clicked 3 times", (await s.Call("page_text", """{"selector":"#counter"}""")).Json.GetProperty("text").GetString());

            var type = await s.Call("type", """{"selector":"#name","text":"Ada"}""");
            Assert.False(type.IsError, type.Json.ToString());
            Assert.Equal("name", type.Json.GetProperty("focused").GetProperty("id").GetString());

            var q = (await s.Call("query", """{"selector":"#name"}""")).Json;
            Assert.Equal(1, q.GetProperty("count").GetInt32());
            var m = q.GetProperty("matches")[0];
            Assert.Equal("Ada", m.GetProperty("value").GetString());
            Assert.True(m.GetProperty("focused").GetBoolean());
            Assert.True(m.GetProperty("visible").GetBoolean());
            Assert.Equal("Hello, Ada!", (await s.Call("page_text", """{"selector":"#echo"}""")).Json.GetProperty("text").GetString());

            // The element under the pointer is found wherever it sits in document order, not only among the first described matches.
            Assert.False((await s.Call("hover", """{"selector":"#echo"}""")).IsError);
            var under = (await s.Call("query", """{"selector":"*","hovered":true,"limit":1}""")).Json;
            Assert.Equal(1, under.GetProperty("count").GetInt32());
            Assert.Equal("echo", under.GetProperty("matches")[0].GetProperty("id").GetString());

            var tree = (await s.Call("a11y")).Json.ToString();
            Assert.Contains("Clicked 3 times", tree);
            Assert.Contains("\"value\":\"Ada\"", tree);
            Assert.Contains("Hello, Ada!", tree);

            var waited = await s.Call("wait", """{"selector":"#echo","text":"Hello, Ada!","timeoutMs":2000}""");
            Assert.False(waited.IsError);

            var cap = await s.Call("capture", $$"""{"source":"raster","path":"{{shots.Replace("\\", "\\\\")}}"}""");
            Assert.False(cap.IsError, cap.Json.ToString());
            Assert.False(cap.HasImage);
            Assert.Equal(800, cap.Json.GetProperty("width").GetInt32());
            return 0;
        });
        Assert.True(new FileInfo(shots).Length > 1000);
    }

    [Fact]
    public void VerbsAddressADialogAndAMenuPopupByWindow()
    {
        using var host = Start(html: "<button id=main>Main</button>");
        var picked = new List<string>();
        var dialog = host.OpenWindow(new AppWindowOptions("<input id=f><button id=ok>OK</button><p id=t>closed</p>")
        {
            Parent = host.MainWindow,
        });
        host.Step(0);
        var dialogId = dialog.Window.Id;
        var shot = Path.Combine(_dir, "dialog.png");
        Drive(host, null, async s =>
        {
            var windows = (await s.Call("windows")).Json.GetProperty("windows");
            Assert.Equal(2, windows.GetArrayLength());
            Assert.Equal("dialog", windows[1].GetProperty("role").GetString());

            // No 'window' means the first main window, as before.
            Assert.Equal("main", (await s.Call("query", """{"selector":"button"}""")).Json.GetProperty("matches")[0].GetProperty("id").GetString());
            Assert.Equal("ok", (await s.Call("query", $$"""{"selector":"button","window":{{dialogId}}}""")).Json.GetProperty("matches")[0].GetProperty("id").GetString());

            var type = await s.Call("type", $$"""{"selector":"#f","text":"Ada","window":{{dialogId}}}""");
            Assert.False(type.IsError, type.Json.ToString());
            Assert.Equal("Ada", (await s.Call("query", $$"""{"selector":"#f","window":"{{dialogId}}"}""")).Json.GetProperty("matches")[0].GetProperty("value").GetString());
            var click = await s.Call("click", $$"""{"selector":"#ok","window":{{dialogId}}}""");
            Assert.False(click.IsError, click.Json.ToString());

            var cap = await s.Call("capture", $$"""{"source":"raster","window":{{dialogId}},"path":"{{shot.Replace("\\", "\\\\")}}"}""");
            Assert.False(cap.IsError, cap.Json.ToString());
            Assert.Equal(dialog.Window.Width, cap.Json.GetProperty("width").GetInt32());

            Assert.True((await s.Call("query", """{"selector":"#ok","window":99}""")).IsError);
            Assert.True((await s.Call("query", """{"selector":"#ok","window":"nope"}""")).IsError);
            return 0;
        });
        Assert.True(new FileInfo(shot).Length > 500);

        var menu = host.ShowMenu(host.MainWindow, new Menu(new MenuItem("One", () => picked.Add("one")), new MenuItem("Two", () => picked.Add("two"))), 5, 5);
        host.Step(0);
        var menuId = menu.Window.Window.Id;
        Drive(host, null, async s =>
        {
            Assert.False((await s.Call("press", $$"""{"keys":"ArrowDown","window":{{menuId}}}""")).IsError);
            Assert.False((await s.Call("press", $$"""{"keys":"ArrowDown","window":{{menuId}}}""")).IsError);
            Assert.False((await s.Call("press", $$"""{"keys":"Enter","window":{{menuId}}}""")).IsError);
            return 0;
        });
        host.Step(0);
        Assert.False(menu.IsOpen);
        Assert.Equal(["two"], picked);

        var again = host.ShowMenu(host.MainWindow, new Menu(new MenuItem("One", () => picked.Add("one")), new MenuItem("Two")), 5, 5);
        host.Step(0);
        var againId = again.Window.Window.Id;
        Drive(host, null, async s =>
        {
            var click = await s.Call("click", $$"""{"selector":"#mi0","window":{{againId}}}""");
            Assert.False(click.IsError, click.Json.ToString());
            return 0;
        });
        host.Step(0);
        host.Step(0);
        Assert.False(again.IsOpen);
        Assert.Equal(["two", "one"], picked);
    }

    [Fact]
    public void ClickResultDescribesTheElementBeforeTheClickAndSaysWhatItCaused()
    {
        // The page has no script: focusing the button (what a click does) shows the dialog that then covers it.
        using var host = Start(html: "<style>#dlg{display:none;position:absolute;left:0;top:0;width:300px;height:200px;background:#ccc}#open:focus + #dlg{display:block}</style>"
            + "<button id=open style='position:absolute;left:10px;top:10px;width:80px;height:30px'>Open</button><div id=dlg role=dialog>Hi</div>");
        Drive(host, null, async s =>
        {
            var click = (await s.Call("click", """{"selector":"#open"}""")).Json;
            var element = click.GetProperty("element");
            Assert.True(element.GetProperty("hittable").GetBoolean());
            var effect = click.GetProperty("effect");
            Assert.Equal("dialog", effect.GetProperty("opened")[0].GetString());
            Assert.True(effect.GetProperty("focusMoved").GetBoolean());
            var now = effect.GetProperty("elementNow");
            Assert.False(now.GetProperty("hittable").GetBoolean());
            Assert.Contains("dlg", now.GetProperty("coveredBy").GetString());
            return 0;
        });
    }

    [Fact]
    public void PressTabMovesFocusAndShiftTabBack()
    {
        using var host = Start(html: "<input id=a><input id=b><button id=c>Go</button>");
        Drive(host, null, async s =>
        {
            Assert.Equal("a", (await s.Call("press", """{"keys":"Tab"}""")).Json.GetProperty("focused").GetProperty("id").GetString());
            Assert.Equal("b", (await s.Call("press", """{"keys":"Tab"}""")).Json.GetProperty("focused").GetProperty("id").GetString());
            Assert.Equal("a", (await s.Call("press", """{"keys":"Shift+Tab"}""")).Json.GetProperty("focused").GetProperty("id").GetString());
            return 0;
        });
    }

    [Fact]
    public void TabCyclesFromTheLastControlToTheFirstAndShiftTabTheOtherWay()
    {
        using var host = Start(html: "<input id=a><input id=b><button id=c>Go</button>");
        Drive(host, null, async s =>
        {
            for (var i = 0; i < 4; i++)
            {
                Assert.Equal("abca"[i].ToString(), (await s.Call("press", """{"keys":"Tab"}""")).Json.GetProperty("focused").GetProperty("id").GetString());
            }

            Assert.Equal("c", (await s.Call("press", """{"keys":"Shift+Tab"}""")).Json.GetProperty("focused").GetProperty("id").GetString());
            return 0;
        });
    }

    [Fact]
    public void TabPastTheLastControlLeavesTheWindowWhenWrappingIsOff()
    {
        using var host = Start(html: "<input id=a><button id=c>Go</button>", wrapTab: false);
        Drive(host, null, async s =>
        {
            Assert.Equal("a", (await s.Call("press", """{"keys":"Tab"}""")).Json.GetProperty("focused").GetProperty("id").GetString());
            Assert.Equal("c", (await s.Call("press", """{"keys":"Tab"}""")).Json.GetProperty("focused").GetProperty("id").GetString());
            Assert.True((await s.Call("press", """{"keys":"Tab"}""")).Json.GetProperty("focused").ValueKind is System.Text.Json.JsonValueKind.Null);
            return 0;
        });
    }

    [Fact]
    public void ErrorsNameTheCodeAndWhatWasExpected()
    {
        using var host = Start(html: "<button id=b style='position:absolute;left:10px;top:10px;width:80px;height:30px'>B</button><div style='position:absolute;left:0;top:0;width:200px;height:100px'></div><p id=gone style='display:none'>x</p>");
        Drive(host, null, async s =>
        {
            var none = await s.Call("click", """{"selector":"#nope"}""");
            Assert.True(none.IsError);
            Assert.Equal("no_match", none.Json.GetProperty("error").GetProperty("code").GetString());

            var cover = await s.Call("click", """{"selector":"#b"}""");
            Assert.Equal("obscured", cover.Json.GetProperty("error").GetProperty("code").GetString());

            var hidden = await s.Call("click", """{"selector":"#gone"}""");
            Assert.Equal("not_visible", hidden.Json.GetProperty("error").GetProperty("code").GetString());

            var bad = await s.Call("click", """{"selector":"#b","colour":1}""");
            Assert.Equal("invalid_argument", bad.Json.GetProperty("error").GetProperty("code").GetString());
            Assert.Contains("colour", bad.Json.GetProperty("error").GetProperty("message").GetString());

            var badSel = await s.Call("query", """{"selector":"##"}""");
            Assert.Equal("invalid_argument", badSel.Json.GetProperty("error").GetProperty("code").GetString());

            var badKey = await s.Call("press", """{"keys":"Ctrl+Banana"}""");
            Assert.Equal("invalid_argument", badKey.Json.GetProperty("error").GetProperty("code").GetString());

            var nofocus = await s.Call("type", """{"text":"x"}""");
            Assert.Equal("no_focus", nofocus.Json.GetProperty("error").GetProperty("code").GetString());

            var timeout = await s.Call("wait", """{"selector":"#late","timeoutMs":100}""");
            Assert.Equal("timeout", timeout.Json.GetProperty("error").GetProperty("code").GetString());
            return 0;
        });
    }

    [Fact]
    public void KeepAboveIsReadAndSetOverTheHarnessAndShownInWindows()
    {
        using var host = Start(html: "<button id=main>Main</button>");
        var dialog = host.OpenWindow(new AppWindowOptions("<p>dialog</p>") { Parent = host.MainWindow });
        host.Step(0);
        var dialogId = dialog.Window.Id;
        Drive(host, null, async s =>
        {
            var read = (await s.Call("keep_above")).Json;
            Assert.False(read.GetProperty("keepAbove").GetBoolean());
            Assert.True(read.GetProperty("canKeepAbove").GetBoolean());
            Assert.False(read.GetProperty("pending").GetBoolean());

            var on = await s.Call("keep_above", """{"value":true}""");
            Assert.False(on.IsError, on.Json.ToString());
            Assert.True(on.Json.GetProperty("keepAbove").GetBoolean());
            var listed = (await s.Call("windows")).Json.GetProperty("windows");
            Assert.True(listed[0].GetProperty("keepAbove").GetBoolean());
            Assert.False(listed[1].GetProperty("keepAbove").GetBoolean());

            // 'window' picks another window, and the first is left as it was.
            var other = (await s.Call("keep_above", $$"""{"value":true,"window":{{dialogId}}}""")).Json;
            Assert.True(other.GetProperty("keepAbove").GetBoolean());
            var off = (await s.Call("keep_above", """{"value":false}""")).Json;
            Assert.False(off.GetProperty("keepAbove").GetBoolean());
            Assert.True((await s.Call("keep_above", $$"""{"window":{{dialogId}}}""")).Json.GetProperty("keepAbove").GetBoolean());
            Assert.True((await s.Call("keep_above", """{"value":"yes"}""")).IsError);
            return 0;
        });
        Assert.False(host.MainWindow.KeepAbove);
        Assert.True(dialog.KeepAbove);
    }

    [Fact]
    public void StatusNamesThePresenterAndWhyTheGpuIsNotUsed()
    {
        using var host = Start();
        Drive(host, null, async s =>
        {
            var status = (await s.Call("status")).Json;
            Assert.False(status.GetProperty("gpu").GetBoolean());
            Assert.Equal("none", status.GetProperty("presenter").GetString());
            Assert.Equal("Requested", status.GetProperty("presenterReason").GetString());

            // The cost counters of the accessibility bridge are always there (zero while no assistive technology has asked), so a tool can read them around an edit.
            var ally = status.GetProperty("accessibility");
            Assert.Equal(0, ally.GetProperty("patches").GetInt32());
            Assert.Equal(0, ally.GetProperty("rebuilds").GetInt32());
            Assert.Equal(0, ally.GetProperty("objectsBuilt").GetInt64());
            return 0;
        });
    }

    [Fact]
    public void AToolThatAsksForTheHeadlessBackendGetsNoGpuWhateverTheProgramSays()
    {
        // `oneapp run --headless` sets ONEAPP_BACKEND; a program whose options leave UseGpu on (the default) must still not open a GPU.
        var saved = Environment.GetEnvironmentVariable("ONEAPP_BACKEND");
        Environment.SetEnvironmentVariable("ONEAPP_BACKEND", "headless");
        try
        {
            using var host = AppHost.Create(new AppOptions(HelloApp.LoadHtml())
            {
                Backend = PlatformBackendKind.Auto,
                UseGpu = true,
                Harness = "unix:" + Path.Combine(_dir, "app.sock"),
            });
            Drive(host, null, async s =>
            {
                var status = (await s.Call("status")).Json;
                Assert.False(status.GetProperty("gpu").GetBoolean());
                Assert.Equal("Requested", status.GetProperty("presenterReason").GetString());
                return 0;
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable("ONEAPP_BACKEND", saved);
        }
    }

    [Fact]
    public void WindowsResizeAndAccessibilityTree()
    {
        using var host = Start();
        Drive(host, null, async s =>
        {
            var w = (await s.Call("windows")).Json.GetProperty("windows")[0];
            Assert.Equal(800, w.GetProperty("width").GetInt32());
            Assert.Equal("Hello", w.GetProperty("title").GetString());

            var r = await s.Call("resize", """{"width":640,"height":480}""");
            Assert.Equal(640, r.Json.GetProperty("width").GetInt32());
            Assert.Equal(640, (await s.Call("status")).Json.GetProperty("viewport").GetProperty("width").GetInt32());

            var tree = (await s.Call("a11y")).Json.ToString();
            Assert.Contains("\"role\":\"button\"", tree);
            Assert.Contains("\"name\":\"Count\"", tree);
            Assert.Contains("\"role\":\"textbox\"", tree);
            Assert.Contains("\"name\":\"Your name\"", tree);
            return 0;
        });
    }

    [Fact]
    public void HoverShowsTheHoverStateAndWheelAndCaptureWork()
    {
        using var host = Start();
        Drive(host, null, async s =>
        {
            await s.Call("hover", """{"selector":"#count"}""");
            Assert.True((await s.Call("query", """{"selector":"#count"}""")).Json.GetProperty("matches")[0].GetProperty("hovered").GetBoolean());
            var cap = await s.Call("capture", """{"source":"raster","selector":"#count"}""");
            Assert.True(cap.HasImage);
            Assert.InRange(cap.Json.GetProperty("width").GetInt32(), 30, 200);
            var wheel = await s.Call("wheel", """{"selector":"#count","dy":2}""");
            Assert.False(wheel.IsError);
            var window = await s.Call("capture", """{"source":"window"}""");
            Assert.True(window.IsError);
            Assert.Equal("unavailable", window.Json.GetProperty("error").GetProperty("code").GetString());
            return 0;
        });
    }

    [Fact]
    public void QuitEndsTheApp()
    {
        using var host = Start();
        var closed = Drive(host, null, async s => (await s.Call("quit")).Json.GetProperty("quitting").GetBoolean());
        Assert.True(closed);
        host.Step(0);
        Assert.True(host.IsClosed);
    }

    // A verb whose effect quits the app (a click on a Quit button) still gets its reply: the host is disposed as soon as the loop ends, as Run's caller does.
    [Theory]
    [InlineData("click")]
    [InlineData("close_window")]
    public async Task TheReplyToACallThatQuitsTheAppIsDelivered(string verb)
    {
        for (var i = 0; i < 15; i++)
        {
            AppHost? host = null;
            host = AppHost.Create(new AppOptions(HelloApp.LoadHtml())
            {
                Title = "Hello",
                Width = 800,
                Height = 560,
                Backend = PlatformBackendKind.Headless,
                UseGpu = false,
                Setup = page => page.Events.AddEventListener(OneRender.Interaction.EventTarget.Of(page.FindElement("count")), "click", _ => host!.Quit()),
                Harness = "unix:" + Path.Combine(_dir, "q" + i + ".sock"),
            });
            var task = Task.Run(async () =>
            {
                await using var client = await ConnectAsync(host.HarnessAddress!, null);
                var session = new Session(client);
                return verb == "click" ? await session.Call("click", """{"selector":"#count"}""") : await session.Call("close_window");
            });
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (host.Step(5))
            {
                Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), "the app did not quit");
            }

            host.Dispose();
            var reply = await task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.False(reply.IsError, reply.Json.ToString());
        }
    }

    [Fact]
    public void TcpNeedsTheToken()
    {
        using var host = Start("tcp:0");
        var address = host.HarnessAddress!;
        Assert.StartsWith("tcp:127.0.0.1:", address);
        // The token is in the discovery file next to the listener; a client without it is dropped before MCP starts.
        var info = Directory.GetFiles(OneApp.Harness.HarnessDirectory.Resolve(), Environment.ProcessId + ".json").Single();
        var token = JsonDocument.Parse(File.ReadAllText(info)).RootElement.GetProperty("token").GetString();
        Assert.Equal(48, token!.Length);

        var rejected = Task.Run(async () =>
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            try
            {
                await using var client = await ConnectAsync(address, "wrong-token");
                return false;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return true;
            }
        });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!rejected.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(30))
        {
            host.Step(5);
        }

        Assert.True(Finished(rejected), "a wrong token must not reach MCP");
        Assert.True(Drive(host, token, async s => (await s.Call("status")).Json.GetProperty("pid").GetInt32() > 0));
    }
}
#else
using OnePlatform;

namespace OneApp.Tests;

public sealed class NoHarnessInRelease
{
    [Fact]
    public void ReleaseBuildHasNoListener()
    {
        // The listener type is in the package; a Release app has the switch off, so it never runs and the trimmer removes it.
        Assert.False(OneApp.Harness.HarnessSwitch.IsEnabled);
        var socket = Path.Combine("/tmp", "oneapp-rel-" + Guid.NewGuid().ToString("N")[..8] + ".sock");
        using var host = AppHost.Create(new AppOptions("<p>x</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false, Harness = "unix:" + socket });
        host.Step(0);
        Assert.False(File.Exists(socket));
    }
}
#endif
