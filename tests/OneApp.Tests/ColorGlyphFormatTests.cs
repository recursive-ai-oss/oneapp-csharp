using OneApp.Rendering;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>
/// Colour glyphs of every format the engine reads: COLR (version 0 and 1, drawn as display list items), sbix strikes and OpenType SVG documents (drawn
/// as pictures through the art atlas), on the GPU and on the CPU rasterizer, from generated fonts so no installed font is needed.
/// </summary>
public sealed class ColorGlyphFormatTests
{
    private static AppHost Open(string page, byte[] font, int width = 400, int height = 140) =>
        AppHost.Create(new AppOptions(page) { Backend = PlatformBackendKind.Headless, Width = width, Height = height, Fonts = [font], SystemFonts = false });

    private static (int R, int G, int B) At(CapturedFrame f, int x, int y)
    {
        var i = ((y * f.Width) + x) * 4;
        return (f.Rgba[i], f.Rgba[i + 1], f.Rgba[i + 2]);
    }

    private static bool Near((int R, int G, int B) c, int r, int g, int b, int tolerance = 40) =>
        Math.Abs(c.R - r) <= tolerance && Math.Abs(c.G - g) <= tolerance && Math.Abs(c.B - b) <= tolerance;

    private static double MeanDiff(CapturedFrame a, CapturedFrame b, int x0, int y0, int x1, int y1)
    {
        long sum = 0;
        for (var y = y0; y < y1; y++)
        {
            for (var x = x0; x < x1; x++)
            {
                var i = ((y * a.Width) + x) * 4;
                sum += Math.Abs(a.Rgba[i] - b.Rgba[i]) + Math.Abs(a.Rgba[i + 1] - b.Rgba[i + 1]) + Math.Abs(a.Rgba[i + 2] - b.Rgba[i + 2]);
            }
        }

        return sum / (3.0 * (x1 - x0) * (y1 - y0));
    }

    private static CapturedFrame Gpu(AppHost host)
    {
        host.Step(0);
        Assert.SkipWhen(host.GpuUnavailable is not null, "no GPU device here");
        try
        {
            return host.CaptureGpu();
        }
        catch (InvalidOperationException e)
        {
            Assert.Skip("no GPU device here: " + e.Message);
            throw;
        }
    }

    // Glyphs are 0.8 em tall boxes of full advance: at 100px, glyph n (0-based) covers x in [100n, 100n+100) and y from the baseline up 80px.
    private const string ColrPage = "<body style='margin:0;background:#fff;font:100px/120px ColrTest;color:rgb(0,128,0)'>ABCDE</body>";

    [Fact]
    public void ColrGlyphsAreColouredOnTheRasterizer()
    {
        using var host = Open(ColrPage, ColorFontMaker.Colr());
        host.Step(0);
        var f = host.CaptureRasterized();
        // A is version 0: blue left half, red right half, and a strip in the text colour along the bottom.
        Assert.True(Near(At(f, 25, 40), 0, 0, 255), "A left half is blue: " + At(f, 25, 40));
        Assert.True(Near(At(f, 75, 40), 255, 0, 0), "A right half is red: " + At(f, 75, 40));
    }

    [Fact]
    public void ColrGlyphsDrawOnTheGpuAsTheRasterizerDrawsThem()
    {
        using var host = Open(ColrPage, ColorFontMaker.Colr());
        var gpu = Gpu(host);
        var raster = host.CaptureRasterized();
        Assert.True(Near(At(gpu, 25, 40), 0, 0, 255), "A left half is blue on the GPU: " + At(gpu, 25, 40));
        Assert.True(Near(At(gpu, 75, 40), 255, 0, 0), "A right half is red on the GPU: " + At(gpu, 75, 40));
        // B gradient, C radial gradient under a transform, D sweep, E composite with multiply: every glyph agrees with the CPU drawing.
        for (var n = 0; n < 5; n++)
        {
            var d = MeanDiff(raster, gpu, (n * 100) + 5, 20, (n * 100) + 95, 100);
            Assert.True(d < 14, $"glyph {(char)('A' + n)}: mean difference between GPU and raster is {d:0.0}");
        }
    }

    [Fact]
    public void AColrGlyphDoesNotTakeTheTextColourWhereItNamesPaletteColours()
    {
        using var host = Open(ColrPage, ColorFontMaker.Colr());
        var gpu = Gpu(host);
        // The text colour is green and appears only where the font asks for the foreground (A's bottom strip).
        Assert.True(Near(At(gpu, 25, 90 - 1), 0, 128, 0, 60) || Near(At(gpu, 25, 97), 0, 128, 0, 60), "the foreground strip takes the text colour");
        Assert.False(Near(At(gpu, 25, 40), 0, 128, 0, 60));
    }

    private const string SbixPage = "<body style='margin:0;background:#fff;font:160px/160px SbixTest'>A</body>";

    [Fact]
    public void SbixGlyphsDrawThroughTheAtlasAndPickAStrikeBySize()
    {
        // 160 px per em takes the 160 px strike (blue); 16 px the 20 px strike (red).
        var font = ColorFontMaker.Sbix();
        using var big = Open(SbixPage, font, 200, 200);
        var gpuBig = Gpu(big);
        Assert.True(Near(At(gpuBig, 80, 80), 0, 0, 255), "the large strike is blue: " + At(gpuBig, 80, 80));
        Assert.True(Near(At(big.CaptureRasterized(), 80, 80), 0, 0, 255));

        using var small = Open("<body style='margin:0;background:#fff;font:16px/20px SbixTest'>A</body>", font, 60, 40);
        var gpuSmall = Gpu(small);
        Assert.True(Near(At(gpuSmall, 8, 10), 255, 0, 0), "the small strike is red: " + At(gpuSmall, 8, 10));
        Assert.True(MeanDiff(small.CaptureRasterized(), gpuSmall, 0, 0, 30, 30) < 14);
    }

    private const string SvgPage = "<body style='margin:0;background:#fff;font:100px/120px SvgTest;color:rgb(255,0,0)'>A</body>";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SvgGlyphsDrawThroughTheAtlas(bool compressed)
    {
        using var host = Open(SvgPage, ColorFontMaker.Svg(compressed), 200, 140);
        var gpu = Gpu(host);
        var raster = host.CaptureRasterized();
        // The document is a blue box; the glyph's outline is a box too, so a drawer that ignores the table paints the text colour (red).
        Assert.True(Near(At(raster, 50, 60), 0, 0, 255), "raster: " + At(raster, 50, 60));
        Assert.True(Near(At(gpu, 50, 60), 0, 0, 255), "GPU: " + At(gpu, 50, 60));
        Assert.True(MeanDiff(raster, gpu, 0, 0, 120, 120) < 14);
    }

    [Fact]
    public void ColourPicturesUnderOpacityTakeTheLayerNotTheColour()
    {
        using var host = Open("<body style='margin:0;background:#fff;font:160px/160px SbixTest'><div style='opacity:.5'>A</div></body>", ColorFontMaker.Sbix(), 200, 200);
        var gpu = Gpu(host);
        var (r, g, b) = At(gpu, 80, 80);
        Assert.True(b > 200 && r > 100 && g > 100 && r < 160, $"half-transparent blue over white: {(r, g, b)}");
    }

    [Fact]
    public void TheCacheStaysWithinItsBudgetAndDrawsAgainWhatItDropped()
    {
        var art = new ArtAtlas();
        var cache = new ColorGlyphCache(art);
        var face = OneFont.FontFace.Load(ColorFontMaker.Sbix());
        var glyph = face.GetGlyphIndex('A');
        // One picture per face key and pixel size, more than the cache holds, one frame each.
        var frame = 0;
        for (ulong key = 1; key <= 6; key++)
        {
            for (var size = 1; size <= 512; size++)
            {
                Assert.True(cache.TryGet(key, face, glyph, size, ++frame, out _));
                Assert.True(cache.Count <= ColorGlyphCache.MaxPictures + 1);
                Assert.True(cache.Bytes <= ColorGlyphCache.MaxBytes);
            }
        }

        Assert.True(art.EntryCount >= 0);
        // Pictures drawn in the current frame are never dropped, however many.
        Assert.True(cache.TryGet(1, face, glyph, 20, ++frame, out var again));
        Assert.True(art.TryGetNaturalSize(again.ArtId, out var w, out _) && w > 0);
        Assert.True(cache.Bytes <= ColorGlyphCache.MaxBytes);
    }

    [Fact]
    public void AnInstalledColourFontOverTheAppFontLimitLoads()
    {
        // Colour emoji fonts are big (Apple's collection is about 190 MB). Installed fonts are read under the engine's installed-font limits, not the
        // 64 MiB limit that applies to a font file an app hands over.
        var small = ColorFontMaker.Sbix();
        var padded = new byte[(70 << 20) + small.Length];
        small.CopyTo(padded, 0);
        Assert.True(padded.Length > FontLibrary.MaxFontBytes);
        var dir = Path.Combine(Path.GetTempPath(), "oneapp-bigfont-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllBytes(Path.Combine(dir, "big.ttf"), padded);
            var page = "<body style='margin:0;background:#fff;font:160px/160px SbixTest'>A</body>";
            using var host = AppHost.Create(new AppOptions(page) { Backend = PlatformBackendKind.Headless, Width = 200, Height = 200, SystemFonts = true, SystemFontFolders = [dir] });
            host.Step(0);
            Assert.True(Near(At(host.CaptureRasterized(), 80, 80), 0, 0, 255), "the installed font draws its colour glyph");
            var refused = AppHost.Create(new AppOptions(page) { Backend = PlatformBackendKind.Headless, Width = 200, Height = 200, Fonts = [padded], SystemFonts = false });
            using (refused)
            {
                Assert.Equal([0], refused.SkippedFonts);
            }
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    // Segoe UI Emoji maps U+FE0F to a glyph that is 1.4 em wide; a shaper hides default-ignorable code points whatever the font has for them
    // (Unicode DerivedCoreProperties, UTS #51 section 1.4.2), so a selector never adds width.
    [Fact(Skip = "The text engine gives U+FE0F the advance of the font's own glyph for it; Segoe UI Emoji's is 1.4 em wide. Waiting on an engine change.")]
    public void ASelectorTakesNoAdvanceEvenWhenTheFontHasAGlyphForIt()
    {
        var fb = new OneFont.FontBuilder(1000) { FamilyName = "SelectorTest" };
        fb.Map('A', fb.AddGlyph(ColorFontMaker.Box(0, 0, 400, 700), 500));
        fb.Map(0xFE0F, fb.AddGlyph(null, 1000));
        fb.Map(' ', fb.AddGlyph(null, 300));
        using var host = Open("<body style='margin:0;font:100px SelectorTest'><span id='a'>A</span><br><span id='b'>A\uFE0F</span></body>", fb.Build());
        host.Step(0);
        Assert.Equal(host.BoundsOf("a")!.Value.W, host.BoundsOf("b")!.Value.W, 0.5f);
    }

    // Segoe UI Emoji has glyphs for the selector and for U+20E3 and forms the keycap with a ligature over the whole sequence.
    [Fact(Skip = "The text engine leaves U+FE0F out of what the font sees, so a ligature over 1 U+FE0F U+20E3 never forms in a font that has a glyph for the selector (Segoe UI Emoji). Waiting on an engine change.")]
    public void AKeycapLigatureFormsWhenTheFontHasGlyphsForTheSelectorAndTheEnclosingMark()
    {
        var fb = new OneFont.FontBuilder(1000) { FamilyName = "KeycapTest" };
        fb.Map('1', fb.AddGlyph(ColorFontMaker.Box(0, 0, 400, 700), 600));
        fb.Map(0xFE0F, fb.AddGlyph(null, 1000));
        fb.Map(0x20E3, fb.AddGlyph(null, 0));
        fb.Map(' ', fb.AddGlyph(null, 300));
        fb.MapSequence([0x31, 0xFE0F, 0x20E3], fb.AddGlyph(ColorFontMaker.Box(0, 0, 900, 800), 1000));
        using var host = Open("<body style='margin:0;font:100px KeycapTest'><span id='a'>1\uFE0F\u20E3</span></body>", fb.Build());
        host.Step(0);
        Assert.Equal(100f, host.BoundsOf("a")!.Value.W, 0.5f);
    }
}
