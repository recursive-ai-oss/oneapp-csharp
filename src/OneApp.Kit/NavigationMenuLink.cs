using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A link in a <see cref="NavigationMenuItem"/>'s panel. The default slot holds its content: a title element and, under it, a short description; text alone is a
/// single-line link.
/// </summary>
/// <remarks>An ordinary link in the tab order (<c>a</c> with <see cref="Href"/>); Enter follows it. All members are for the UI thread.</remarks>
public partial class NavigationMenuLink
{
    /// <summary>Where the link goes.</summary>
    [Param]
    public partial string Href { get; set; }

    /// <summary>Whether the link is the current page (sets <c>aria-current="page"</c> and a highlight).</summary>
    [Param]
    public partial bool Active { get; set; }

    /// <summary>Called when the link is followed.</summary>
    [Param]
    public partial Action? OnSelect { get; set; }

    /// <summary>Creates a link to the current page.</summary>
    public NavigationMenuLink() => Href = "#";

    private void Clicked() => OnSelect?.Invoke();
}
