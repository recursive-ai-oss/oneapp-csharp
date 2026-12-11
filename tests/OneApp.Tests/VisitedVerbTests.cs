#if ONEAPP_HARNESS
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The harness reads styles the way a page does: a followed link shows its :visited colour on screen but answers as if it were not visited.</summary>
public sealed class VisitedVerbTests
{
    [Fact]
    public void ComputedStyleOfAVisitedLinkAnswersAsIfItWereNotVisited()
    {
        using var host = AppHost.Create(new AppOptions("""
            <body style="margin:0"><style>a{color:rgb(0,0,255)} a:visited{color:rgb(0,128,0)}</style>
            <a id="one" style="display:block;width:60px" href="https://example.com/one">one</a></body>
            """)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 200,
            Height = 100,
            TrackVisitedLinks = true,
            Harness = "unix:auto",
        });
        host.VisitedLinks.Add("https://example.com/one");
        host.Step(0);
        HarnessTests.Drive(host, null, async s =>
        {
            var r = (await s.Call("computed_style", """{"selector":"#one","properties":["color","width"]}""")).Json;
            Assert.Equal("rgb(0, 0, 255)", r.GetProperty("values").GetProperty("color").GetString());
            Assert.EndsWith("px", r.GetProperty("values").GetProperty("width").GetString());
            return 0;
        });
    }

    [Fact]
    public void ALinkOnAParagraphsSecondLineIsClickedWhereItIs()
    {
        // The link starts on the second line, so its bounding box also covers the first line's right end, where the paragraph (not the link) is under
        // the box's middle. A person aims at the text of the link.
        using var host = AppHost.Create(new AppOptions("""
            <body style="margin:0"><p id="p" style="width:140px;margin:0;font:16px sans-serif">aaaaaaaaaaaaaa <a id="l" href="#x">bb cccc</a></p><div id="x">x</div></body>
            """)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 300,
            Height = 200,
            Harness = "unix:auto",
        });
        host.Step(0);
        HarnessTests.Drive(host, null, async s =>
        {
            var click = await s.Call("click", """{"selector":"#l"}""");
            Assert.False(click.IsError, click.Json.ToString());
            return 0;
        });
    }

    [Fact]
    public void TwoHostsInOneProcessListenOnTheirOwnSockets()
    {
        // Both ask for the automatic address; the second used to take over the first's file, so a client of the first reached the second app, and closing
        // either removed the file the other listened on.
        AppHost Make(string text) => AppHost.Create(new AppOptions($"<body style='margin:0'><p id=t>{text}</p></body>")
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 200,
            Height = 100,
            Harness = "unix:auto",
        });
        using var first = Make("first");
        using var second = Make("second");
        Assert.NotEqual(first.HarnessAddress, second.HarnessAddress);
        foreach (var (host, text) in new[] { (first, "first"), (second, "second") })
        {
            host.Step(0);
            Assert.Equal(text, HarnessTests.Drive(host, null, async s => (await s.Call("page_text", """{"selector":"#t"}""")).Json.GetProperty("text").GetString()));
        }

        var address = first.HarnessAddress!;
        first.Dispose();
        Assert.True(File.Exists(second.HarnessAddress!["unix:".Length..]), "closing one host leaves the other's socket");
        Assert.NotNull(address);
    }
}
#endif
