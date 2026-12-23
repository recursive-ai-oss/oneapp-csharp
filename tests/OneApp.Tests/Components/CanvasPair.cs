using OneUI.Canvas;
using OneUI.Components;

namespace OneApp.Tests;

/// <summary>Two canvases and a button whose handler draws on both: a handler is one commit, as in an app.</summary>
public partial class CanvasPair
{
    public ElementRef Source { get; } = new();

    public ElementRef Target { get; } = new();

    public Action<CanvasContext2D, CanvasContext2D>? Draw { get; set; }

    private void Run() => Draw!(Source.GetContext2D(), Target.GetContext2D());
}
