using OnePlatform;
using OneUI.Canvas;

namespace OneApp.Tests;

/// <summary>The second version of the canvas stream, rasterized natively: live gradients, text state, elliptical corners, focus rings, opaque bitmaps, filters and encoders.</summary>
public sealed class CanvasStreamTests
{
    private static AppHost Open(CanvasStage stage)
    {
        var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 240, Height = 120 });
        host.Step(0);
        host.Step(0);
        return host;
    }

    private static (byte R, byte G, byte B, byte A) At(AppHost host, int x, int y)
    {
        host.Step(0);
        var f = host.CaptureRasterized();
        var i = ((y * f.Width) + x) * 4;
        return (f.Rgba[i], f.Rgba[i + 1], f.Rgba[i + 2], f.Rgba[i + 3]);
    }

    private static void Near((byte R, byte G, byte B, byte A) got, int r, int g, int b, int tol = 3) =>
        Assert.True(Math.Abs(got.R - r) <= tol && Math.Abs(got.G - g) <= tol && Math.Abs(got.B - b) <= tol, $"got {got}, wanted {r},{g},{b}");

    [Fact]
    public void AStopAddedAfterTheAssignmentShowsInLaterDrawsOnly()
    {
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                var grad = CanvasGradient.Linear(0, 0, 100, 0);
                g.FillStyle = grad;
                g.FillRect(0, 0, 100, 20); // no stops yet: draws nothing
                grad.AddColorStop(0, "#f00");
                grad.AddColorStop(1, "#00f");
                g.FillRect(0, 30, 100, 20);
            },
        });
        Near(At(host, 5, 10), 255, 255, 255);
        var left = At(host, 3, 40);
        var right = At(host, 97, 40);
        Assert.True(left.R > 230 && right.B > 230, $"{left} {right}");
    }

    [Fact]
    public void AGradientChangeReachesSavedStatesToo()
    {
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                var grad = CanvasGradient.Linear(0, 0, 100, 0);
                grad.AddColorStop(0, "#000");
                g.FillStyle = grad;
                g.Save();
                grad.AddColorStop(1, "#fff");
                g.Restore(); // the restored style is the same object, with both stops
                g.FillRect(0, 0, 100, 20);
            },
        });
        Assert.True(At(host, 95, 10).R > 200);
    }

    [Fact]
    public void APatternTransformAppliesToLaterDraws()
    {
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                var tile = new ImageData(2, 1);
                (tile.Data[0], tile.Data[1], tile.Data[2], tile.Data[3]) = (255, 0, 0, 255);
                (tile.Data[4], tile.Data[5], tile.Data[6], tile.Data[7]) = (0, 0, 255, 255);
                var pattern = new CanvasPattern(CanvasImageSource.FromImageData(tile));
                g.FillStyle = pattern;
                g.FillRect(0, 0, 40, 10); // 1 px stripes
                pattern.SetTransform(new CanvasMatrix(10, 0, 0, 1, 0, 0));
                g.FillRect(0, 20, 40, 10); // 10 px stripes
            },
        });
        Near(At(host, 0, 5), 255, 0, 0, 20);
        Near(At(host, 1, 5), 0, 0, 255, 20);
        Near(At(host, 5, 25), 255, 0, 0, 30);
        Near(At(host, 15, 25), 0, 0, 255, 30);
    }

    [Fact]
    public void EllipticalCornersUseTheirOwnRadii()
    {
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.FillStyle = "#00f";
                g.BeginPath();
                g.RoundRect(10, 10, 100, 50, [new CanvasCornerRadius(40, 10)]);
                g.Fill();
            },
        });
        Near(At(host, 12, 12), 255, 255, 255); // outside the 40 x 10 ellipse of the corner
        Near(At(host, 30, 12), 0, 0, 255); // inside it
        Near(At(host, 12, 30), 0, 0, 255); // the straight left edge
    }

    [Fact]
    public void AnOpaqueBitmapStartsBlackAndStaysOpaque()
    {
        ImageData? start = null, cleared = null;
        using var host = Open(new CanvasStage
        {
            Settings = new CanvasContextSettings { Alpha = false },
            Draw = g =>
            {
                start = g.GetImageData(0, 0, 1, 1);
                g.FillStyle = "rgba(255, 0, 0, 0.5)";
                g.FillRect(10, 10, 10, 10);
                g.ClearRect(10, 10, 5, 5);
                cleared = g.GetImageData(12, 12, 1, 1);
            },
        });
        Assert.Equal([0, 0, 0, 255], start!.Data[..4]);
        Assert.Equal([0, 0, 0, 255], cleared!.Data[..4]);
        Near(At(host, 5, 5), 0, 0, 0);
        var half = At(host, 17, 17);
        Assert.True(half.R is > 120 and < 135 && half.G == 0 && half.A == 255, $"{half}");
    }

    [Fact]
    public void FiltersChangeWhatIsDrawn()
    {
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.FillStyle = "#f00";
                g.Filter = "invert(1)";
                g.FillRect(0, 0, 20, 20);
                g.Filter = "grayscale(1)";
                g.FillRect(30, 0, 20, 20);
                g.Filter = "brightness(0.5)";
                g.FillStyle = "#fff";
                g.FillRect(60, 0, 20, 20);
                g.Filter = "blur(4px)";
                g.FillStyle = "#000";
                g.FillRect(100, 10, 20, 20);
                g.Filter = "drop-shadow(10px 0 0 #00f)";
                g.FillStyle = "#f00";
                g.FillRect(140, 0, 20, 20);
                g.Filter = "not a filter";
                g.FillStyle = "#0a0";
                g.FillRect(180, 0, 20, 20); // invalid: the drop-shadow stays
            },
        });
        Near(At(host, 10, 10), 0, 255, 255);
        Near(At(host, 40, 10), 54, 54, 54, 2);
        Near(At(host, 70, 10), 128, 128, 128, 2);
        var edge = At(host, 100, 20);
        Assert.True(edge.R is > 60 and < 200, $"blurred edge {edge}");
        Near(At(host, 150, 10), 255, 0, 0);
        Near(At(host, 165, 10), 0, 0, 255);
    }

    [Fact]
    public void TextStateChangesTheMeasuredString()
    {
        double plain = 0, none = 0, spaced = 0, wordSpaced = 0, smallCaps = 0, stretched = 0, lang = 0;
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.Font = "40px sans-serif";
                plain = g.MeasureText("AVAVAV To").Width;
                g.FontKerning = CanvasFontKerning.None;
                none = g.MeasureText("AVAVAV To").Width;
                g.FontKerning = CanvasFontKerning.Auto;
                g.LetterSpacing = "5px";
                spaced = g.MeasureText("abc").Width;
                g.LetterSpacing = "0px";
                g.WordSpacing = "10px";
                wordSpaced = g.MeasureText("a b").Width;
                g.WordSpacing = "0px";
                var normal = g.MeasureText("hello").Width;
                g.FontVariantCaps = CanvasFontVariantCaps.SmallCaps;
                smallCaps = g.MeasureText("hello").Width / normal;
                g.FontVariantCaps = CanvasFontVariantCaps.Normal;
                g.FontStretch = CanvasFontStretch.Condensed;
                stretched = g.MeasureText("hello").Width / normal;
                g.Lang = "tr";
                lang = g.MeasureText("hello").Width / normal;
            },
        });
        Assert.True(none > plain, $"kerning should tighten AV and To: {plain} vs {none}");
        Assert.True(spaced > 0 && wordSpaced > 0);
        Assert.InRange(smallCaps, 0.5, 1.2); // small capitals are narrower than the capitals they stand for but not lowercase-small
        Assert.InRange(stretched, 0.4, 1.001); // a face with no width axis keeps its width
        Assert.InRange(lang, 0.99, 1.01);
    }

    [Fact]
    public void LetterAndWordSpacingAddUp()
    {
        double plain = 0, letters = 0, words = 0;
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.Font = "20px sans-serif";
                plain = g.MeasureText("a b").Width;
                g.LetterSpacing = "3px";
                letters = g.MeasureText("a b").Width;
                g.LetterSpacing = "0px";
                g.WordSpacing = "7px";
                words = g.MeasureText("a b").Width;
            },
        });
        Assert.Equal(plain + 9, letters, 1);
        Assert.Equal(plain + 7, words, 1);
    }

    [Fact]
    public void AFocusRingIsDrawnOnlyForAFocusedElement()
    {
        var stage = new CanvasStage();
        stage.Draw = g =>
        {
            g.BeginPath();
            g.Rect(20, 20, 60, 40);
            g.DrawFocusIfNeeded(stage.Button);
        };
        using var host = Open(stage);
        Near(At(host, 20, 20), 255, 255, 255); // not focused: nothing
        stage.Button.Focus();
        host.Step(0);
        stage.Redraw();
        host.Step(0);
        var ring = At(host, 20, 40);
        Assert.True(ring.R < 60 && ring.G < 60, $"{ring}");
        Near(At(host, 50, 40), 255, 255, 255); // inside the path stays clear

        // The element's bounds for accessibility are the ring's: the path's box, placed on the canvas.
        Assert.True(host.MainWindow.Screen.Components!.TryFocusRingBox(stage.Button.Node, out var box));
        Assert.Equal((20, 20, 60, 40), ((int)box.X, (int)box.Y, (int)box.Width, (int)box.Height));
    }

    [Fact]
    public void ImagesEncodeAsPngJpegAndWebP()
    {
        string png = "", jpeg = "", webp = "", jpegLow = "";
        CanvasBlob? blob = null;
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                for (var i = 0; i < 200; i += 4)
                {
                    g.FillStyle = $"rgb({(i * 5) % 256}, {(i * 11) % 256}, {(i * 3) % 256})";
                    g.FillRect(i, 0, 4, 100);
                }

                var surface = g;
                png = surface.ToDataUrlAsync().GetAwaiter().GetResult();
                jpeg = surface.ToDataUrlAsync("image/jpeg", 0.95).GetAwaiter().GetResult();
                jpegLow = surface.ToDataUrlAsync("image/jpeg", 0.05).GetAwaiter().GetResult();
                webp = surface.ToDataUrlAsync("image/webp", 0.8).GetAwaiter().GetResult();
                blob = surface.ToBlobAsync("image/jpeg").GetAwaiter().GetResult();
            },
        });
        Assert.StartsWith("data:image/png;base64,iVBORw0KGgo", png);
        Assert.StartsWith("data:image/jpeg;base64,/9j/", jpeg);
        Assert.StartsWith("data:image/webp;base64,UklGR", webp);
        Assert.True(jpegLow.Length < jpeg.Length, $"{jpegLow.Length} vs {jpeg.Length}");
        Assert.Equal("image/jpeg", blob!.Type);
        Assert.Equal(0xFF, blob.Data[0]);
        Assert.Equal(0xD8, blob.Data[1]);
    }

    [Fact]
    public void PixelsReadBackFromAnyPartOfTheBitmap()
    {
        ImageData? edge = null;
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.FillStyle = "#123456";
                g.FillRect(0, 0, 200, 100);
                edge = g.GetImageData(198, 98, 4, 4);
            },
        });
        Assert.Equal([0x12, 0x34, 0x56, 255], edge!.Data[..4]);
        Assert.Equal([0, 0, 0, 0], edge.Data[(((3 * 4) + 3) * 4)..(((3 * 4) + 3) * 4 + 4)]); // outside the bitmap: transparent black
    }

    [Fact]
    public void TheNonSeparableBlendModesFollowTheSpecification()
    {
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                void Blend(int x, CanvasCompositeOperation op)
                {
                    g.GlobalCompositeOperation = CanvasCompositeOperation.SourceOver;
                    g.FillStyle = "#f00";
                    g.FillRect(x, 0, 20, 20);
                    g.GlobalCompositeOperation = op;
                    g.FillStyle = "#0f0";
                    g.FillRect(x, 0, 20, 20);
                }

                Blend(0, CanvasCompositeOperation.Luminosity);
                Blend(30, CanvasCompositeOperation.Color);
                Blend(60, CanvasCompositeOperation.Hue);
                Blend(90, CanvasCompositeOperation.Saturation);
            },
        });
        Near(At(host, 10, 10), 255, 106, 106, 2); // SetLum(red, Lum(green))
        Near(At(host, 40, 10), 0, 130, 0, 2); // SetLum(green, Lum(red))
        Near(At(host, 70, 10), 0, 130, 0, 2); // green's hue with red's saturation (full) and luminosity
        var sat = At(host, 100, 10);
        Assert.True(sat.R > sat.G && sat.R > sat.B, $"red keeps its hue under saturation: {sat}");
    }

    [Fact]
    public void ARightToLeftParagraphMovesTrailingPunctuationToTheLeft()
    {
        // In a right-to-left paragraph the full stop after left-to-right text belongs to the paragraph's direction: it is shown at the line's start
        // side, left of the letter (UAX #9 rules N1 and L2).
        var ltr = 0;
        var rtl = 0;
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.Font = "30px sans-serif";
                g.FillStyle = "#000";
                g.TextAlign = CanvasTextAlign.Left;
                g.Direction = CanvasDirection.Ltr;
                g.FillText("i.", 10, 40);
                g.Direction = CanvasDirection.Rtl;
                g.FillText("i.", 10, 90);
            },
        });

        // The letter's stem is tall; the stop sits on the baseline. Ink high above the baseline in the first columns means the letter comes first.
        for (var y = 18; y < 32; y++)
        {
            for (var x = 10; x < 17; x++)
            {
                ltr += At(host, x, y).R < 100 ? 1 : 0;
                rtl += At(host, x, y + 50).R < 100 ? 1 : 0;
            }
        }

        Assert.True(ltr > 10, $"the letter leads in the left-to-right line: {ltr}");
        Assert.Equal(0, rtl);
    }
}
