using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A row of links and menus of links for a site or application's main navigation. Put a <see cref="NavigationMenuItem"/> in it for each entry: an item with a
/// <see cref="NavigationMenuItem.Href"/> is a plain link, one without opens a panel of <see cref="NavigationMenuLink"/>s from its trigger.
/// </summary>
/// <remarks>
/// Follows the WAI-ARIA disclosure navigation pattern: the menu is a <c>nav</c> landmark, each trigger a button with <c>aria-expanded</c> and <c>aria-controls</c>, and the panel's
/// links are ordinary links in the tab order. Enter, Space, Down Arrow or a click opens a panel and moves focus to its first link; Escape closes it and returns focus to the
/// trigger; Left and Right Arrow move between the entries and wrap, Home and End go to the first and last. Resting the pointer on a trigger opens its panel after a short delay
/// and leaving closes it. A click outside closes it. All members are for the UI thread.
/// </remarks>
public partial class NavigationMenu
{
    /// <summary>The nav landmark's accessible name; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }
}
