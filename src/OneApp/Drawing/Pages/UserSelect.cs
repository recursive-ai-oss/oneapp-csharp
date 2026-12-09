using OneRender.Interaction;
using OneRender.Style;
using RecursiveAI.OneHtml;

namespace OneApp.Rendering;

/// <summary>The used value of the CSS <c>user-select</c> property (CSS UI 4 §6.1) of an element.</summary>
internal enum UserSelect : byte
{
    /// <summary>The text is selectable (the used value of <c>auto</c> for ordinary text).</summary>
    Text,

    /// <summary>The element's text is not selectable and is left out of selections and copies.</summary>
    None,

    /// <summary>A click or drag into the element selects all of it.</summary>
    All,

    /// <summary>Selectable, but a selection that starts inside stays inside.</summary>
    Contain,
}

/// <summary>
/// Where the page's text selection asks whether an element's text can be selected: the engine's used <c>user-select</c> (CSS UI 4 §6.1), which has
/// already resolved <c>auto</c> from the parent and applied the user agent rules. This is the one place that reads it.
/// </summary>
internal static class UserSelectResolver
{
    /// <summary>The used <c>user-select</c> of an element.</summary>
    /// <param name="page">The page the element belongs to.</param>
    /// <param name="element">The element; for a text node, pass its parent.</param>
    public static UserSelect Used(InteractivePage page, Node element) => page.Layout.GetUsedUserSelect(element) switch
    {
        UserSelectKind.None => UserSelect.None,
        UserSelectKind.All => UserSelect.All,
        UserSelectKind.Contain => UserSelect.Contain,
        _ => UserSelect.Text,
    };

    /// <summary>Whether a press on this tag belongs to a form control, which keeps its own selection and focus.</summary>
    internal static bool IsControl(string localName) =>
        localName is "select" or "option" or "optgroup" or "input" or "textarea" or "button" or "meter" or "progress";

    /// <summary>
    /// Whether this tag holds the internals of a form control rather than page text (a text area's initial value, a select's options): never part
    /// of a page selection or copy.
    /// </summary>
    internal static bool HoldsControlInternals(string localName) =>
        localName is "select" or "option" or "optgroup" or "input" or "textarea" or "meter" or "progress";
}
