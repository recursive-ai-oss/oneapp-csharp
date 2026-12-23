using OnePlatform;
using OneUI.Canvas;

namespace OneApp.Tests;

/// <summary>A component's canvas drawing is rasterized into the window: shapes, paths, strokes, gradients, clipping, shadows, text, pixels read back.</summary>
public sealed class CanvasDrawingTests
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

    private static void Near((byte R, byte G, byte B, byte A) got, int r, int g, int b, int tol = 3)
    {
        Assert.True(Math.Abs(got.R - r) <= tol && Math.Abs(got.G - g) <= tol && Math.Abs(got.B - b) <= tol, $"got {got}, wanted {r},{g},{b}");
    }

    [Fact]
    public void FilledRectanglesAndTheCanvasStayInsideTheirBox()
    {
        using var host = Open(new CanvasStage { Draw = g => { g.FillStyle = "#ff0000"; g.FillRect(10, 10, 50, 30); } });
        Near(At(host, 20, 20), 255, 0, 0);
        Near(At(host, 100, 20), 255, 255, 255);
        Near(At(host, 20, 60), 255, 255, 255);
    }

    [Fact]
    public void ArcsStrokesGradientsAndClipsDraw()
    {
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.FillStyle = "#00f";
                g.BeginPath();
                g.Arc(30, 30, 20, 0, Math.PI * 2);
                g.Fill();
                g.StrokeStyle = "#0a0";
                g.LineWidth = 6;
                g.BeginPath();
                g.MoveTo(70, 10);
                g.LineTo(110, 50);
                g.Stroke();
                var grad = CanvasGradient.Linear(120, 0, 180, 0);
                grad.AddColorStop(0, "#f00");
                grad.AddColorStop(1, "#00f");
                g.FillStyle = grad;
                g.FillRect(120, 10, 60, 30);
                g.Save();
                g.BeginPath();
                g.Rect(0, 60, 40, 20);
                g.Clip();
                g.FillStyle = "#f0f";
                g.FillRect(0, 50, 100, 50);
                g.Restore();
            },
        });
        Near(At(host, 30, 30), 0, 0, 255);
        Near(At(host, 90, 30), 0, 170, 0);
        var left = At(host, 123, 25);
        var right = At(host, 177, 25);
        Assert.True(left.R > 200 && left.B < 50 && right.B > 200 && right.R < 50, $"{left} {right}");
        Near(At(host, 20, 70), 255, 0, 255);
        Near(At(host, 60, 70), 255, 255, 255);
    }

    [Fact]
    public void TextIsDrawnAndMeasured()
    {
        double width = 0;
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.Font = "24px sans-serif";
                g.FillStyle = "#000";
                g.FillText("Hello", 10, 50);
                width = g.MeasureText("Hello").Width;
            },
        });
        Assert.InRange(width, 30, 120);
        var dark = 0;
        for (var x = 10; x < 10 + (int)width; x++)
        {
            for (var y = 30; y < 55; y++)
            {
                if (At(host, x, y).R < 100)
                {
                    dark++;
                }
            }
        }

        Assert.True(dark > 50, $"only {dark} dark pixels");
    }

    [Fact]
    public void PixelsReadBackAndPutBack()
    {
        ImageData? read = null;
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.FillStyle = "rgb(10, 200, 30)";
                g.FillRect(0, 0, 20, 20);
                read = g.GetImageData(5, 5, 2, 2);
                var put = new ImageData(4, 4);
                for (var i = 0; i < put.Data.Length; i += 4)
                {
                    (put.Data[i], put.Data[i + 1], put.Data[i + 2], put.Data[i + 3]) = (255, 0, 0, 255);
                }

                g.PutImageData(put, 100, 40);
            },
        });
        Assert.Equal([10, 200, 30, 255], read!.Data[..4]);
        Near(At(host, 101, 41), 255, 0, 0);
    }

    [Fact]
    public void ARedrawWithTheSameSizeAndAResizeBothShow()
    {
        var stage = new CanvasStage { Draw = g => { g.FillStyle = "#f00"; g.FillRect(0, 0, 50, 50); } };
        using var host = Open(stage);
        Near(At(host, 10, 10), 255, 0, 0);
        stage.Draw = g => { g.FillStyle = "#00f"; g.FillRect(0, 0, 50, 50); };
        stage.Redraw();
        host.Step(0);
        host.Step(0);
        Near(At(host, 10, 10), 0, 0, 255);
        stage.Width = 100; // a new bitmap: transparent, and the element is narrower
        host.Step(0);
        host.Step(0);
        Near(At(host, 10, 10), 255, 255, 255);
    }

    [Fact]
    public void ShadowsAndCompositingApply()
    {
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.FillStyle = "#00f";
                g.FillRect(0, 0, 60, 60);
                g.GlobalCompositeOperation = CanvasCompositeOperation.DestinationOut;
                g.FillRect(20, 20, 20, 20);
                g.GlobalCompositeOperation = CanvasCompositeOperation.SourceOver;
                g.ShadowColor = "#000";
                g.ShadowOffsetX = 8;
                g.FillStyle = "#f00";
                g.FillRect(100, 10, 20, 20);
            },
        });
        Near(At(host, 10, 10), 0, 0, 255);
        Near(At(host, 30, 30), 255, 255, 255);
        Near(At(host, 124, 20), 0, 0, 0);
        Near(At(host, 110, 20), 255, 0, 0);
    }

    [Fact]
    public void OperatorsThatClearOutsideTheShapeClearThere()
    {
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.FillStyle = "#f00";
                g.FillRect(0, 0, 60, 60);
                g.GlobalCompositeOperation = CanvasCompositeOperation.SourceIn;
                g.FillStyle = "#0f0";
                g.FillRect(40, 40, 60, 60);
                // A rectangle of no size paints nothing and so clears nothing.
                g.FillRect(0, 0, 0, 10);
            },
        });
        Near(At(host, 20, 20), 255, 255, 255);
        Near(At(host, 50, 50), 0, 255, 0);
        Near(At(host, 80, 80), 255, 255, 255);
    }

    [Fact]
    public void AFontThatDoesNotParseLeavesThePreviousOne()
    {
        double wide = 0, after = 0;
        using var host = Open(new CanvasStage
        {
            Draw = g =>
            {
                g.Font = "40px serif";
                wide = g.MeasureText("mmmm").Width;
                g.Font = "nonsense";
                after = g.MeasureText("mmmm").Width;
            },
        });
        Assert.True(wide > 60, "width " + wide);
        Assert.Equal(wide, after);
    }
}
