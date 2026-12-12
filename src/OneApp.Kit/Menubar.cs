namespace OneApp.Kit;

/// <summary>
/// A horizontal bar of menus, as a desktop application's menu bar: put one <see cref="MenubarMenu"/> for each menu in it.
/// </summary>
/// <remarks>
/// Follows the WAI-ARIA menubar pattern. The bar is <c>role="menubar"</c> and each trigger a <c>menuitem</c> with <c>aria-haspopup="menu"</c> and <c>aria-expanded</c>.
/// Tab reaches one trigger (roving tab stop); Left and Right Arrow move between triggers and wrap, Home and End go to the first and last; Down Arrow, Enter or Space opens
/// a menu on its first item and Up Arrow on its last. In an open menu Left and Right Arrow switch to the neighbouring menu, Escape closes the menu and returns focus to its
/// trigger. Once a menu is open, moving the pointer over another trigger opens that one. All members are for the UI thread.
/// </remarks>
public partial class Menubar
{
    /// <summary>The bar's accessible name; null for none.</summary>
    [OneUI.Components.Param]
    public partial string? AriaLabel { get; set; }
}
