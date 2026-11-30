using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A box of fixed size whose content scrolls inside it, with an optional hairline border and rounded corners. The content is scrolled by the platform (wheel,
/// touch, Page Up and Down, the arrow keys, dragging a scrollbar), so it behaves as every other scrolling surface on the system does.
/// </summary>
/// <remarks>
/// <para>The scrolling surface is focusable (<c>tabindex="0"</c>) so a keyboard user can scroll it; it shows the kit's focus ring. Give it an <see cref="AriaLabel"/> when the
/// content needs a name for assistive technology, and it becomes a <c>region</c>.</para>
/// <para>The scrollbars are the platform's, in their thin form with the thumb in the <c>--border</c> colour (<c>scrollbar-width: thin</c>), the nearest the
/// platform comes to shadcn/ui's slim thumb. They take 10 px of the area's width or height, where shadcn/ui's overlay thumb takes none. All members are for the UI thread.</para>
/// </remarks>
public partial class ScrollArea
{
    /// <summary>The directions the content scrolls in. The default is <see cref="ScrollDirection.Vertical"/>.</summary>
    [Param]
    public partial ScrollDirection Direction { get; set; }

    /// <summary>The width of the area as a CSS length (<c>12rem</c>, <c>384px</c>, <c>100%</c>); null for the width the layout gives it.</summary>
    [Param]
    public partial string? Width { get; set; }

    /// <summary>
    /// The height of the area as a CSS length. Content only scrolls vertically when the area has a height, so give a vertical or two-way area one (or place it in a box that has);
    /// null for the height of its content.
    /// </summary>
    [Param]
    public partial string? Height { get; set; }

    /// <summary>Whether the area has a 1 px border and rounded corners.</summary>
    [Param]
    public partial bool Bordered { get; set; }

    /// <summary>The accessible name of the scrolling region; null for none (the area then has no role of its own).</summary>
    [Param]
    public partial string? AriaLabel { get; set; }
}
