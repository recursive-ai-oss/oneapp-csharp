using OneApp.Rendering;
using OneUI.Canvas;

namespace OneApp.Components;

// Canvas 2D: components record drawing, the host replays it onto a bitmap per canvas and the page shows the bitmap as the element's content.
internal sealed partial class ComponentHost
{
    private CanvasSurfaces? _canvases;

    /// <summary>The bitmaps of this host's canvases. The fonts are the app's, set by the window before the first canvas draws.</summary>
    internal CanvasSurfaces Canvases => _canvases ??= new CanvasSurfaces();

    /// <inheritdoc/>
    public void SubmitCanvas(CanvasFrame frame)
    {
        if (frame.Node > 0 && frame.Node < _nodes.Count && !_nodes[frame.Node].IsNull)
        {
            Canvases.Submit(frame);
        }
    }

    /// <inheritdoc/>
    public TextMetrics? MeasureText(int node, string text, CanvasTextStyle style) =>
        Canvases.TryGet(node, out var s) ? s.Measure(text, style) : null;

    /// <inheritdoc/>
    public ImageData? GetImageData(int node, int sx, int sy, int sw, int sh)
    {
        if (!Canvases.TryGet(node, out var s) || sw <= 0 || sh <= 0 || (long)sw * sh > 1 << 26)
        {
            return null;
        }

        return new ImageData(s.ToStraight(sx, sy, sw, sh), sw, sh);
    }

    /// <summary>The component node id of a page element, or 0.</summary>
    internal int NodeIdOf(RecursiveAI.OneHtml.Node element)
    {
        if (_page is not { } page)
        {
            return 0;
        }

        try
        {
            return _ids.TryGetValue(page.MutableNodeOf(element).Key, out var id) ? id : 0;
        }
        catch (ArgumentException)
        {
            return 0;
        }
    }

    /// <summary>The attribute of a component node (the address of an <c>img</c>), or null.</summary>
    internal string? AttributeOf(int id, string name) => id > 0 && id < _nodes.Count && !_nodes[id].IsNull ? _nodes[id].GetAttribute(name) : null;
}
