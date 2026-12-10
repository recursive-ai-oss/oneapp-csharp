using OneUI.Canvas;
using OneUI.Components;

namespace OneApp.Tests;

public partial class CanvasStage
{
    [State]
    public partial int Width { get; set; }

    public CanvasStage() => Width = 200;

    public ElementRef Surface { get; } = new();

    public Action<CanvasContext2D>? Draw { get; set; }

    protected override void OnMounted() => Redraw();

    public void Redraw()
    {
        if (Draw is { } draw)
        {
            draw(Surface.GetContext2D());
        }
    }
}
