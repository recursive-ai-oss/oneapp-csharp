using OneUI.Canvas;
using OneUI.Components;

namespace OneApp.Tests;

public partial class CanvasStage
{
    [State]
    public partial int Width { get; set; }

    public CanvasStage() => Width = 200;

    public ElementRef Surface { get; } = new();

    /// <summary>A focusable element in the canvas's fallback content.</summary>
    public ElementRef Button { get; } = new();

    /// <summary>The settings <c>getContext("2d", settings)</c> gets; the first call fixes them.</summary>
    public CanvasContextSettings? Settings { get; set; }

    public Action<CanvasContext2D>? Draw { get; set; }

    protected override void OnMounted() => Redraw();

    public void Redraw()
    {
        if (Draw is { } draw)
        {
            draw(Settings is { } settings ? Surface.GetContext2D(settings) : Surface.GetContext2D());
        }
    }
}
