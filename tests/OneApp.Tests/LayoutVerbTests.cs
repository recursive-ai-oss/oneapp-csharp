#if ONEAPP_HARNESS
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The verbs for finding a layout bug from outside the app, and the click result that names what was clicked.</summary>
[Collection("Harness listeners")]
public sealed class LayoutVerbTests : IDisposable
{
    private const string Page = """
        <body style="margin:0;font:14px sans-serif">
        <div id="box" style="width:100px;height:40px;padding:4px;border:2px solid #000;margin:6px"><div id="wide" style="width:300px;height:10px;background:#c00"></div></div>
        <div id="a" style="height:50px;background:#eee"></div><div id="b" style="height:50px;margin-top:-20px;background:#ddd"></div>
        <div id="out" style="margin-left:-30px;width:50px;height:20px;background:#00c"></div>
        <div id="scroller" style="width:100px;height:40px;overflow:auto"><div style="width:300px;height:10px"></div></div>
        </body>
        """;

    private readonly HarnessTests _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public void LayoutCheckFindsASpillingBoxOverlappingSiblingsAndABoxOutsideTheWindow()
    {
        using var host = _harness.Start(html: Page);
        HarnessTests.Drive(host, null, async s =>
        {
            var check = await s.Call("layout_check");
            Assert.False(check.IsError, check.Json.ToString());
            var findings = check.Json.GetProperty("findings").EnumerateArray().ToList();
            string Kinds(string kind) => string.Join(',', findings.Where(f => f.GetProperty("kind").GetString() == kind).Select(f => f.GetProperty("element").GetString()));

            Assert.Equal("div#box", Kinds("overflow"));
            Assert.Equal("div#a", Kinds("overlap"));
            Assert.Equal("div#b", findings.First(f => f.GetProperty("kind").GetString() == "overlap").GetProperty("other").GetString()![..5]);
            Assert.Equal("div#out", Kinds("outside"));
            Assert.Contains("left by 30", findings.First(f => f.GetProperty("kind").GetString() == "outside").GetProperty("detail").GetString());

            // The scrolling box has a scrollbar for its overflow; it is listed only when asked.
            var withScrolling = (await s.Call("layout_check", """{"includeScrolling":true}""")).Json.GetProperty("findings").EnumerateArray();
            Assert.Contains(withScrolling, f => f.GetProperty("element").GetString() == "div#scroller");

            var scoped = (await s.Call("layout_check", """{"selector":"#a"}""")).Json;
            Assert.Equal(0, scoped.GetProperty("count").GetInt32());
            return 0;
        });
    }

    // What looks like overflow in the engine's scroll size but is not one in a browser: a footer pulled into the padding by a negative margin, a table
    // cell whose content is vertically centred, a screen-reader-only box, a rule with a label hanging off it, a positioned badge.
    private const string Quiet = """
        <body style="margin:0;font:14px/20px sans-serif">
        <div id="card" style="box-sizing:border-box;display:flex;flex-direction:column;gap:16px;padding:16px 0;width:300px;overflow:hidden"><div style="height:60px">c</div><div style="box-sizing:border-box;margin-bottom:-16px;padding:16px;height:50px">f</div></div>
        <table style="border-collapse:separate;border-spacing:0"><tr><th id="th" style="box-sizing:border-box;height:40px;padding:0 8px;vertical-align:middle">Name<span id="sr" style="position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0 0 0 0)">sort by name column</span></th></tr></table>
        <div id="plot" style="position:relative;height:60px"><div id="tick" style="position:absolute;left:0;right:0;top:60px;height:0;border-top:1px dashed #999"><span style="position:absolute;top:-9px;left:0;line-height:18px">0</span></div></div>
        <div id="host" style="position:relative;width:100px;height:30px"><span id="badge" style="position:absolute;right:-8px;top:-8px;width:16px;height:16px"></span></div>
        </body>
        """;

    [Fact]
    public void LayoutCheckDoesNotReportWhatABrowserWouldNotCallOverflow()
    {
        using var host = _harness.Start(html: Quiet);
        HarnessTests.Drive(host, null, async s =>
        {
            var check = (await s.Call("layout_check")).Json;
            Assert.True(check.GetProperty("count").GetInt32() == 0, check.GetProperty("findings").ToString());
            return 0;
        });
    }

    // Inline siblings that wrap: the first span's bounding box spans two lines and so covers the place where the second one sits on the
    // last line, though no line fragment of one touches a fragment of the other (CSS 2.1 section 9.4.2).
    private const string Wrapping = """
        <body style="margin:0;font:14px/20px sans-serif">
        <ul id="activity" style="margin:0;padding:0;list-style:none;width:110px"><li id="row"><span id="who" class="who">Alexandria Montgomery-Smith</span> <span id="svc" class="svc">api</span></li></ul>
        </body>
        """;

    [Fact]
    public void LayoutCheckComparesTheLinesOfWrappingInlineSiblingsNotTheirBoundingBoxes()
    {
        using var host = _harness.Start(html: Wrapping);
        HarnessTests.Drive(host, null, async s =>
        {
            var who = (await s.Call("layout", """{"selector":"#who"}""")).Json.GetProperty("matches")[0].GetProperty("borderBox");
            Assert.True(who.GetProperty("height").GetDouble() > 30, "the first span should wrap onto two lines: " + who);
            var check = (await s.Call("layout_check")).Json;
            Assert.True(check.GetProperty("count").GetInt32() == 0, check.GetProperty("findings").ToString());
            return 0;
        });
    }

    private const string Pointed = """
        <body style="margin:0;font:14px sans-serif"><button id="go" style="position:absolute;left:20px;top:30px;width:90px;height:30px">Go now</button></body>
        """;

    [Theory]
    [InlineData("click", """{"selector":"#go"}""")]
    [InlineData("click", """{"x":60,"y":45}""")]
    [InlineData("tap", """{"x":60,"y":45}""")]
    [InlineData("hover", """{"x":60,"y":45}""")]
    [InlineData("double_click", """{"x":60,"y":45}""")]
    public void AClickOrTapReplyDescribesTheElementItHitWhetherGivenBySelectorOrPoint(string verb, string args)
    {
        using var host = _harness.Start(html: Pointed);
        HarnessTests.Drive(host, null, async s =>
        {
            var reply = await s.Call(verb, args);
            Assert.False(reply.IsError, reply.Json.ToString());
            var element = reply.Json.GetProperty("element");
            Assert.Equal("button", element.GetProperty("tag").GetString());
            Assert.Equal("Go now", element.GetProperty("text").GetString());
            Assert.Equal(90, element.GetProperty("bounds").GetProperty("width").GetDouble());
            Assert.Equal(20, element.GetProperty("bounds").GetProperty("x").GetDouble());
            return 0;
        });
    }

    [Fact]
    public void LayoutGivesTheBoxesTheInsetsAndTheOverflowOfAnElement()
    {
        using var host = _harness.Start(html: Page);
        HarnessTests.Drive(host, null, async s =>
        {
            var box = (await s.Call("layout", """{"selector":"#box"}""")).Json.GetProperty("matches")[0];
            var border = box.GetProperty("borderBox");
            Assert.Equal(6, border.GetProperty("x").GetDouble());
            Assert.Equal(112, border.GetProperty("width").GetDouble());
            Assert.Equal(52, border.GetProperty("height").GetDouble());
            Assert.Equal(2, box.GetProperty("border").GetProperty("left").GetDouble());
            Assert.Equal(4, box.GetProperty("padding").GetProperty("top").GetDouble());
            Assert.Equal(6, box.GetProperty("margin").GetProperty("right").GetDouble());
            var content = box.GetProperty("contentBox");
            Assert.Equal(12, content.GetProperty("x").GetDouble());
            Assert.Equal(100, content.GetProperty("width").GetDouble());
            Assert.Equal(40, content.GetProperty("height").GetDouble());
            var scroll = box.GetProperty("scroll");
            Assert.True(scroll.GetProperty("overflowsX").GetBoolean());
            Assert.False(scroll.GetProperty("overflowsY").GetBoolean());
            Assert.True(scroll.GetProperty("width").GetInt32() > scroll.GetProperty("clientWidth").GetInt32());
            Assert.Equal("visible", box.GetProperty("overflow-x").GetString());

            var style = (await s.Call("computed_style", """{"selector":"#box","properties":["width","padding-top","display","nonsense"]}""")).Json.GetProperty("values");
            Assert.Equal("100px", style.GetProperty("width").GetString());
            Assert.Equal("4px", style.GetProperty("padding-top").GetString());
            Assert.Equal("block", style.GetProperty("display").GetString());
            Assert.Equal(System.Text.Json.JsonValueKind.Null, style.GetProperty("nonsense").ValueKind);

            Assert.True((await s.Call("layout", """{"selector":"#nothing"}""")).IsError);
            Assert.True((await s.Call("computed_style", """{"selector":"#box"}""")).IsError);
            return 0;
        });
    }

    // A dialog taller than the space above a soft keyboard scrolls; a tap on a button inside it must scroll the button into view first,
    // as a person would, instead of reporting that it is covered.
    [Fact]
    public void ATapOnAButtonInsideAScrollingFixedBoxScrollsItIntoViewFirst()
    {
        const string html = """
            <body style="margin:0"><div id="dlg" style="position:fixed;top:10px;left:10px;width:200px;height:100px;overflow-y:auto">
            <div style="height:300px"></div><button id="cancel" onclick="">Cancel</button><div style="height:40px"></div></div></body>
            """;
        using var host = _harness.Start(html: html);
        HarnessTests.Drive(host, null, async s =>
        {
            var tap = await s.Call("tap", """{"selector":"#cancel"}""");
            Assert.False(tap.IsError, tap.Json.ToString());
            Assert.True(tap.Json.GetProperty("element").GetProperty("hittable").GetBoolean());
            var click = await s.Call("click", """{"selector":"#cancel"}""");
            Assert.False(click.IsError, click.Json.ToString());
            return 0;
        });
    }

    [Fact]
    public void AClickNamesTheElementItHitAndALayoutNamesTheTemplateLineOfAComponentElement()
    {
        var probe = new Probe();
        using var host = AppHost.Create(new AppOptions(probe)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 400,
            Height = 300,
            Harness = "unix:" + _harness.SocketPath("lv"),
        });
        host.Step(0);
        HarnessTests.Drive(host, null, async s =>
        {
            var click = await s.Call("click", """{"selector":"#inc"}""");
            Assert.False(click.IsError, click.Json.ToString());
            var element = click.Json.GetProperty("element");
            Assert.True(element.GetProperty("hittable").GetBoolean());
            Assert.Equal("Clicked 1", click.Json.GetProperty("effect").GetProperty("elementNow").GetProperty("text").GetString());
            Assert.True(element.GetProperty("bounds").GetProperty("width").GetDouble() > 0);

            var layout = (await s.Call("layout", """{"selector":"#inc"}""")).Json.GetProperty("matches")[0];
            var source = layout.GetProperty("source");
            Assert.Equal("Probe", source.GetProperty("component").GetString());
            Assert.EndsWith("Probe.html", source.GetProperty("file").GetString());
            Assert.Equal(4, source.GetProperty("line").GetInt32());
            Assert.False(source.GetProperty("approximate").GetBoolean());
            Assert.True(source.GetProperty("column").GetInt32() > 0);
            return 0;
        });
        Assert.Equal(1, probe.Count);
    }

    [Fact]
    public void TheMcpServerReportsTheVersionOfTheAssembly()
    {
        using var host = _harness.Start();
        var version = HarnessTests.Drive(host, null, s => Task.FromResult(s.Client.ServerInfo.Version));
        Assert.NotEqual("0.1.0", version);
        Assert.Equal(typeof(AppHost).Assembly.GetName().Version!.ToString(3), version);
    }
}
#endif
