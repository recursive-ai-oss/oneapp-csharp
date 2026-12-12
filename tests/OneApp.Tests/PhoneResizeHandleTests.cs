using OnePlatform;

namespace OneApp.Tests;

/// <summary>
/// A text area that fills a phone's page draws its resize handle in the corner of the page, which is the corner of the safe area unless the page
/// asks to go under the system bars (<c>viewport-fit=cover</c>). The handle is the small mark phone browsers draw, so a check of the screen's own
/// corner finds it only for a page that covers.
/// </summary>
public sealed class PhoneResizeHandleTests
{
    private const string Fill = "<textarea id=t style='position:fixed;left:0;top:0;right:0;bottom:0;width:100%;height:100%;box-sizing:border-box;border:0;padding:0;margin:0;outline:0;background:#fff;resize:both'></textarea>";

    private static AppHost Open(string html, EdgeInsets insets)
    {
        var host = AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
        host.Step(0);
        host.Platform.OverrideAppearance(host.Platform.Appearance with { PrimaryPointer = PointerPrecision.Coarse, AnyPointer = PointerPrecision.Coarse, Hover = false, AnyHover = false });
        host.Platform.Injector.SafeAreaChanged(host.Window.Id, insets);
        host.Step(0);
        host.Step(0);
        return host;
    }

    // The dark pixels in a square of the frame, by their bounding box (null when there are none).
    private static (int X0, int Y0, int X1, int Y1)? Ink(CapturedFrame f, int left, int top, int size)
    {
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        for (var y = top; y < Math.Min(f.Height, top + size); y++)
        {
            for (var x = left; x < Math.Min(f.Width, left + size); x++)
            {
                var i = ((y * f.Width) + x) * 4;
                if (f.Rgba[i] < 150 && f.Rgba[i + 1] < 150 && f.Rgba[i + 2] < 150)
                {
                    x0 = Math.Min(x0, x);
                    y0 = Math.Min(y0, y);
                    x1 = Math.Max(x1, x);
                    y1 = Math.Max(y1, y);
                }
            }
        }

        return x1 < 0 ? null : (x0, y0, x1, y1);
    }

    [Fact]
    public void AnInsetPageDrawsTheHandleAtTheSafeAreasCornerAndNothingAtTheScreensCorner()
    {
        using var host = Open("<body style='margin:0'>" + Fill + "</body>", new EdgeInsets(0, 24, 0, 60));
        var frame = host.CaptureRasterized();
        Assert.Null(Ink(frame, 400 - 48, 300 - 48, 48));
        var ink = Ink(frame, 400 - 48, 300 - 60 - 48, 48);
        Assert.NotNull(ink);
        // A phone-sized mark: about five device pixels across, in the last six pixels above the safe area's bottom edge.
        Assert.InRange(ink.Value.X1 - ink.Value.X0 + 1, 3, 8);
        Assert.InRange(ink.Value.Y1, 300 - 60 - 8, 300 - 60 - 1);
        Assert.InRange(ink.Value.X1, 400 - 8, 400 - 1);
    }

    [Fact]
    public void ACoveringPageDrawsTheHandleAtTheScreensCorner()
    {
        using var host = Open("<head><meta name=viewport content='viewport-fit=cover'></head><body style='margin:0'>" + Fill + "</body>", new EdgeInsets(0, 24, 0, 60));
        var frame = host.CaptureRasterized();
        var ink = Ink(frame, 400 - 48, 300 - 48, 48);
        Assert.NotNull(ink);
        Assert.InRange(ink.Value.Y1, 300 - 8, 300 - 1);
    }

    [Fact]
    public void AFingerOnTheHandleResizesTheBox()
    {
        using var host = Open("<body style='margin:0'><textarea id=t style='display:block;width:150px;height:60px;margin:10px;resize:both'></textarea></body>", new EdgeInsets(0, 0, 0, 0));
        var (x, y, w, h) = host.BoundsOf("t")!.Value;
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        // A finger is not as exact as a pointer: a touch a few pixels inside the corner still takes the handle.
        float sx = x + w - 6, sy = y + h - 6;
        inj.TouchDown(id, 1, sx, sy);
        host.Step(0);
        inj.TouchMove(id, 1, sx + 20, sy + 10);
        host.Step(0);
        inj.TouchMove(id, 1, sx + 40, sy + 20);
        host.Step(0);
        inj.TouchUp(id, 1, sx + 40, sy + 20);
        host.Step(0);
        var (_, _, w2, h2) = host.BoundsOf("t")!.Value;
        Assert.InRange(w2, w + 30, w + 50);
        Assert.InRange(h2, h + 14, h + 26);
    }
}
