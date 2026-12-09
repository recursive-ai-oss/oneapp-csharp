using OneRender.Interaction;
using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp.Rendering;

/// <summary>
/// Finds the boxes that scroll on screen and hold more than they show. On paper nothing scrolls, so such a box has to grow to its content, and so does
/// every box around it that was given a fixed height (an app shell of <c>height: 100vh</c> whose middle scrolls). Boxes that clip on purpose
/// (<c>overflow: hidden</c>: a truncated title, a line clamp) are left as they are.
/// </summary>
internal static class PdfGrowth
{
    /// <summary>The keys of the document nodes that must grow.</summary>
    /// <param name="page">The page that shows the document, laid out.</param>
    /// <param name="root">The element being exported, or the null node for the whole page.</param>
    public static HashSet<ulong> Find(InteractivePage page, MutableNode root)
    {
        var grow = new HashSet<ulong>();
        var start = root.IsNull ? page.Page.Document.Root : page.NodeOf(root);
        if (start.IsNull)
        {
            return grow;
        }

        var q = page.Layout;
        var visit = new Stack<Node>();
        visit.Push(start);
        while (visit.Count > 0)
        {
            var el = visit.Pop();
            if (el.Kind is not (NodeKind.Element or NodeKind.Document) || el.LocalName is "script" or "style" or "head" or "template")
            {
                continue;
            }

            for (var c = el.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                visit.Push(c);
            }

            if (el.Kind != NodeKind.Element)
            {
                continue;
            }

            if (el.LocalName is "html" or "body")
            {
                continue;
            }

            var styled = page.Page.Styled.FindBySource(el.Index);
            if (!styled.IsValid)
            {
                continue;
            }

            var box = page.Page.Boxes.PrincipalBox(styled);
            if (box.IsNull)
            {
                continue;
            }

            var fragment = page.Page.Fragments.FragmentOf(box);
            var overflowY = ComputedStyleSerializer.Get(styled, "overflow-y", fragment);
            if (overflowY is not ("auto" or "scroll") || q.ScrollHeight(el) <= q.ClientHeight(el) + 1)
            {
                continue;
            }

            for (var m = page.MutableNodeOf(el); !m.IsNull && m.Kind == RecursiveAI.OneHtml.NodeKind.Element; m = m.Parent)
            {
                if (!grow.Add(m.Key))
                {
                    break;
                }
            }
        }

        return grow;
    }
}
