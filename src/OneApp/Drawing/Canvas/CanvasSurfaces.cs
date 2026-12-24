using OneRender.Image;
using OneRender.Painting;
using OneUI.Canvas;
using RecursiveAI.OneHtml;

namespace OneApp.Rendering;

/// <summary>
/// The canvases of one component host: a bitmap per canvas element, drawn by replaying the commands components record. The page shows them through
/// <see cref="CanvasImages"/>.
/// </summary>
internal sealed class CanvasSurfaces : ICanvasEnvironment
{
    /// <summary>A canvas bitmap's handle is its node id with this bit set. An app's image source may use the same numbers, so only the handles handed out here are canvases.</summary>
    public const int HandleBase = 0x4000_0000;

    private readonly Dictionary<int, CanvasSurface> _byNode = [];
    private readonly HashSet<int> _issued = [];

    /// <summary>Finds the component node id of a page element; 0 for none.</summary>
    public Func<Node, int>? NodeOf { get; set; }

    /// <summary>The picture behind an <c>img</c> element or address, from the page's image set; null when there is none.</summary>
    public Func<int, string?, PixelImage?>? Pictures { get; set; }

    /// <summary>Called after a canvas changed: its node id, and whether its size changed, which needs the page to lay out again.</summary>
    public Action<int, bool>? Changed { get; set; }

    /// <summary>The page's font provider text is drawn with; set before components mount, so what they draw as they mount has fonts.</summary>
    public OneRender.Text.TextFontProvider? TextFonts { get; set; }

    /// <summary>Whether a node has keyboard focus; set by the host that knows the document.</summary>
    public Func<int, bool>? Focused { get; set; }

    /// <summary>The language of a node (its own or inherited); set by the host that knows the document.</summary>
    public Func<int, string?>? Language { get; set; }

    /// <summary>Whether a node is right to left; set by the host that knows the document.</summary>
    public Func<int, bool>? RightToLeft { get; set; }

    public bool IsRightToLeft(int node) => RightToLeft?.Invoke(node) ?? false;

    public bool IsFocused(int node) => Focused?.Invoke(node) ?? false;

    public string? LanguageOf(int node) => Language?.Invoke(node);

    public bool TryGet(int node, out CanvasSurface surface) => _byNode.TryGetValue(node, out surface!);

    public void Forget(int node)
    {
        _byNode.Remove(node);
        _issued.Remove(HandleBase | node);
    }

    /// <summary>Whether a handle is one <see cref="TryGetCanvas"/> handed out for a canvas that is still there.</summary>
    public bool Issued(ImageHandle handle) => _issued.Contains(handle.Value);

    /// <summary>Reports every canvas as resized, so a page made after they drew lays out with them.</summary>
    public void AnnounceAll()
    {
        foreach (var node in _byNode.Keys.ToArray())
        {
            Changed?.Invoke(node, true);
        }
    }

    /// <summary>Makes the bitmap of a canvas that nothing drew on yet, because something asked for its pixels.</summary>
    public CanvasSurface Create(int node, int width, int height, bool opaque)
    {
        var surface = _byNode[node] = new CanvasSurface(this, node, width, height, opaque);
        Changed?.Invoke(node, true);
        return surface;
    }

    public void Submit(CanvasFrame frame)
    {
        var resized = false;
        if (!_byNode.TryGetValue(frame.Node, out var surface))
        {
            if (!frame.Reset)
            {
                return;
            }

            _byNode[frame.Node] = surface = new CanvasSurface(this, frame.Node, frame.Width, frame.Height, !frame.Settings.Alpha);
            resized = true;
        }
        else if (frame.Reset && (surface.Width != frame.Width || surface.Height != frame.Height))
        {
            resized = true;
        }

        surface.Replay(frame);
        Changed?.Invoke(frame.Node, resized);
    }

    public PixelImage? Resolve(CanvasImageSource source)
    {
        switch (source.Kind)
        {
            case CanvasImageSourceKind.Pixels when source.Data is { } d:
                return new PixelImage(d.Width, d.Height, d.Data);
            case CanvasImageSourceKind.Element:
                if (_byNode.TryGetValue(source.Node, out var other))
                {
                    return new PixelImage(other.Width, other.Height, other.ToStraight(0, 0, other.Width, other.Height));
                }

                return Pictures?.Invoke(source.Node, null);
            case CanvasImageSourceKind.Url when source.Url is { } url:
                return Pictures?.Invoke(0, url);
            default:
                return null;
        }
    }

    /// <summary>The handle for a page element that is a canvas this set draws.</summary>
    public bool TryGetCanvas(Node element, out ImageInfo image)
    {
        image = default;
        var id = NodeOf?.Invoke(element) ?? 0;
        if (id == 0 || !_byNode.TryGetValue(id, out var s) || s.Width == 0)
        {
            return false;
        }

        _issued.Add(HandleBase | id);
        image = new ImageInfo(new ImageHandle(HandleBase | id), s.Width, s.Height);
        return true;
    }

    public RgbaImage? Resolve(ImageHandle handle)
    {
        return Issued(handle) && _byNode.TryGetValue(handle.Value & ~HandleBase, out var s) && s.Width > 0 ? new RgbaImage(s.Width, s.Height, s.ToStraight(0, 0, s.Width, s.Height)) : null;
    }
}

/// <summary>The image source a component window's page asks: the canvases the components draw, then the app's own source.</summary>
internal sealed class CanvasImages(CanvasSurfaces canvases, IImageSource? app) : IImageSource, IImageResolver
{
    public bool TryGetImage(string address, out ImageInfo image)
    {
        image = default;
        return app is not null && app.TryGetImage(address, out image);
    }

    public bool TryGetImage(string address, bool storedOrientation, out ImageInfo image)
    {
        image = default;
        return app is not null && app.TryGetImage(address, storedOrientation, out image);
    }

    public bool TryGetImageRatio(string address, out double ratio)
    {
        ratio = 0;
        return app is not null && app.TryGetImageRatio(address, out ratio);
    }

    public bool TryGetElementSource(Node element, out string address)
    {
        address = string.Empty;
        return app is not null && app.TryGetElementSource(element, out address);
    }

    public bool TryGetCanvas(Node element, out ImageInfo image) =>
        canvases.TryGetCanvas(element, out image) || (app is not null && app.TryGetCanvas(element, out image));

    public RgbaImage? Resolve(ImageHandle handle) =>
        canvases.Issued(handle) ? canvases.Resolve(handle) : (app as IImageResolver)?.Resolve(handle);
}
