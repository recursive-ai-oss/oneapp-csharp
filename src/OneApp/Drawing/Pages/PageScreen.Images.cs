using OneRender.Tree;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp.Rendering;

// Pictures a page names by address: where relative addresses start, picking from srcset, load and error events, and laying out again when a
// picture that was still on its way arrives.
internal sealed partial class PageScreen
{
    private BaseImageSource? _resolving;
    private PageDocuments? _documents;

    // The engine's resource lookups: image sizes and the documents of nested frames. A new page gets a new set, so documents are asked for again.
    private IResourceResolver MakeResolver()
    {
        _documents?.Stop();
        var sizes = PageImageSource is { } known ? new PageImageSizes(known) : null;
        var files = StylesheetSource.For(_options.BaseUrl, null).Bytes;
        return _documents = new PageDocuments(sizes, _options.BaseUrl, files, _options.Documents, _options.Images?.Loader.Post, ImagesArrived);
    }
    private string? _documentBase;
    private readonly Dictionary<ulong, ImageEventState> _imageStates = [];
    private int _unannounced;
    private bool _announcing;

    private sealed class ImageEventState(MutableNode node, string address)
    {
        public MutableNode Node { get; } = node;

        public string Address { get; } = address;

        public bool Announced { get; set; }
    }

    /// <summary>
    /// The address relative references in the page start from: the window's base address, moved by the page's <c>&lt;base href&gt;</c> (HTML, "document base URL").
    /// </summary>
    private string? DocumentBase() => _documentBase ?? _options.BaseUrl;

    /// <summary>Reads <c>&lt;base href&gt;</c> from a document the page is about to be made from.</summary>
    private void ReadBase(MutableDocument document)
    {
        string? href = null;
        var html = document.DocumentElement;
        if (!html.IsNull)
        {
            foreach (var head in html.Children)
            {
                if (head.Kind != NodeKind.Element || head.LocalName != "head")
                {
                    continue;
                }

                foreach (var b in head.Children)
                {
                    if (b.Kind == NodeKind.Element && b.LocalName == "base" && b.GetAttribute("href") is { } h && !string.IsNullOrWhiteSpace(h))
                    {
                        href = h.Trim();
                        break;
                    }
                }

                break;
            }
        }

        _documentBase = href is null ? null : OneRender.ResourceAddress.Resolve(_options.BaseUrl, href);
    }

    private IImageSource? WrapImages(IImageSource? chain)
    {
        if (chain is null || _options.Images is not { } own)
        {
            return chain;
        }

        return _resolving ??= new BaseImageSource(chain, own, own.Loader, DocumentBase, () => (_scale > 0 ? _width / (double)_scale : 0, _scale > 0 ? _height / (double)_scale : 0, _scale > 0 ? _scale : 1));
    }

    /// <summary>The status of the picture at an address, as the page asks for it.</summary>
    internal ImageStatus ImageStatus(string address) =>
        _resolving is { } r ? r.Status(address) : PageImageSource is { } s && s.TryGetImage(address, out _) ? Rendering.ImageStatus.Loaded : Rendering.ImageStatus.Failed;

    /// <summary>A picture that was on its way arrived, or failed: the page asks for its pictures again and lays out with their sizes.</summary>
    internal void ImagesArrived()
    {
        _changed = true;
        if (Interactive is not { } page || Draw is null)
        {
            return;
        }

        if (_documents is { TakeArrived: true })
        {
            // Two revisions: the engine compares the address text, so a trailing mark (a fragment, which it strips before asking) makes it make the frame again, and the old text is restored.
            var frames = new List<(MutableNode Node, string Name, string Address)>();
            CollectFrames(page.EventDocument.DocumentElement, frames);
            foreach (var (node, name, address) in frames)
            {
                node.SetAttribute(name, address + "#");
            }

            Apply(page.Flush());
            foreach (var (node, name, address) in frames)
            {
                node.SetAttribute(name, address);
            }
        }

        Apply(page.ImageAvailable());
    }

    // The engine keeps a frame whose document was missing as missing while the element's address and size stay (it never asks again). A network
    // document that arrives later has to change the element's address text.
    private static void CollectFrames(MutableNode node, List<(MutableNode, string, string)> frames)
    {
        if (node.IsNull)
        {
            return;
        }

        if (node.Kind == NodeKind.Element && node.LocalName is "iframe" or "object" or "embed")
        {
            var name = node.LocalName == "object" ? "data" : "src";
            if (node.GetAttribute(name) is { Length: > 0 } address && !address.Contains('#', StringComparison.Ordinal))
            {
                frames.Add((node, name, address));
            }
        }

        foreach (var child in node.Children)
        {
            CollectFrames(child, frames);
        }
    }

    /// <summary>
    /// Fires <c>load</c> at each <c>img</c> whose picture is there and <c>error</c> at each whose picture cannot be had (HTML, "update the image data"), once
    /// per address the element shows. Nothing fires while the picture is still coming.
    /// </summary>
    private void AnnounceImages()
    {
        if (_announcing || _resolving is not { } source || Interactive is not { } page)
        {
            return;
        }

        _announcing = true;
        try
        {
            var dispatched = 0;
            for (var round = 0; round < 8; round++)
            {
                if (source.HasScan)
                {
                    foreach (var (element, address) in source.TakeScan())
                    {
                        MutableNode node;
                        try
                        {
                            node = page.MutableNodeOf(element);
                        }
                        catch (ArgumentException)
                        {
                            continue;
                        }

                        if (node.IsNull)
                        {
                            continue;
                        }

                        if (!_imageStates.TryGetValue(node.Key, out var state) || state.Address != address)
                        {
                            if (state is { Announced: false })
                            {
                                _unannounced--;
                            }

                            _imageStates[node.Key] = new ImageEventState(node, address);
                            _unannounced++;
                        }
                    }
                }

                if (_unannounced == 0)
                {
                    break;
                }

                var sent = 0;
                foreach (var (key, state) in _imageStates.ToArray())
                {
                    if (state.Announced)
                    {
                        continue;
                    }

                    var status = source.Status(state.Address);
                    if (status == Rendering.ImageStatus.Pending)
                    {
                        continue;
                    }

                    state.Announced = true;
                    _unannounced--;
                    var node = state.Node;
                    if (node.IsNull || node.IsStale)
                    {
                        _imageStates.Remove(key);
                        continue;
                    }

                    var type = status == Rendering.ImageStatus.Loaded ? "load" : "error";
                    if (_components?.NodeIdOf(node) is > 0 and var id)
                    {
                        // A component's element: the page's window-level listeners never see load (DOM, "get the parent" of a document), so the component host
                        // hands the event to the component the element belongs to, as it does for other events.
                        _components.Raise(new OneUI.Components.DomEvent(type) { Target = id }, bubbles: false);
                    }
                    else
                    {
                        var target = page.NodeOfEventNode(node);
                        if (target.IsNull)
                        {
                            continue;
                        }

                        // The event does not bubble (HTML, "fire an event named load at the img").
                        page.Events.Dispatch(new DomEvent(type, bubbles: false, cancelable: false), EventTarget.Of(target));
                    }

                    sent++;
                }

                if (sent == 0)
                {
                    break;
                }

                dispatched += sent;
                // What the handlers did (a component changing state) shows now, and may add images that ask in turn.
                Apply(InputOutcome.None);
            }

            if (dispatched == 0 && _imageStates.Count > 64)
            {
                foreach (var (key, _) in _imageStates.ToArray())
                {
                    if (_imageStates[key].Node.IsStale)
                    {
                        _imageStates.Remove(key);
                    }
                }
            }
        }
        finally
        {
            _announcing = false;
        }
    }
}
