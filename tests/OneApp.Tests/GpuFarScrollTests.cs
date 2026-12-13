using OneApp.Rendering;
using RecursiveAI.OneGpu;

namespace OneApp.Tests;

/// <summary>
/// A box far down a long page is drawn by the GPU presenter exactly as the same box near the top: the shader gets each primitive's
/// coordinates relative to its own origin, so a document offset of hundreds of thousands of pixels costs no precision.
/// </summary>
public sealed class GpuFarScrollTests
{
    // Boxes, a border, a rounded box and a line of text, all placed `y` pixels down inside a scroller that is scrolled to `y`.
    private static string Page(int y) =>
        "<body style='margin:0;background:#fff;font:14px sans-serif'><div id='s' style='position:absolute;left:0;top:0;width:300px;height:120px;overflow:auto;scrollbar-width:none'>"
        + $"<div style='position:relative;height:{y + 120}px'>"
        + $"<div style='position:absolute;left:200px;top:{y + 20}px;width:50px;height:50px;background:#f00'></div>"
        + $"<div style='position:absolute;left:20px;top:{y + 20}px;width:98px;height:58px;border:1px solid #000;background:#fff'></div>"
        + $"<div style='position:absolute;left:20px;top:{y + 90}px;width:60px;height:20px;background:#00f;border-radius:10px'></div>"
        + $"<div style='position:absolute;left:100px;top:{y + 90}px;width:150px;height:20px;background:linear-gradient(90deg,#f80,#08f)'></div>"
        + $"<div style='position:absolute;left:30px;top:{y + 36}px'>edge</div>"
        + "</div></div></body>";

    // The scroller has a fixed size and is scrolled once the page has been laid out, as a wheel or a key would.
    private static CapturedFrame Gpu(string html, int y, int w, int h, float scale)
    {
        using var device = GpuDevices.Create("far scroll");
        using var drawer = new PageDrawer(device, []);
        var screen = drawer.CreateScreen(html, null);
        screen.Prepare(w, h, scale, 0);
        var scroller = screen.Interactive!.Page.Document.GetElementById("s");
        screen.Interactive.ScrollElementTo(scroller, 0, y);
        Assert.Equal(y, screen.Interactive.Layout.ScrollTop(scroller), 0.5);
        screen.NoteScrolled();
        screen.Sync();
        Assert.Equal(y, screen.Interactive.Layout.ScrollTop(scroller), 0.5);
        return drawer.CaptureGpu(screen, w, h, scale);
    }

    [Theory]
    [InlineData(400_000, 1f)]
    [InlineData(4_000_000, 1f)]
    [InlineData(400_000, 1.5f)]
    public void BoxesFarDownThePageAreDrawnAsAtTheTop(int y, float scale)
    {
        var w = (int)(300 * scale);
        var h = (int)(120 * scale);
        CapturedFrame top, far;
        try
        {
            top = Gpu(Page(0), 0, w, h, scale);
            far = Gpu(Page(y), y, w, h, scale);
        }
        catch (GpuException ex)
        {
            Assert.Skip("no GPU device here: " + ex.Message);
            return;
        }

        var dir = Path.Combine(Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") ?? Path.GetTempPath(), $"far-{y}-{scale}");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "top.png"), top.ToPng());
        File.WriteAllBytes(Path.Combine(dir, "far.png"), far.ToPng());
        var d = CapturedFrame.Compare(far, top, 0);
        Console.WriteLine($"gpu at {y} vs gpu at 0 (scale {scale}): max={d.Max} share>0={d.ShareAbove:P4}");
        Assert.Equal(0, d.Max);
    }
}
