using OnePlatform;
using OneUI.Canvas;

namespace OneApp.Tests;

/// <summary>A canvas drawn into a canvas in one handler holds what the source had at that call, whatever is drawn on the source afterwards.</summary>
public sealed class CanvasIntoCanvasTests
{
    private const string Red = "255,0,0";
    private const string Blue = "0,0,255";

    // Runs the handler by a click and reads a pixel of the source (top canvas) and one of the target (below it).
    private static (string Source, string Target) Click(Action<CanvasContext2D, CanvasContext2D, CanvasImageSource, CanvasImageSource> draw, int sourceX = 5, int targetX = 5)
    {
        var pair = new CanvasPair();
        pair.Draw = (source, target) => draw(source, target, CanvasImageSource.FromElement(pair.Source), CanvasImageSource.FromElement(pair.Target));
        using var host = AppHost.Create(new AppOptions(pair) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 240, Height = 160 });
        host.Step(0);
        host.Step(0);
        var id = host.MainWindow.Window.Id;
        host.Platform.Injector.PointerMove(id, 20, 120);
        host.Platform.Injector.PointerButton(id, MouseButton.Left, true);
        host.Platform.Injector.PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        host.Step(0);
        var frame = host.CaptureRasterized();
        string At(int x, int y)
        {
            var i = ((y * frame.Width) + x) * 4;
            return $"{frame.Rgba[i]},{frame.Rgba[i + 1]},{frame.Rgba[i + 2]}";
        }

        return (At(sourceX, 5), At(targetX, 55));
    }

    private static void Fill(CanvasContext2D g, string color, int x = 0)
    {
        g.FillStyle = color;
        g.FillRect(x, 0, 20, 20);
    }

    [Fact]
    public void DrawImageHoldsTheSourceAsItWasAtTheCall()
    {
        var got = Click((source, target, sourceImage, targetImage) =>
        {
            Fill(target, "#0f0", 60);
            Fill(source, "#f00");
            target.DrawImage(sourceImage, 0, 0);
            Fill(source, "#00f");
        });
        Assert.Equal((Blue, Red), got);
    }

    [Fact]
    public void APatternFillHoldsTheSourceAsItWasAtTheCall()
    {
        var got = Click((source, target, sourceImage, targetImage) =>
        {
            Fill(target, "#0f0", 60);
            Fill(source, "#f00");
            target.FillStyle = new CanvasPattern(sourceImage, CanvasRepetition.NoRepeat);
            target.FillRect(0, 0, 20, 20);
            Fill(source, "#00f");
        });
        Assert.Equal((Blue, Red), got);
    }

    [Fact]
    public void APatternKeepsTheSourceAsItWasWhenTheStyleWasSet()
    {
        var got = Click((source, target, sourceImage, targetImage) =>
        {
            Fill(target, "#0f0", 60);
            Fill(source, "#f00");
            target.FillStyle = new CanvasPattern(sourceImage, CanvasRepetition.NoRepeat);
            Fill(source, "#00f");
            target.FillRect(0, 0, 20, 20);
        });
        Assert.Equal((Blue, Red), got);
    }

    [Fact]
    public void ACanvasDrawnIntoItselfCopiesWhatItHeldAtTheCall()
    {
        var got = Click((source, target, sourceImage, targetImage) =>
        {
            Fill(target, "#f00");
            target.DrawImage(targetImage, 40, 0);
            Fill(target, "#00f");
        }, targetX: 45);
        Assert.Equal(("255,255,255", Red), got);
    }
}
