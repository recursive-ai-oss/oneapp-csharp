using OneRender.Layout;
using OneUI.Components;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp.Components;

// The layout and focus questions components ask (IDocumentQueries), answered from onerender's CSSOM View queries and focus order. Every
// call shows the document's pending edits first (the page does that itself), so a node created in the last commit has its box.
internal sealed partial class ComponentHost
{
    private static DomRect ToRect(Rect r) => new(r.X, r.Y, r.Width, r.Height);

    /// <inheritdoc/>
    /// <remarks>Before the window has made its page (the first frame) the viewport is 0 by 0.</remarks>
    public DomSize GetViewportSize() => _page is { } p ? new DomSize(p.ViewportWidth, p.ViewportHeight) : default;

    /// <inheritdoc/>
    public DomRect? GetBoundingClientRect(int node)
    {
        if (!TryElement(node, out var m, out var page) || !HasBox(page, m))
        {
            return null;
        }

        return ToRect(page.GetBoundingClientRect(m));
    }

    /// <inheritdoc/>
    public ScrollMetrics? GetScrollMetrics(int node)
    {
        if (!TryElement(node, out var m, out var page) || !HasBox(page, m))
        {
            return null;
        }

        var n = page.NodeOf(m);
        var q = page.Layout;
        return new ScrollMetrics(q.ScrollLeft(n), q.ScrollTop(n), q.ScrollWidth(n), q.ScrollHeight(n), q.ClientWidth(n), q.ClientHeight(n));
    }

    /// <inheritdoc/>
    public IReadOnlyList<int> GetTabbableNodes(int root)
    {
        if (!TryElement(root, out var r, out var page))
        {
            return [];
        }

        // Unlike the page's other queries, its tab order does not show pending edits by itself.
        if (page.HasPendingChanges)
        {
            page.Flush();
        }

        // The page's sequential navigation order (HTML: positive tabindex first, then tree order; no negative tabindex, disabled, hidden
        // or inert elements) filtered to the subtree keeps its relative order.
        var result = new List<int>();
        foreach (var n in page.GetTabOrder())
        {
            var m = page.MutableNodeOf(n);
            if (!m.Equals(r) && _ids.TryGetValue(m.Key, out var id) && IsInside(r, m))
            {
                result.Add(id);
            }
        }

        return result;
    }

    /// <inheritdoc/>
    public int GetActiveElement()
    {
        // A focus request from the last commit is applied when the commit is settled; show it as the DOM's synchronous focus() would.
        Settle();
        if (_page is not { } page)
        {
            return _canvasFocus; // a component asked for focus while it mounted, before the page exists
        }

        var current = page.FocusedMutableNode is { IsStale: false } focused && _ids.TryGetValue(focused.Key, out var known) ? known : 0;
        if (_canvasFocus != 0)
        {
            // The engine does not render a canvas's fallback content, so it cannot focus it; the element the page asked to focus holds focus
            // until the engine's own focus moves somewhere else.
            if (current == _canvasFocusSeenOver)
            {
                return _canvasFocus;
            }

            _canvasFocus = 0;
        }

        return current;
    }

    /// <inheritdoc/>
    public bool Contains(int ancestor, int node) =>
        TryNode(ancestor, out var a) && TryNode(node, out var n) && IsInside(a, n);

    /// <inheritdoc/>
    public bool IsInert(int node)
    {
        if (!TryNode(node, out var n))
        {
            return false;
        }

        for (var a = n; !a.IsNull; a = a.Parent)
        {
            if (a.Kind == NodeKind.Element && a.HasAttribute("inert"))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public ElementState? GetElementState(int node)
    {
        // Commands from the last commit run first, so the answer shows what they did.
        Settle();
        if (!TryNode(node, out var n))
        {
            return new ElementState(Connected: false);
        }

        var connected = !_body.IsNull && IsInside(_body, n);
        if (n.Kind != NodeKind.Element)
        {
            return new ElementState(connected);
        }

        var isDialog = n.LocalName == "dialog";
        var popover = n.GetAttribute("popover");
        return new ElementState(
            connected,
            isDialog,
            isDialog && n.HasAttribute("open"),
            isDialog && _page is not null && _page.IsModalElement(_page.NodeOf(n)),
            popover is null ? null : popover.ToLowerInvariant() is "manual" or "hint" ? popover.ToLowerInvariant() : "auto",
            popover is not null && IsShowing(n),
            isDialog ? ReturnValueOf(n) : "",
            _fullscreenActive && _fullscreenNode.Key == n.Key);
    }

    private bool TryNode(int id, out MutableNode node)
    {
        node = default;
        if (id <= 0 || id >= _nodes.Count || _nodes[id].IsNull || _nodes[id].IsStale)
        {
            return false;
        }

        node = _nodes[id];
        return true;
    }

    /// <summary>The document node of an element a component bound, or false when the id is 0, unknown or the element was removed.</summary>
    internal bool TryGetNode(int id, out MutableNode node) => TryNode(id, out node) && node.Kind == NodeKind.Element;

    private bool TryElement(int id, out MutableNode node, out OneRender.Interaction.InteractivePage page)
    {
        page = _page!;
        node = default;
        return _page is not null && TryNode(id, out node) && node.Kind == NodeKind.Element;
    }

    // An element has a box when it is attached and rendered (not display: none); the page answers that with its client rectangles.
    private static bool HasBox(OneRender.Interaction.InteractivePage page, MutableNode m)
    {
        var n = page.NodeOf(m);
        if (n.IsNull)
        {
            return false;
        }

        Span<Rect> one = stackalloc Rect[1];
        return page.Layout.GetClientRects(n, one) > 0;
    }

    private static bool IsInside(MutableNode ancestor, MutableNode node)
    {
        for (var a = node; !a.IsNull; a = a.Parent)
        {
            if (a.Equals(ancestor))
            {
                return true;
            }
        }

        return false;
    }
}
