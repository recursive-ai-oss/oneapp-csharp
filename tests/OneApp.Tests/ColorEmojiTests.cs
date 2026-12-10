using OneApp.Rendering;
using OnePlatform;
using OneRender.Fonts.Emoji;

namespace OneApp.Tests;

/// <summary>Colour bitmap fonts: the GPU drawing shows them as the CPU rasterizer does, and a font the engine cannot use is skipped, not fatal.</summary>
public sealed class ColorEmojiTests
{
    private const string Page = "<body style='margin:0;background:#fff;font:32px/40px sans-serif'><div id='a'>\U0001F600</div>"
        + "<div id='b' style='font-size:16px;line-height:20px'>in text \U0001F600 end <span style='color:red'>red \U0001F389</span></div>"
        + "<div id='c' style='opacity:.5'>\U0001F600</div></body>";

    private static AppHost Open(string page, IReadOnlyList<byte[]>? fonts = null) =>
        AppHost.Create(new AppOptions(page) { Backend = PlatformBackendKind.Headless, Width = 240, Height = 200, Fonts = fonts ?? [], SystemFonts = false });

    // Pixels that are clearly coloured (not white, not a grey of black text).
    private static int Coloured(CapturedFrame f, int x0, int y0, int x1, int y1)
    {
        var n = 0;
        for (var y = y0; y < y1; y++)
        {
            for (var x = x0; x < x1; x++)
            {
                var i = ((y * f.Width) + x) * 4;
                int r = f.Rgba[i], g = f.Rgba[i + 1], b = f.Rgba[i + 2];
                if (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) > 60)
                {
                    n++;
                }
            }
        }

        return n;
    }

    [Fact]
    public void AColourBitmapFontInAppOptionsFontsDoesNotKillTheApp()
    {
        // A font with colour bitmaps and no outline table at all, as system emoji fonts are: renaming the packaged build's empty 'glyf' makes one.
        var bytes = (byte[])EmojiFonts.Package.Faces[0].ReadAllBytes().Clone();
        var dir = bytes.AsSpan(12);
        var found = false;
        for (var i = 0; i + 16 <= dir.Length && i < 40 * 16; i += 16)
        {
            if (dir.Slice(i, 4).SequenceEqual("glyf"u8))
            {
                "gly_"u8.CopyTo(dir[i..]);
                found = true;
            }
        }

        Assert.True(found, "the packaged emoji font has a glyf table to rename");
        using var host = Open(Page, [bytes]);
        host.Step(0);
        Assert.Equal([0], host.SkippedFonts);
        // The page still draws, with the packaged emoji font the app falls back to.
        Assert.True(Coloured(host.CaptureRasterized(), 0, 0, 60, 40) > 300);
    }

    [Fact]
    public void ColourGlyphsDrawOnTheGpuLikeTheRasterizerDraws()
    {
        using var host = Open(Page);
        host.Step(0);
        CapturedFrame gpu;
        try
        {
            gpu = host.CaptureGpu();
        }
        catch (InvalidOperationException e)
        {
            Assert.Skip("no GPU device here: " + e.Message);
            return;
        }

        var raster = host.CaptureRasterized();
        Assert.Equal(raster.Width, gpu.Width);
        // The big face: the same coloured area as the rasterizer, within a fifth.
        var want = Coloured(raster, 0, 0, 60, 40);
        var got = Coloured(gpu, 0, 0, 60, 40);
        Assert.True(want > 300, $"the rasterizer draws the emoji ({want} coloured pixels)");
        Assert.InRange(got, want * 0.8, want * 1.2);
        // Inline in small text, in a red span (the text colour does not tint a bitmap), and under opacity.
        Assert.True(Coloured(gpu, 0, 40, 240, 60) > 100, "small inline emoji");
        var half = Coloured(gpu, 0, 60, 60, 100);
        Assert.True(half > 100, "emoji under opacity");
        Assert.True(Mean(gpu, 0, 60, 60, 100) > Mean(gpu, 0, 0, 60, 40), "opacity .5 is lighter than full");
        Assert.True(MeanDiff(raster, gpu, 0, 0, 240, 100) < 12, "the two drawings agree");
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void ColourGlyphsAreTheSameSizeOnTheGpuAtEveryScale(float scale)
    {
        using var host = Open(Page);
        host.Step(0);
        // The window is headless at scale 1; the page is laid out and drawn again at the scale asked for, as a window on a denser display would.
        var w = (int)MathF.Round(240 * scale);
        var h = (int)MathF.Round(200 * scale);
        var screen = host.MainWindow.Screen;
        screen.Prepare(w, h, scale, host.Now);
        CapturedFrame gpu;
        try
        {
            gpu = host.Drawer.CaptureGpu(screen, w, h, scale);
        }
        catch (InvalidOperationException e)
        {
            Assert.Skip("no GPU device here: " + e.Message);
            return;
        }

        var raster = PageDrawer.Rasterize(screen, w, h, scale);
        Assert.Equal((int)MathF.Round(240 * scale), gpu.Width);
        var box = (int)MathF.Ceiling(60 * scale);
        var want = Coloured(raster, 0, 0, box, (int)(40 * scale));
        Assert.True(want > 300 * scale, $"the rasterizer draws the emoji at {scale}x ({want})");
        Assert.InRange(Coloured(gpu, 0, 0, box, (int)(40 * scale)), want * 0.8, want * 1.2);
        Assert.True(MeanDiff(raster, gpu, 0, 0, gpu.Width, (int)(100 * scale)) < 12);
    }

    [Fact]
    public void ButtonsInputsAndTextareasShowColourGlyphsOnTheGpu()
    {
        const string page = "<body style='margin:0;background:#fff;font:16px sans-serif'><button style='margin:4px'>OK \U0001F44D</button>"
            + "<input style='margin:4px;width:120px' value='\U0001F600 typed'><textarea style='margin:4px;width:120px;height:40px'>\U0001F389 lines</textarea></body>";
        using var host = Open(page);
        host.Step(0);
        CapturedFrame gpu;
        try
        {
            gpu = host.CaptureGpu();
        }
        catch (InvalidOperationException e)
        {
            Assert.Skip("no GPU device here: " + e.Message);
            return;
        }

        var raster = host.CaptureRasterized();
        Assert.True(Coloured(raster, 0, 0, 240, 100) > 150, "the rasterizer shows them");
        Assert.InRange(Coloured(gpu, 0, 0, 240, 100), Coloured(raster, 0, 0, 240, 100) * 0.8, Coloured(raster, 0, 0, 240, 100) * 1.2);
    }

    [Fact]
    public void AKeycapSequenceShapesToOneGlyph()
    {
        using var host = Open("<body style='margin:0;font:32px sans-serif'><span id='s'>1\uFE0F\u20E3</span><br><span id='one'>\U0001F600</span></body>");
        host.Step(0);
        Assert.True(host.BoundsOf("s")!.Value.W < host.BoundsOf("one")!.Value.W * 1.25f);
    }

    [Fact]
    public void TheInstalledEmojiFontDrawsEmojiWhenThereIsOne()
    {
        // Noto Color Emoji on Linux, Segoe UI Emoji on Windows, Apple Color Emoji on macOS: the platform's own emoji font wins over the packaged fallback.
        var installed = SystemFontIndex.ForThisPlatform().Describe(0x1F600, null);
        Assert.SkipWhen(installed is null, "no emoji font is installed here");
        using var host = AppHost.Create(new AppOptions("<body>\U0001F600</body>") { Backend = PlatformBackendKind.Headless, Width = 100, Height = 60 });
        host.Step(0);
        var shaped = host.Drawer.Fonts.TextProvider.Shaper.Shape("\U0001F600".AsSpan(), new OneRender.Text.FontRequest([OneRender.Text.FontFamilyName.OfGeneric(OneRender.Text.GenericFamily.SansSerif)], 16));
        Assert.Equal(0, shaped.MissingGlyphCount);
        Assert.Equal(installed.Value.Family, shaped.Segments[0].Face.FamilyName);
        Assert.True(host.Drawer.Fonts.IsInstalled(installed.Value.Family));
    }

    [Fact]
    public void ASelectorAfterATextCharacterAddsNoAdvance()
    {
        // U+FE0F is default-ignorable (UTS #51, Unicode DerivedCoreProperties): it never advances, whatever follows it.
        using var host = Open("<body style='margin:0;font:32px sans-serif'><span id='a'>A</span><br><span id='b'>A\uFE0F</span><br><span id='h'>\u2764\uFE0F</span><br><span id='o'>\U0001F600</span></body>");
        host.Step(0);
        Assert.Equal(host.BoundsOf("a")!.Value.W, host.BoundsOf("b")!.Value.W, 0.5f);
        Assert.True(host.BoundsOf("h")!.Value.W < host.BoundsOf("o")!.Value.W * 1.25f, "a red heart with the selector is one emoji wide");
    }

    private static double Mean(CapturedFrame f, int x0, int y0, int x1, int y1)
    {
        long sum = 0;
        for (var y = y0; y < y1; y++)
        {
            for (var x = x0; x < x1; x++)
            {
                var i = ((y * f.Width) + x) * 4;
                sum += f.Rgba[i] + f.Rgba[i + 1] + f.Rgba[i + 2];
            }
        }

        return sum / (3.0 * (x1 - x0) * (y1 - y0));
    }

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

    [Theory]
    [InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467", "ZWJ family")]
    [InlineData("\U0001F1E9\U0001F1EA", "flag")]
    [InlineData("\U0001F44D\U0001F3FD", "skin tone")]
    public void EmojiSequencesShapeToOneGlyph(string sequence, string name)
    {
        var page = "<body style='margin:0;font:32px sans-serif'><span id='s'>" + sequence + "</span><br><span id='one'>\U0001F600</span></body>";
        using var host = Open(page);
        host.Step(0);
        var one = host.BoundsOf("one")!.Value.W;
        var seq = host.BoundsOf("s")!.Value.W;
        Assert.True(seq < one * 1.25f, $"{name} is {seq}px wide, one emoji is {one}px");
    }
}
