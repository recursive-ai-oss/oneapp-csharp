#if ONEAPP_HARNESS
using System.Globalization;
using System.Text.Json;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>Look and behaviour of kit parts, read from the page the native host lays out.</summary>
[Collection("Harness listeners")]
public sealed class KitPartsTests : IDisposable
{
    private readonly HarnessTests _harness = new();

    public void Dispose() => _harness.Dispose();

    private AppHost Start()
    {
        var host = AppHost.Create(new AppOptions(new KitParts())
        {
            Title = "Kit parts",
            Width = 1280,
            Height = 1600,
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Harness = "unix:" + _harness.SocketPath("parts"),
        });
        host.Step(0);
        return host;
    }

    private static async Task<string> Style(HarnessTests.Session s, string selector, string property)
    {
        var r = await s.Call("computed_style", JsonSerializer.Serialize(new { selector, properties = new[] { property } }));
        Assert.False(r.IsError, selector + ": " + r.Json);
        return r.Json.GetProperty("values").GetProperty(property).GetString()!;
    }

    private static async Task<JsonElement> Match(HarnessTests.Session s, string selector)
    {
        var r = await s.Call("query", JsonSerializer.Serialize(new { selector }));
        Assert.False(r.IsError, selector + ": " + r.Json);
        Assert.Equal(1, r.Json.GetProperty("count").GetInt32());
        return r.Json.GetProperty("matches")[0];
    }

    [Fact]
    public void PartsLookLikeTheRenderedDesign()
    {
        using var host = Start();
        HarnessTests.Drive(host, null, async s =>
        {
            Assert.Equal("12px", await Style(s, "#agroup", "column-gap"));
            Assert.Contains("/ 0.3)", await Style(s, "#att-error", "border-top-color"));
            Assert.Equal("10px", await Style(s, "#att-sm", "column-gap"));
            Assert.Equal("18px", await Style(s, "#att-sm", "border-top-left-radius"));
            Assert.Equal("14px", await Style(s, "#att-xs", "border-top-left-radius"));
            Assert.Equal("14px", await Style(s, "#bc", "font-size"));
            Assert.Equal("10px", await Style(s, "#m-content", "row-gap"));
            Assert.Equal("12px", await Style(s, "#m-header", "padding-left"));
            Assert.Equal("12px", await Style(s, "#m-footer", "padding-left"));
            Assert.Equal("500", await Style(s, "#m-footer", "font-weight"));
            Assert.Equal(28, (await Match(s, "[data-slot=carousel-next]")).GetProperty("bounds").GetProperty("width").GetDouble());
            Assert.Equal("text", await Style(s, "#ig-start", "cursor"));
            Assert.Equal("default", await Style(s, "#ig-button", "cursor"));
            Assert.Equal("6px", await Style(s, "[role=menubar] button", "border-top-left-radius"));
            // As the design's icon: its colour is the muted foreground and it is stroked with that colour. The engine reports the keyword
            // where Chrome reports the colour it stands for.
            Assert.Equal("oklch(0.556 0 0)", await Style(s, "[data-slot=native-select-icon]", "color"));
            Assert.Equal("currentColor", await Style(s, "[data-slot=native-select-icon]", "stroke"), ignoreCase: true);
            Assert.Equal("row", await Style(s, "#field-wide", "flex-direction"));
            Assert.Equal("column", await Style(s, "#field-narrow", "flex-direction"));
            Assert.Equal("0px", await Style(s, "#p1", "margin-top"));
            Assert.Equal("24px", await Style(s, "#p2", "margin-top"));
            var capture = Path.Combine(ZoomPrintTests.Out("kit"), "parts.png");
            Directory.CreateDirectory(Path.GetDirectoryName(capture)!);
            await s.Call("capture", JsonSerializer.Serialize(new { source = "raster", path = capture }));
            return 0;
        });
    }

    [Fact]
    public void AClickOnAnAddonFocusesTheControl()
    {
        using var host = Start();
        HarnessTests.Drive(host, null, async s =>
        {
            async Task ClickRightEdge(string selector)
            {
                var b = (await Match(s, selector)).GetProperty("bounds");
                double x = b.GetProperty("x").GetDouble() + b.GetProperty("width").GetDouble() - 5;
                double y = b.GetProperty("y").GetDouble() + (b.GetProperty("height").GetDouble() / 2);
                var r = await s.Call("click", string.Create(CultureInfo.InvariantCulture, $$"""{"x":{{x}},"y":{{y}}}"""));
                Assert.False(r.IsError, r.Json.ToString());
            }

            await ClickRightEdge("#ig-top");
            Assert.True((await Match(s, "#ig-area")).GetProperty("focused").GetBoolean());
            await ClickRightEdge("#ig-start");
            Assert.True((await Match(s, "#ig-input")).GetProperty("focused").GetBoolean());

            // A button in an addon keeps the focus its own click gives it.
            await s.Call("click", """{"selector":"#ig-button"}""");
            Assert.False((await Match(s, "#ig-input")).GetProperty("focused").GetBoolean());
            return 0;
        });
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData("ArrowDown")]
    public void OpeningANavigationPanelFromTheKeyboardFocusesItsFirstLink(string key)
    {
        using var host = Start();
        HarnessTests.Drive(host, null, async s =>
        {
            await s.Call("focus", """{"selector":"#nav button"}""");
            await s.Call("press", JsonSerializer.Serialize(new { keys = key }));
            await s.Call("wait", """{"ms":100}""");
            Assert.True((await Match(s, "#nav a[href='#editor']")).GetProperty("focused").GetBoolean());
            return 0;
        });
    }

    [Fact]
    public void APanelKeepsItsIdAndTheBannerSaysHowFarTheDownloadIs()
    {
        using var host = Start();
        HarnessTests.Drive(host, null, async s =>
        {
            await Match(s, "#pane-a");
            var handle = await Match(s, "[data-slot=resizable-handle]");
            Assert.Equal("pane-a", handle.GetProperty("attributes").GetProperty("aria-controls").GetString());
            var bar = await Match(s, "#banner [role=progressbar]");
            Assert.Equal("40", bar.GetProperty("attributes").GetProperty("aria-valuenow").GetString());
            return 0;
        });
    }
}
#endif
