using OneApp.Rendering;
using OnePlatform;
using OneUI.Canvas;

namespace OneApp.Tests;

/// <summary>
/// Canvas text resolves its font as the page's CSS does: installed fonts by name, generic families, and per-character fallback to a font that has the
/// character. The fonts are built here and handed to the app as its font folders, so nothing depends on what the machine has installed.
/// </summary>
public sealed class CanvasTextFallbackTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oneapp-canvas-fonts-" + Guid.NewGuid().ToString("N"));

    public CanvasTextFallbackTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    private static readonly (int, int)[] Latin = [(0x41, 0x5A), (0x61, 0x7A)];
    private static readonly (int, int)[] Arabic = [(0x0627, 0x064A)];
    private static readonly (int, int)[] Thai = [(0x0E01, 0x0E2E)];
    private static readonly (int, int)[] Devanagari = [(0x0915, 0x0939)];

    private void Install(string name, TestFonts.Spec spec) => File.WriteAllBytes(Path.Combine(_dir, name), TestFonts.Font(spec));

    private AppHost Open(CanvasStage stage, bool systemFonts = true)
    {
        var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 240, Height = 120, SystemFonts = systemFonts, SystemFontFolders = [_dir] });
        host.Step(0);
        host.Step(0);
        return host;
    }

    [Fact]
    public void AnInstalledFamilyNamedInTheFontShorthandIsUsed()
    {
        Install("wide.ttf", new("Canvas Wide", Latin));
        double named = 0, generic = 0;
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.Font = "20px 'Canvas Wide', serif";
                named = g.MeasureText("abc").Width;
                g.Font = "20px serif";
                generic = g.MeasureText("abc").Width;
            },
        });
        Assert.Equal(60, named, 0.5);
        Assert.NotEqual(60, generic, 1);
    }

    [Fact]
    public void ScriptsTheListedFamiliesLackFallBackToAFontThatHasThem()
    {
        Install("arabic.ttf", new("Canvas Arabic", Arabic));
        Install("thai.ttf", new("Canvas Thai", Thai, Advance: 500));
        Install("deva.ttf", new("Canvas Deva", Devanagari, Advance: 2000));
        double arabic = 0, thai = 0, deva = 0, mixed = 0;
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.Font = "20px sans-serif";
                arabic = g.MeasureText("\u0627\u0628\u062A").Width;
                thai = g.MeasureText("\u0E01\u0E02").Width;
                deva = g.MeasureText("\u0915\u0916").Width;
                mixed = g.MeasureText("\u0E01\u0E02\u0915\u0916").Width;
            },
        });
        // Three one-em Arabic letters, two half-em Thai letters, two two-em Devanagari letters (the test fonts have no shaping tables).
        Assert.Equal(60, arabic, 0.5);
        Assert.Equal(20, thai, 0.5);
        Assert.Equal(80, deva, 0.5);
        Assert.Equal(100, mixed, 0.5);
    }

    [Fact]
    public void FallbackIsOffWhenTheAppTurnsSystemFontsOff()
    {
        Install("arabic.ttf", new("Canvas Arabic", Arabic));
        double on = 0, off = 0;
        using (Open(new CanvasStage { Draw = g => { g.Font = "20px sans-serif"; on = g.MeasureText("\u0627\u0628\u062A").Width; } }))
        {
        }

        using (Open(new CanvasStage { Draw = g => { g.Font = "20px sans-serif"; off = g.MeasureText("\u0627\u0628\u062A").Width; } }, systemFonts: false))
        {
        }

        Assert.Equal(60, on, 0.5);
        Assert.NotEqual(60, off, 1);
    }

    [Fact]
    public void MeasuredMetricsAgreeWithWhatIsDrawn()
    {
        TextMetrics? m = null;
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.Font = "40px sans-serif";
                g.FillStyle = "#000";
                g.TextBaseline = CanvasTextBaseline.Alphabetic;
                m = g.MeasureText("Hxg");
                g.FillText("Hxg", 20, 70);
            },
        }, systemFonts: false);
        Assert.NotNull(m);
        Assert.True(m!.Width > 40);
        Assert.Equal(40, m.EmHeightAscent + m.EmHeightDescent, 0.01);
        Assert.True(m.FontBoundingBoxAscent >= m.ActualBoundingBoxAscent);
        Assert.True(m.FontBoundingBoxDescent >= m.ActualBoundingBoxDescent);
        Assert.True(m.ActualBoundingBoxDescent > 0, "the g descends");

        // The ink lies where the metrics say: the first dark row is the ink's top and the last dark row is its bottom.
        host.Step(0);
        var f = host.CaptureRasterized();
        int top = int.MaxValue, bottom = -1;
        for (var y = 0; y < f.Height; y++)
        {
            for (var x = 20; x < 20 + (int)m.Width + 2; x++)
            {
                if (f.Rgba[(((y * f.Width) + x) * 4)] < 128)
                {
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }
        }

        Assert.InRange(70 - top, m.ActualBoundingBoxAscent - 2, m.ActualBoundingBoxAscent + 2);
        Assert.InRange(bottom - 70 + 1, m.ActualBoundingBoxDescent - 2, m.ActualBoundingBoxDescent + 2);
    }

    [Fact]
    public void ColourEmojiDrawInTheirOwnColoursAndMeasure()
    {
        double width = 0;
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.Font = "40px sans-serif";
                g.FillStyle = "#000";
                g.FillText("\U0001F600", 10, 60);
                width = g.MeasureText("\U0001F600").Width;
            },
        });
        Assert.True(width > 20, $"width {width}");
        host.Step(0);
        var f = host.CaptureRasterized();
        var coloured = 0;
        for (var y = 20; y < 70; y++)
        {
            for (var x = 10; x < 10 + (int)width + 2; x++)
            {
                var i = ((y * f.Width) + x) * 4;
                int r = f.Rgba[i], g = f.Rgba[i + 1], b = f.Rgba[i + 2];
                if (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) > 60)
                {
                    coloured++;
                }
            }
        }

        Assert.True(coloured > 300, $"only {coloured} coloured pixels");
    }

    [Fact]
    public void GlyphsBuiltOfColourLayersDrawLayerByLayerInTheirPaletteColours()
    {
        // The platform's own emoji font on Windows keeps its colour glyphs as COLR layers; the test font's A is a blue left half, a red right half
        // and a strip along the bottom in the text colour.
        File.WriteAllBytes(Path.Combine(_dir, "colr.ttf"), ColorFontMaker.Colr());
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.Font = "100px ColrTest";
                g.FillStyle = "rgb(0,128,0)";
                g.FillText("A", 10, 100);
            },
        });
        host.Step(0);
        var f = host.CaptureRasterized();
        (int R, int G, int B) At(int x, int y) => (f.Rgba[((y * f.Width) + x) * 4], f.Rgba[(((y * f.Width) + x) * 4) + 1], f.Rgba[(((y * f.Width) + x) * 4) + 2]);
        // 100px: the glyph is a 0.8 em box above the baseline at y=100, from x=10 to 110; the strip is its bottom 20px.
        Assert.True(At(30, 40) is { B: > 200, R: < 60 }, "left half is blue: " + At(30, 40));
        Assert.True(At(90, 40) is { R: > 200, B: < 60 }, "right half is red: " + At(90, 40));
        Assert.True(At(60, 90) is { G: > 100, R: < 60, B: < 60 }, "the strip takes the text colour: " + At(60, 90));
    }

    // COLR version 1 paint graphs (gradients, a transformed radial gradient, a sweep, a composite mode) draw on a canvas as the same glyphs draw in page
    // text: the engine lowers both the same way, so the two captures agree once aligned on the ink.
    [Fact]
    public void ColourGlyphsWithPaintGraphsDrawOnACanvasAsInPageText()
    {
        var font = ColorFontMaker.Colr();
        File.WriteAllBytes(Path.Combine(_dir, "colr.ttf"), font);
        using var canvas = AppHost.Create(new AppOptions(new CanvasStage
        {
            Width = 500,
            Draw = g =>
            {
                g.Font = "100px ColrTest";
                g.FillStyle = "rgb(0,128,0)";
                g.FillText("ABCDE", 0, 100);
            },
        }) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 520, Height = 140, SystemFonts = true, SystemFontFolders = [_dir] });
        canvas.Step(0);
        canvas.Step(0);
        using var page = AppHost.Create(new AppOptions("<body style='margin:0;background:#fff;font:100px/120px ColrTest;color:rgb(0,128,0)'>ABCDE</body>")
        {
            Backend = PlatformBackendKind.Headless,
            Width = 520,
            Height = 140,
            Fonts = [font],
            SystemFonts = false,
        });
        page.Step(0);
        var c = canvas.CaptureRasterized();
        var p = page.CaptureRasterized();

        static (int X, int Y) Ink(CapturedFrame f)
        {
            int x0 = int.MaxValue, y0 = int.MaxValue;
            for (var y = 0; y < f.Height; y++)
            {
                for (var x = 0; x < f.Width; x++)
                {
                    var i = ((y * f.Width) + x) * 4;
                    if (f.Rgba[i] < 240 || f.Rgba[i + 1] < 240 || f.Rgba[i + 2] < 240)
                    {
                        x0 = Math.Min(x0, x);
                        y0 = Math.Min(y0, y);
                    }
                }
            }

            return (x0, y0);
        }

        var (cx, cy) = Ink(c);
        var (px, py) = Ink(p);
        Assert.True(cx < 520 && px < 520, "a capture has no ink");
        long sum = 0;
        var n = 0;
        for (var y = 0; y < 80; y++)
        {
            for (var x = 0; x < 500; x++)
            {
                var ci = (((cy + y) * c.Width) + cx + x) * 4;
                var pi = (((py + y) * p.Width) + px + x) * 4;
                if (ci + 2 >= c.Rgba.Length || pi + 2 >= p.Rgba.Length || cx + x >= c.Width || px + x >= p.Width)
                {
                    continue;
                }

                sum += Math.Abs(c.Rgba[ci] - p.Rgba[pi]) + Math.Abs(c.Rgba[ci + 1] - p.Rgba[pi + 1]) + Math.Abs(c.Rgba[ci + 2] - p.Rgba[pi + 2]);
                n += 3;
            }
        }

        var mean = (double)sum / n;
        Assert.True(mean < 3, $"canvas and page text differ by {mean:0.00} on average");
        // And the glyphs really are coloured, not the plain outline in the text colour.
        (int R, int G, int B) At(int x, int y) => (c.Rgba[((y * c.Width) + x) * 4], c.Rgba[(((y * c.Width) + x) * 4) + 1], c.Rgba[(((y * c.Width) + x) * 4) + 2]);
        Assert.True(At(cx + 25, cy + 30) is { B: > 200, R: < 60 }, "A left half is blue: " + At(cx + 25, cy + 30));
    }

    // A heart with an emoji selector sits between two other emoji, and text drawn afterwards still lands: the selector adds no width of its own
    // and every cluster draws in colour.
    [Fact]
    public void EmojiAroundAHeartWithASelectorAllDrawAndLaterTextStillShows()
    {
        string[] clusters = ["\U0001F600", "\U0001F44D", "\u2764\uFE0F", "\U0001F680"];
        var edges = new double[clusters.Length + 1];
        double plain = 0, withSelector = 0;
        using var host = Open(new CanvasStage
        {
            Width = 240,
            Draw = g =>
            {
                g.Font = "40px sans-serif";
                g.FillStyle = "#000";
                for (var i = 0; i < clusters.Length; i++)
                {
                    edges[i + 1] = g.MeasureText(string.Concat(clusters.Take(i + 1))).Width;
                }

                plain = g.MeasureText("\u2764").Width;
                withSelector = g.MeasureText("\u2764\uFE0F").Width;
                g.FillText(string.Concat(clusters), 10, 80);
                g.FillText("x", 190, 80);
            },
        });
        host.Step(0);
        var f = host.CaptureRasterized();
        Assert.Equal(plain, withSelector, 0.01);
        for (var i = 0; i < clusters.Length; i++)
        {
            var coloured = 0;
            for (var y = 20; y < 95; y++)
            {
                for (var x = 10 + (int)edges[i]; x < 10 + (int)edges[i + 1]; x++)
                {
                    var o = ((y * f.Width) + x) * 4;
                    int r = f.Rgba[o], gr = f.Rgba[o + 1], b = f.Rgba[o + 2];
                    if (Math.Max(r, Math.Max(gr, b)) - Math.Min(r, Math.Min(gr, b)) > 60)
                    {
                        coloured++;
                    }
                }
            }

            Assert.True(coloured > 300, $"cluster {i} drew only {coloured} coloured pixels");
        }

        var dark = 0;
        for (var y = 20; y < 95; y++)
        {
            for (var x = 185; x < 225; x++)
            {
                var o = ((y * f.Width) + x) * 4;
                if (f.Rgba[o] + f.Rgba[o + 1] + f.Rgba[o + 2] < 200)
                {
                    dark++;
                }
            }
        }

        Assert.True(dark > 100, $"the later text drew {dark} dark pixels");
    }
}
