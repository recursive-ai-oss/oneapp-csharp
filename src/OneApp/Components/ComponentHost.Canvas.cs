using OneApp.Rendering;
using OneUI.Canvas;

namespace OneApp.Components;

// Canvas 2D: components record drawing, the host replays it onto a bitmap per canvas and the page shows the bitmap as the element's content.
internal sealed partial class ComponentHost
{
    private CanvasSurfaces? _canvases;

    /// <summary>The bitmaps of this host's canvases. The fonts are the app's, set by the window before the first canvas draws.</summary>
    internal CanvasSurfaces Canvases => _canvases ??= new CanvasSurfaces { Focused = id => id != 0 && GetActiveElement() == id, Language = LanguageOf, RightToLeft = IsRightToLeft };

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
        if (sw <= 0 || sh <= 0 || (long)sw * sh > 1 << 26 || !TryCanvas(node, out var s))
        {
            return null;
        }

        return new ImageData(s.ToStraight(sx, sy, sw, sh), sw, sh);
    }

    // A focus request for an element inside a canvas: remembered together with what the engine had focused at that moment.
    private int _canvasFocus;
    private int _canvasFocusSeenOver;

    private void NoteCanvasFocus(int node)
    {
        _canvasFocus = 0;
        if (node <= 0 || node >= _nodes.Count || _nodes[node].IsNull)
        {
            return;
        }

        for (var a = _nodes[node].Parent; !a.IsNull; a = a.Parent)
        {
            if (a.LocalName == "canvas")
            {
                _canvasFocus = node;
                _canvasFocusSeenOver = _page?.FocusedMutableNode is { IsStale: false } f && _ids.TryGetValue(f.Key, out var seen) ? seen : 0;
                return;
            }
        }
    }

    // The canvas's bitmap. A canvas nothing was drawn on has none yet; reading it (HTML Standard: a new bitmap is transparent black) makes it.
    private bool TryCanvas(int node, out CanvasSurface surface)
    {
        if (Canvases.TryGet(node, out surface!))
        {
            return true;
        }

        if (node <= 0 || node >= _nodes.Count || _nodes[node].IsNull || _nodes[node].LocalName != "canvas")
        {
            return false;
        }

        var width = BitmapSide(_nodes[node].GetAttribute("width"), 300);
        var height = BitmapSide(_nodes[node].GetAttribute("height"), 150);
        var opaque = !Context.GetCanvas2D(node).GetContextAttributes().Alpha;
        surface = Canvases.Create(node, width, height, opaque);
        return true;
    }

    private static int BitmapSide(string? attribute, int fallback) =>
        int.TryParse(attribute?.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var v) && v <= 1 << 15 ? v : fallback;

    // The dir of the node or of its nearest ancestor that has one.
    private bool IsRightToLeft(int id)
    {
        if (id <= 0 || id >= _nodes.Count)
        {
            return false;
        }

        for (var n = _nodes[id]; !n.IsNull; n = n.Parent)
        {
            if (n.GetAttribute("dir") is { Length: > 0 } dir && !dir.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                return dir.Equals("rtl", StringComparison.OrdinalIgnoreCase);
            }
        }

        return false;
    }

    // The lang of the node or of its nearest ancestor that has one.
    private string? LanguageOf(int id)
    {
        if (id <= 0 || id >= _nodes.Count)
        {
            return null;
        }

        for (var n = _nodes[id]; !n.IsNull; n = n.Parent)
        {
            if (n.GetAttribute("lang") is { Length: > 0 } lang)
            {
                return lang;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public Task<string?> ToDataUrlAsync(int node, string type, double? quality)
    {
        if (!TryCanvas(node, out var s) || s.Width == 0)
        {
            return Task.FromResult<string?>(null);
        }

        var blob = CanvasEncoder.Encode(s, type, quality);
        return Task.FromResult<string?>("data:" + blob.Type + ";base64," + System.Convert.ToBase64String(blob.Data));
    }

    /// <inheritdoc/>
    public Task<CanvasBlob?> ToBlobAsync(int node, string type, double? quality) =>
        Task.FromResult<CanvasBlob?>(TryCanvas(node, out var s) && s.Width > 0 ? CanvasEncoder.Encode(s, type, quality) : null);

    /// <summary>
    /// The box a canvas gave an element in its fallback content with <c>drawFocusIfNeeded</c>, in the page's CSS pixels: the ring's bounds in
    /// bitmap pixels, placed on the canvas's own box. False when the element is not inside a canvas or no ring was drawn for it.
    /// </summary>
    internal bool TryFocusRingBox(RecursiveAI.OneHtml.Node element, out (double X, double Y, double Width, double Height) box) =>
        TryFocusRingBox(NodeIdOf(element), out box);

    /// <inheritdoc cref="TryFocusRingBox(RecursiveAI.OneHtml.Node, out ValueTuple{double, double, double, double})"/>
    internal bool TryFocusRingBox(int id, out (double X, double Y, double Width, double Height) box)
    {
        box = default;
        if (id <= 0 || id >= _nodes.Count || _nodes[id].IsNull)
        {
            return false;
        }

        for (var a = _nodes[id].Parent; !a.IsNull; a = a.Parent)
        {
            if (a.LocalName != "canvas" || !_ids.TryGetValue(a.Key, out var canvas) || !Canvases.TryGet(canvas, out var surface) || surface.Width == 0)
            {
                continue;
            }

            if (Context.GetCanvas2D(canvas).GetFocusRingBounds(id) is not { } ring || GetBoundingClientRect(canvas) is not { } at)
            {
                return false;
            }

            var kx = at.Width / surface.Width;
            var ky = at.Height / surface.Height;
            box = (at.X + (ring.X * kx), at.Y + (ring.Y * ky), ring.Width * kx, ring.Height * ky);
            return true;
        }

        return false;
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
