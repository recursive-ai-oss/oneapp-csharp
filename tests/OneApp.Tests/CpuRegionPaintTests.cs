using OneApp.Rendering;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The CPU presenter redraws only what changed; the kept frame must equal a full repaint after every kind of change.</summary>
public sealed class CpuRegionPaintTests
{
    private sealed class Run : IDisposable
    {
        private readonly PageDrawer _drawer = new(null, []);
        public PageScreen Screen;
        public RgbaImage? Surface;
        public byte[]? Bgra;
        public readonly List<RectI> Regions = [];
        public int MostRegions;
        public int W = 400, H = 300;
        public int Partial, Full, Moved;
        public float Scale = 1f;
        public double Now;

        public Run(string? page = null, int width = 400, int height = 300, float scale = 1f)
        {
            Scale = scale;
            W = width;
            H = height;
            var rows = string.Concat(Enumerable.Range(0, 60).Select(i => $"<p style='margin:0;padding:6px'>line {i}</p>"));
            var html = "<body style='margin:0;background:#fff;font:14px sans-serif'><input id=f style='display:block;margin:8px;width:200px'>" +
                "<button id=b style='margin:8px'>Hover me</button><div id=s style='height:120px;overflow:auto;margin:8px;border:1px solid #888'>" + rows + "</div></body>";
            Screen = _drawer.CreateScreen(page ?? html, null);
            Screen.Prepare(W, H, Scale, 0);
            Sync();
        }

        // What the window does for a frame: the damaged regions of the kept frame when the page allows it, else the whole frame.
        public void Sync()
        {
            Screen.Advance(Now);
            if (Screen.TakePaintRegions(Regions, out var copy) && Surface is { } s && s.Width == W && s.Height == H && Bgra is not null)
            {
                Partial++;
                MostRegions = Math.Max(MostRegions, Regions.Count);
                Span<PixelRect> dirty = stackalloc PixelRect[17];
                if (!copy.IsEmpty)
                {
                    Moved++;
                }

                PageDrawer.PaintRegions(Screen, s, Bgra, Regions, copy, Scale, dirty);
            }
            else
            {
                Full++;
                var f = PageDrawer.Rasterize(Screen, W, H, Scale);
                Surface = new RgbaImage(W, H, f.Pixels);
                Bgra = new byte[f.Pixels.Length];
                PageDrawer.ToWindowPixels(f.Pixels, Bgra, W, H, new RectI(0, 0, W, H), transparent: false);
            }
        }

        public void ExpectEqualToFullPaint(string step)
        {
            var full = PageDrawer.Rasterize(Screen, W, H, Scale).Pixels;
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

            // The copy the window shows is the same picture in its own byte order.
            var expected = new byte[full.Length];
            PageDrawer.ToWindowPixels(full, expected, W, H, new RectI(0, 0, W, H), transparent: false);
            Assert.True(expected.AsSpan().SequenceEqual(Bgra), step + ": the window's copy differs from a full repaint");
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
        r.Screen.Prepare(r.W, r.H, r.Scale, r.Now);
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
        Assert.True(r.Screen.TakePaintRegions(r.Regions));
        var region = Assert.Single(r.Regions);
        Assert.InRange(region.Width * region.Height, 1, 40 * 40);
    }

    [Fact]
    public void TwoFarApartHoversAreDrawnAsTwoSmallAreasAndStillEqualAFullRepaint()
    {
        // Two buttons far apart in a big window: moving the pointer between them damages two small areas, not the whole stretch between.
        const string page = "<body style='margin:0;background:#fff;font:14px sans-serif'><button id=a style='display:block;margin:10px;width:300px;height:30px'>Top</button>" +
            "<button id=b style='display:block;margin:600px 10px 10px;width:300px;height:30px'>Bottom</button></body>";
        using var r = new Run(page, 900, 700);
        r.Screen.Pointer(PointerAction.Move, 100, 25, 0);
        r.Sync();
        r.ExpectEqualToFullPaint("hover on the top button");
        r.Screen.Pointer(PointerAction.Move, 100, 640, 0);
        r.Sync();
        r.ExpectEqualToFullPaint("hover on the bottom button");
        Assert.Equal(2, r.Regions.Count);
        for (var i = 0; i < 6; i++)
        {
            r.Screen.Pointer(PointerAction.Move, 100, i % 2 == 0 ? 25 : 640, 0);
            r.Sync();
            r.ExpectEqualToFullPaint("jump " + i);
        }

        Assert.True(r.MostRegions >= 2, "most regions in one frame: " + r.MostRegions);
    }

    [Fact]
    public void ScrollingTheContainerAndTheWindowKeepsTheFrameEqualToAFullRepaint()
    {
        using var r = new Run();
        for (var i = 0; i < 12; i++)
        {
            r.Screen.Wheel(100, 150, 0, i % 4 < 2 ? 40 : -25);
            r.Sync();
            r.ExpectEqualToFullPaint("wheel " + i);
        }

        r.Screen.Pointer(PointerAction.Move, 100, 150, 0);
        r.Screen.Wheel(100, 150, 0, 60);
        r.Sync();
        r.ExpectEqualToFullPaint("wheel with the pointer over the rows");
    }

    [Fact]
    public void NearbyAreasJoinAndDistantOnesStayApart()
    {
        var regions = new List<RectI> { new(10, 10, 20, 20), new(40, 12, 20, 20), new(400, 400, 30, 20) };
        PageScreen.MergeRegions(regions);
        Assert.Equal(2, regions.Count);
        Assert.Contains(new RectI(10, 10, 50, 22), regions);
        Assert.Contains(new RectI(400, 400, 30, 20), regions);

        var overlapping = new List<RectI> { new(0, 0, 400, 400), new(300, 300, 400, 400) };
        PageScreen.MergeRegions(overlapping);
        Assert.Equal(new RectI(0, 0, 700, 700), Assert.Single(overlapping));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(37)]
    public void TheWindowOrderCopyMatchesAByteByByteConversionAtAnyWidth(int width)
    {
        var rnd = new Random(width);
        var rgba = new byte[width * 5 * 4];
        rnd.NextBytes(rgba);
        var bgra = new byte[rgba.Length];
        PageDrawer.ToWindowPixels(rgba, bgra, width, 5, new RectI(0, 0, width, 5), transparent: false);
        for (var i = 0; i < rgba.Length; i += 4)
        {
            Assert.Equal((rgba[i + 2], rgba[i + 1], rgba[i], (byte)255), (bgra[i], bgra[i + 1], bgra[i + 2], bgra[i + 3]));
        }

        // An inner area leaves the rest alone.
        var partial = new byte[rgba.Length];
        PageDrawer.ToWindowPixels(rgba, partial, width, 5, new RectI(1, 1, Math.Max(0, width - 2), 3), transparent: false);
        Assert.Equal(0, partial[0]);
    }

    private const string NestedPage = "<body style='margin:0;background:#fff;font:14px sans-serif'><div id=s style='height:200px;overflow:auto;margin:10px;border:1px solid #888;border-radius:6px'>" +
        "<div style='height:30px;background:#eef'>header</div>" +
        "<div id=n style='height:90px;overflow:auto;margin:4px;border:1px solid #aaa'>%INNER%</div>%ROWS%</div></body>";

    private static string Nested()
    {
        var inner = string.Concat(Enumerable.Range(0, 40).Select(i => $"<p style='margin:0;padding:3px;background:{(i % 2 == 0 ? "#fff" : "#f4f4f4")}'>inner {i}</p>"));
        var rows = string.Concat(Enumerable.Range(0, 80).Select(i => $"<p style='margin:0;padding:6px'>outer row {i}</p>"));
        return NestedPage.Replace("%INNER%", inner).Replace("%ROWS%", rows);
    }

    // The shape of the kit's virtual list: a bordered, rounded box around a scroller whose rows follow one another in the flow after a spacer gap, with a
    // tint under the pointer. A wheel step moves the pixels and redraws only the rows whose tint changed.
    [Fact]
    public void AScrollOverRowsWithAHoverTintIsACopyAndTheFrameStaysEqualToAFullRepaint()
    {
        var rows = string.Concat(Enumerable.Range(0, 120).Select(i => $"<div class=r style='height:40px;box-sizing:border-box;border-bottom:1px solid #ddd;{(i == 0 ? "margin-top:400px" : "")}'>row {i}</div>"));
        var html = "<body style='margin:0;background:#fff;font:14px sans-serif'><style>.r:hover{background:#eee}</style>" +
            "<div style='display:flex;flex-direction:column;height:250px;margin:8px;border:1px solid #888;border-radius:6px;overflow:hidden'>" +
            "<div style='flex:1;min-height:0;overflow:auto'><div style='display:flow-root;height:8000px'>" + rows + "</div></div></div></body>";
        using var r = new Run(html, 400, 300);
        r.Screen.Pointer(PointerAction.Move, 100, 100, 0);
        r.Sync();
        for (var i = 0; i < 10; i++)
        {
            r.Screen.Wheel(100, 100, 0, i < 6 ? 30 : -30);
            // The pointer has not moved but the row under it has: the tint follows, as a window's hover refresh does.
            r.Screen.Pointer(PointerAction.Move, 100, 100 + (i % 2), 0);
            r.Sync();
            r.ExpectEqualToFullPaint("hover wheel " + i);
        }

        Assert.True(r.Moved >= 8, "scrolls should leave a copy: moved " + r.Moved + ", partial " + r.Partial + ", full " + r.Full);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void AScrollIsACopyAndTheFrameStaysEqualToAFullRepaint(float scale)
    {
        using var r = new Run(Nested(), 400, 300, scale);
        for (var i = 0; i < 12; i++)
        {
            // Wheel steps in the outer scroller, then in the nested one, then back up.
            r.Screen.Wheel(60, 150 + (i % 3), 0, i < 8 ? 36 : -54);
            r.Sync();
            r.ExpectEqualToFullPaint("outer wheel " + i);
        }

        for (var i = 0; i < 6; i++)
        {
            r.Screen.Wheel(60, 60, 0, 28);
            r.Sync();
            r.ExpectEqualToFullPaint("nested wheel " + i);
        }

        Assert.True(r.Moved >= 6, "scrolls should leave a copy: moved " + r.Moved + ", partial " + r.Partial + ", full " + r.Full);
    }

    [Fact]
    public void KeyboardScrollsAreCopiesToo()
    {
        using var r = new Run();
        r.Screen.Pointer(PointerAction.Move, 100, 150, 0);
        r.Sync();
        for (var i = 0; i < 4; i++)
        {
            r.Screen.Wheel(100, 150, 0, 40);
            r.Sync();
        }

        r.ExpectEqualToFullPaint("after wheel");
        var moved = r.Moved;
        r.Screen.Key("PageDown", "PageDown", true, OneRender.Interaction.KeyModifiers.None);
        r.Screen.Key("PageDown", "PageDown", false, OneRender.Interaction.KeyModifiers.None);
        r.Sync();
        r.ExpectEqualToFullPaint("page down");
        r.Screen.Key("ArrowUp", "ArrowUp", true, OneRender.Interaction.KeyModifiers.None);
        r.Screen.Key("ArrowUp", "ArrowUp", false, OneRender.Interaction.KeyModifiers.None);
        r.Sync();
        r.ExpectEqualToFullPaint("arrow up");
        Assert.True(r.Moved > 0 && r.Moved >= moved, "moved " + r.Moved);
    }

    // A positioned box and a sticky header inside a scroller of 20 000 rows, with a hover tint, scrolled and hovered in the same frame: the hover
    // rectangles come after the move and are drawn over the copied pixels.
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void AScrollAndAHoverInOneFrameOverAPositionedBoxStayEqualToAFullRepaint(float scale) => ScrollAndHoverOverPositioned(scale, sticky: false);

    // A sticky header does not move with the content, so the engine leaves no move; the frame must still equal a full repaint.
    [Fact]
    public void AScrollAndAHoverOverAStickyHeaderStayEqualToAFullRepaint() => ScrollAndHoverOverPositioned(1f, sticky: true);

    private static void ScrollAndHoverOverPositioned(float scale, bool sticky)
    {
        var rows = string.Concat(Enumerable.Range(0, 20_000).Select(i => $"<p class=r style='margin:0;padding:4px'>row {i} lorem ipsum</p>"));
        var html = "<body style='margin:0;background:#fff;font:14px sans-serif'><style>.r:hover{background:#dfe8ff}.box{position:absolute;left:180px;top:60px;width:90px;height:40px;background:#fc0;border-radius:6px}" +
            ".head{position:sticky;top:0;background:#eee;padding:4px}</style>" +
            "<div style='position:relative;height:260px;margin:8px;border:1px solid #888;overflow:auto'>" + (sticky ? "<div class=head>sticky</div>" : "") + "<div class=box>box</div>" + rows + "</div></body>";
        using var r = new Run(html, 400, 300, scale);
        r.Screen.Pointer(PointerAction.Move, 60, 100, 0);
        r.Sync();
        for (var i = 0; i < 14; i++)
        {
            r.Screen.Wheel(60, 100, 0, i < 9 ? 36 : -30);
            r.Screen.Pointer(PointerAction.Move, 60 + (i % 3), 100 + (i * 9 % 120), 0);
            r.Sync();
            r.ExpectEqualToFullPaint("scroll and hover " + i);
        }

        Assert.True(sticky || r.Moved >= 8, "scrolls should leave a copy: moved " + r.Moved + ", partial " + r.Partial + ", full " + r.Full);
    }

    // Scrolling the document itself, then hovering in the same frame.
    [Fact]
    public void ADocumentScrollAndAHoverInOneFrameStayEqualToAFullRepaint()
    {
        var rows = string.Concat(Enumerable.Range(0, 400).Select(i => $"<p class=r style='margin:0;padding:4px'>row {i} lorem ipsum</p>"));
        var html = "<body style='margin:0;background:#fff;font:14px sans-serif'><style>.r:hover{background:#dfe8ff}</style>" + rows + "</body>";
        using var r = new Run(html, 400, 300);
        r.Screen.Pointer(PointerAction.Move, 60, 100, 0);
        r.Sync();
        for (var i = 0; i < 10; i++)
        {
            r.Screen.Wheel(60, 100, 0, i < 6 ? 37 : -29);
            r.Screen.Pointer(PointerAction.Move, 60, 100 + (i * 9 % 120), 0);
            r.Sync();
            r.ExpectEqualToFullPaint("document scroll and hover " + i);
        }

        // Recorded for the report: how many of those frames were a copy.
        Console.WriteLine("document scroll + hover: moved " + r.Moved + " of " + (r.Partial + r.Full));
    }

    // A scroller whose rows are layers (each its own stacking context with a compositing hint), scrolled and hovered in one frame.
    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void AScrollOverLayeredRowsAndAHoverInOneFrameStayEqualToAFullRepaint(float scale)
    {
        var rows = string.Concat(Enumerable.Range(0, 2_000).Select(i => $"<p class=r style='margin:0;padding:4px;isolation:isolate;will-change:transform'>row {i} lorem ipsum</p>"));
        var html = "<body style='margin:0;background:#fff;font:14px sans-serif'><style>.r:hover{background:#dfe8ff}</style>" +
            "<div style='height:260px;margin:8px;border:1px solid #888;overflow:auto'>" + rows + "</div></body>";
        using var r = new Run(html, 400, 300, scale);
        r.Screen.Pointer(PointerAction.Move, 60, 100, 0);
        r.Sync();
        for (var i = 0; i < 12; i++)
        {
            r.Screen.Wheel(60, 100, 0, i < 8 ? 36 : -30);
            r.Screen.Pointer(PointerAction.Move, 60 + (i % 3), 100 + (i * 9 % 120), 0);
            r.Sync();
            r.ExpectEqualToFullPaint("layered rows " + i);
        }

        Console.WriteLine("layered rows: moved " + r.Moved + " of " + (r.Partial + r.Full));
    }
}
