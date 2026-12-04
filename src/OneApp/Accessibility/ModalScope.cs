using OneRender.Interaction;
using RecursiveAI.OneHtml.Accessibility;

namespace OneApp.Accessibility;

/// <summary>
/// WAI-ARIA 1.2 <c>aria-modal</c>: while a dialog or alert dialog that declares itself modal is shown, what is outside it is not
/// available to assistive technology. Every accessibility bridge (AT-SPI, UI Automation, NSAccessibility, UIAccessibility, Android) and the
/// harness's <c>a11y</c> verb read the page through this, so they all agree on what a modal leaves visible.
/// </summary>
internal static class ModalScope
{
    /// <summary>
    /// The modal dialog the tree is limited to, or <see langword="null"/> when none is open. With several (a dialog opened from a dialog) the last
    /// one in document order wins, which is the one opened on top. A dialog the tree ignores (hidden, <c>display: none</c>) is not open.
    /// </summary>
    public static AxNode? Find(AccessibilityTree tree, InteractivePage page)
    {
        AxNode? found = null;
        Visit(tree.Root, page, ref found, 0);
        return found;
    }

    /// <summary>The children to expose under the tree's root: just the open modal dialog, else everything.</summary>
    public static IReadOnlyList<AxNode> RootChildren(AccessibilityTree tree, InteractivePage page) =>
        Find(tree, page) is { } modal ? [modal] : tree.Root.Children;

    private static void Visit(AxNode node, InteractivePage page, ref AxNode? found, int depth)
    {
        if (depth > 256)
        {
            return; // a pathological document must not overflow the stack
        }

        if (node.Kind == AxNodeKind.Element && !node.IsIgnored && node.Role is "dialog" or "alertdialog"
            && !node.DomNode.IsNull && page.GetAttribute(node.DomNode, "aria-modal") == "true")
        {
            found = node;
        }

        foreach (var child in node.Children)
        {
            Visit(child, page, ref found, depth + 1);
        }
    }
}
