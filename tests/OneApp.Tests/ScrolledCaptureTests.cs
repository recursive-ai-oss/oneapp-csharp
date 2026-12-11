#if ONEAPP_HARNESS
using OneUI.Components;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>A scroll that brings something into view is a real scroll: the window and a raster capture show the scrolled page, as they do after a wheel step.</summary>
[Collection("Harness listeners")]
public sealed class ScrolledCaptureTests : IDisposable
{
    private readonly string _dir = Path.Combine(OneApp.Harness.HarnessDirectory.Resolve(), "s" + Guid.NewGuid().ToString("N")[..8]);

    public ScrolledCaptureTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    // Counts opaque red pixels: the far button is the only red thing on the page.
    private static int Red(CapturedFrame f)
    {
        var px = f.Rgba;
        var n = 0;
        for (var i = 0; i + 3 < px.Length; i += 4)
        {
            if (px[i] > 200 && px[i + 1] < 40 && px[i + 2] < 40)
            {
                n++;
            }
        }

        return n;
    }

    [Fact]
    public void AHarnessClickThatScrollsTheTargetIntoViewIsDrawnAndCaptured()
    {
        using var host = AppHost.Create(new AppOptions("<body style='margin:0'><div style='height:1500px'>top</div><button id='far' style='display:block;width:120px;height:40px;background:#f00;border:0'>far</button><div style='height:800px'></div></body>")
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 300,
            Height = 300,
            Harness = "unix:" + Path.Combine(_dir, "app.sock"),
        });
        host.Step(0);
        Assert.Equal(0, Red(host.CaptureRasterized()));
        HarnessTests.Drive(host, null, async s =>
        {
            Assert.False((await s.Call("click", """{"selector":"#far"}""")).IsError);
            return 0;
        });
        host.Step(0);
        Assert.True(Red(host.CaptureRasterized()) > 1000, "the capture still shows the page at the top");
    }

    [Fact]
    public void AScrollIntoViewFromAComponentIsDrawnAndCaptured()
    {
        var s = new Scrolly();
        using var host = AppHost.Create(new AppOptions(s) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 400 });
        host.Step(0);
        var before = host.CaptureRasterized().Rgba.ToArray();
        s.Row10.ScrollIntoView(ScrollAlignment.Start);
        host.Step(0);
        Assert.NotEqual(before, host.CaptureRasterized().Rgba.ToArray());
    }
}
#endif
