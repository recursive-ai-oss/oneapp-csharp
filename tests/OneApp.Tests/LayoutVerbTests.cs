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
            Assert.Equal("Clicked 1", element.GetProperty("text").GetString());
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
