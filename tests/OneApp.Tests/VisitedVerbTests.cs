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
}
#endif
