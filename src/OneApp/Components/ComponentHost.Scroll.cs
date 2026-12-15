using System.Globalization;
using OneRender.Interaction;
using OneUI.Components;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp.Components;

// Programmatic scrolling (change-set protocol 3), done against onerender's layout. Each change runs where it stands in the set: the page
// shows the edits made so far before it answers a box or a scroll range, so an element created earlier in the same set can be scrolled to.
// Behavior is not animated: auto, instant and smooth all jump (the scroll position a script reads straight afterwards is the final one).
// Scroll-into-view with nearest on both axes is the engine's own step. Start, center and end are done here from the border box and the
// container's client box, which does not subtract a classic scrollbar's gutter, so with a bar showing they land up to one bar width
// (15 px) from the gutter-free edge on the axis that carries the bar.
// A bad alignment or offset is data the app supplied: it surfaces as a FormatException, which the caller turns into a rejected change.
// Before the window has made its page there is no layout, and a scroll is dropped, as the DOM drops one for an element without a box.
internal sealed partial class ComponentHost
{
    private void ApplyScroll(in Change c)
    {
        var node = Get(c.Node);
        var page = _page;
        switch (c.Kind)
        {
            case ChangeKind.ScrollIntoView:
                {
                    var block = ParseAlignment(c.Name, "block");
                    var inline = ParseAlignment(c.Value, "inline");
                    if (page is not null && node.Kind == NodeKind.Element && HasBox(page, node))
                    {
                        if (block == ScrollAlignment.Nearest && inline == ScrollAlignment.Nearest)
                        {
                            // The engine's own step knows each container's scrollbar gutters and takes the viewport too.
                            page.ScrollIntoView(page.NodeOf(node));
                        }
                        else
                        {
                            ScrollIntoView(page, node, block, inline);
                        }
                    }

                    _screen?.NoteScrolled();
                    break;
                }

            default:
                {
                    var x = ParseOffset(c.Name);
                    var y = ParseOffset(c.Value);
                    if (page is not null && node.Kind == NodeKind.Element && HasBox(page, node))
                    {
                        var n = page.NodeOf(node);
                        var q = page.Layout;
                        double left = q.ScrollLeft(n), top = q.ScrollTop(n);
                        var by = c.Kind == ChangeKind.ScrollBy;
                        // A null axis stays where it is (scrollTo) or moves by 0 (scrollBy); the page clamps to the scrollable range.
                        page.ScrollElementTo(n, x is null ? left : by ? left + x.Value : x.Value, y is null ? top : by ? top + y.Value : y.Value);
                    }

                    _screen?.NoteScrolled();
                    break;
                }
        }
    }

    // CSSOM View, "scroll an element into view": for each scroll container above the element, innermost first, align the element's border
    // box with the container's scrollport on each axis, clamped; the next container sees the element where the previous scroll left it.
    private static void ScrollIntoView(InteractivePage page, MutableNode element, ScrollAlignment block, ScrollAlignment inline)
    {
        if (!HasBox(page, element))
        {
            return;
        }

        var q = page.Layout;
        for (var a = element.Parent; !a.IsNull && a.Kind == NodeKind.Element; a = a.Parent)
        {
            if (a.Parent.IsNull || a.Parent.Kind != NodeKind.Element)
            {
                break; // the root element is the viewport, handled below
            }

            var n = page.NodeOf(a);
            if (n.IsNull)
            {
                continue;
            }

            // A box that cannot scroll leaves the element where it is; the page also refuses a position on a box that is not a scroll container.
            if (q.ScrollHeight(n) <= q.ClientHeight(n) && q.ScrollWidth(n) <= q.ClientWidth(n))
            {
                continue;
            }

            var box = page.GetBoundingClientRect(a);
            var target = page.GetBoundingClientRect(element);
            double portLeft = box.X + q.ClientLeft(n), portTop = box.Y + q.ClientTop(n);
            double dx = Delta(inline, target.X, target.X + target.Width, portLeft, portLeft + q.ClientWidth(n));
            double dy = Delta(block, target.Y, target.Y + target.Height, portTop, portTop + q.ClientHeight(n));
            if (dx != 0 || dy != 0)
            {
                page.ScrollElementTo(n, q.ScrollLeft(n) + dx, q.ScrollTop(n) + dy);
            }
        }

        // The viewport is the last scroll container; onerender's own step takes it with nearest alignment, so only the document's
        // scroll uses it, and only when the element is still out of view after the containers.
        var vp = page.GetBoundingClientRect(element);
        var root = page.NodeOf(RootElementOf(element));
        if (!root.IsNull && (q.ScrollHeight(root) > q.ClientHeight(root) || q.ScrollWidth(root) > q.ClientWidth(root)))
        {
            double dx = Delta(inline, vp.X, vp.X + vp.Width, 0, q.ClientWidth(root));
            double dy = Delta(block, vp.Y, vp.Y + vp.Height, 0, q.ClientHeight(root));
            if (dx != 0 || dy != 0)
            {
                page.ScrollViewportTo(q.ScrollLeft(root) + dx, q.ScrollTop(root) + dy);
            }
        }
    }

    private static MutableNode RootElementOf(MutableNode n)
    {
        while (!n.Parent.IsNull && n.Parent.Kind == NodeKind.Element)
        {
            n = n.Parent;
        }

        return n;
    }

    // How far the scroll position moves so the element's edges [start, end] meet the scrollport's [portStart, portEnd] (CSSOM View).
    private static double Delta(ScrollAlignment where, double start, double end, double portStart, double portEnd)
    {
        switch (where)
        {
            case ScrollAlignment.Start:
                return start - portStart;
            case ScrollAlignment.End:
                return end - portEnd;
            case ScrollAlignment.Center:
                return (start + end) / 2 - (portStart + portEnd) / 2;
            default:
                {
                    bool startOut = start < portStart, endOut = end > portEnd;
                    double size = end - start, portSize = portEnd - portStart;
                    if (startOut && endOut)
                    {
                        return 0;
                    }

                    if ((startOut && size < portSize) || (endOut && size > portSize))
                    {
                        return start - portStart;
                    }

                    return (startOut && size > portSize) || (endOut && size < portSize) ? end - portEnd : 0;
                }
        }
    }

    private static ScrollAlignment ParseAlignment(string? text, string axis) => text switch
    {
        "start" => ScrollAlignment.Start,
        "center" => ScrollAlignment.Center,
        "end" => ScrollAlignment.End,
        "nearest" => ScrollAlignment.Nearest,
        _ => throw new FormatException($"Scroll {axis} alignment is not start, center, end or nearest."),
    };

    // Invariant decimal text; null leaves the axis alone; a non-finite number counts as 0 (ScrollToOptions normalisation).
    private static double? ParseOffset(string? text)
    {
        if (text is null)
        {
            return null;
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
        {
            throw new FormatException("Scroll offset is not a number.");
        }

        return double.IsFinite(v) ? v : 0;
    }
}
