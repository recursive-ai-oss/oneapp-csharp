using OneRender.Interaction;
using RecursiveAI.OneHtml;

namespace OneApp.Accessibility;

/// <summary>
/// The expanded state of a popover invoker. HTML-AAM gives a button that controls a popover (<c>popovertarget</c>, or <c>commandfor</c> with a
/// popover command) <c>expanded</c> true while the popover shows and false while it is hidden. Whether a popover shows is the page's state, not a
/// document attribute, so the tree built from the document alone cannot say.
/// </summary>
internal static class PopoverInvokers
{
    /// <summary>True when <paramref name="element"/> invokes a popover that is showing now; null when it does not, so the tree's own answer stands.</summary>
    internal static bool? ShowingTarget(InteractivePage page, Node element)
    {
        if (element.IsNull || element.LocalName is not ("button" or "input"))
        {
            return null;
        }

        var id = element.GetAttribute("popovertarget");
        if (id is null && element.GetAttribute("commandfor") is { } commandFor
            && element.GetAttribute("command")?.Trim().ToLowerInvariant() is "toggle-popover" or "show-popover" or "hide-popover")
        {
            id = commandFor;
        }

        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        var target = page.Page.Document.GetElementById(id);
        return !target.IsNull && target.GetAttribute("popover") is not null && page.IsPopoverShowing(target) ? true : null;
    }
}
