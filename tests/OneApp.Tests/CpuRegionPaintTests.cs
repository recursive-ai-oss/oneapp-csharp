using OneApp.Rendering;
using OneRender.Image;
using OneRender.Interaction;

namespace OneApp.Tests;

/// <summary>The CPU presenter redraws only what changed; the kept frame must equal a full repaint after every kind of change.</summary>
public sealed class CpuRegionPaintTests
{
    private sealed class Run : IDisposable
    {
        private readonly PageDrawer _drawer = new(null, []);
        public PageScreen Screen;
        public RgbaImage? Surface;
        public int W = 400, H = 300;
        public int Partial, Full;
        public double Now;

        public Run()
        {
            var rows = string.Concat(Enumerable.Range(0, 60).Select(i => $"<p style='margin:0;padding:6px'>line {i}</p>"));
            var html = "<body style='margin:0;background:#fff;font:14px sans-serif'><input id=f style='display:block;margin:8px;width:200px'>" +
                "<button id=b style='margin:8px'>Hover me</button><div id=s style='height:120px;overflow:auto;margin:8px;border:1px solid #888'>" + rows + "</div></body>";
            Screen = _drawer.CreateScreen(html, null);
            Screen.Prepare(W, H, 1f, 0);
            Sync();
        }

        // What the window does for a frame: the damaged region of the kept frame when the page allows it, else the whole frame.
        public void Sync()
        {
            Screen.Advance(Now);
            if (Screen.TakePaintRegion(out var region) && Surface is { } s && s.Width == W && s.Height == H)
            {
                Partial++;
                if (region.Width > 0)
                {
                    PageDrawer.RasterizeRegion(Screen, s, region, 1f);
                }
            }
            else
            {
                Full++;
                var f = PageDrawer.Rasterize(Screen, W, H, 1f);
                Surface = new RgbaImage(W, H, f.Pixels);
            }
        }

        public void ExpectEqualToFullPaint(string step)
        {
            var full = PageDrawer.Rasterize(Screen, W, H, 1f).Pixels;
            var kept = Surface!.Pixels;
            var bad = 0;
            for (var i = 0; i < full.Length; i++)
            {
                if (full[i] != kept[i])
                {
                    bad++;
                }
            }

            Assert.True(bad == 0, step + ": " + bad + " bytes differ from a full repaint");
        }

        public void Dispose() => _drawer.Dispose();
    }

    [Fact]
    public void KeptFrameEqualsAFullRepaintAfterTypingBlinkHoverScrollAndResize()
    {
        using var r = new Run();
        r.Screen.Pointer(PointerAction.Move, 50, 20, 0);
        r.Sync();
        r.Screen.Pointer(PointerAction.Down, 50, 20, 0);
        r.Screen.Pointer(PointerAction.Up, 50, 20, 0);
        r.Sync();
        r.ExpectEqualToFullPaint("focus");

        r.Screen.Text("hello");
        r.Sync();
        r.ExpectEqualToFullPaint("typing");

        for (var i = 0; i < 4; i++)
        {
            r.Now += 500;
            r.Sync();
            r.ExpectEqualToFullPaint("caret blink " + i);
        }

        r.Screen.Pointer(PointerAction.Move, 30, 56, 0);
        r.Sync();
        r.ExpectEqualToFullPaint("hover in");
        r.Screen.Pointer(PointerAction.Move, 300, 280, 0);
        r.Sync();
        r.ExpectEqualToFullPaint("hover out");

        r.Screen.Wheel(100, 150, 0, 90);
        r.Sync();
        r.ExpectEqualToFullPaint("scroll");

        r.W = 320;
        r.H = 260;
        r.Screen.Prepare(r.W, r.H, 1f, r.Now);
        r.Sync();
        r.ExpectEqualToFullPaint("resize");
        r.Screen.Text(" world");
        r.Sync();
        r.ExpectEqualToFullPaint("typing after resize");

        Assert.True(r.Partial >= 6, "most frames after the first should be partial: partial " + r.Partial + ", full " + r.Full);
    }

    [Fact]
    public void ACaretBlinkRedrawsOnlyTheCaret()
    {
        using var r = new Run();
        r.Screen.Pointer(PointerAction.Down, 50, 20, 0);
        r.Screen.Pointer(PointerAction.Up, 50, 20, 0);
        r.Sync();
        r.Now += 500;
        r.Screen.Advance(r.Now);
        Assert.True(r.Screen.TakePaintRegion(out var region));
        Assert.InRange(region.Width * region.Height, 1, 40 * 40);
    }
}
