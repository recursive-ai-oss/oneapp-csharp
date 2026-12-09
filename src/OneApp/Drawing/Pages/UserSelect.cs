using OneRender.Interaction;
using RecursiveAI.OneHtml;

namespace OneApp.Rendering;

/// <summary>The used value of the CSS <c>user-select</c> property (CSS UI 4 §6.1) of an element.</summary>
internal enum UserSelect : byte
{
    /// <summary>Selectable like ordinary text, as <c>text</c> (the used value of <c>auto</c> for text).</summary>
    Auto,

    /// <summary>The element's text is not selectable and is left out of selections and copies.</summary>
    None,

    /// <summary>The text is selectable.</summary>
    Text,

    /// <summary>A click or drag into the element selects all of it.</summary>
    All,

    /// <summary>Selectable, but a selection that starts inside stays inside.</summary>
    Contain,
}

/// <summary>
/// Where the page's text selection asks whether an element's text can be selected. This is the one place that knows how the value is found, so
/// that moving to the engine's computed value later changes this method and nothing else.
/// </summary>
/// <remarks>
/// The engine does not expose a computed or used <c>user-select</c> yet. Until it does, the answer is the user agent rule only: the text of a
/// <c>select</c>, form control or button is <see cref="UserSelect.None"/> (the same elements the user agent style sheet and browsers treat so),
/// inherited by their descendants, and every other element is <see cref="UserSelect.Auto"/>. A page's own <c>user-select</c> declarations are not
/// read yet.
/// </remarks>
internal static class UserSelectResolver
{
    /// <summary>The used <c>user-select</c> of an element: <c>auto</c> resolves from the parent, so a form control's descendants are <c>none</c> too.</summary>
    /// <param name="page">The page the element belongs to.</param>
    /// <param name="element">The element; for a text node, pass its parent.</param>
    public static UserSelect Used(InteractivePage page, Node element)
    {
        for (var n = element; !n.IsNull; n = n.Parent)
        {
            if (n.Kind == NodeKind.Element && IsControl(n.LocalName))
            {
                return UserSelect.None;
            }
        }

        return UserSelect.Auto;
    }

    /// <summary>Whether this tag is one whose text the user agent makes unselectable.</summary>
    internal static bool IsControl(string localName) =>
        localName is "select" or "option" or "optgroup" or "input" or "textarea" or "button" or "meter" or "progress";
}
