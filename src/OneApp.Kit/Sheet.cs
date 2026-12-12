using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The window edge a <see cref="Sheet"/> or <see cref="Drawer"/> slides in from.</summary>
public enum SheetSide
{
    /// <summary>The top edge, full width.</summary>
    Top,

    /// <summary>The right edge, full height.</summary>
    Right,

    /// <summary>The bottom edge, full width.</summary>
    Bottom,

    /// <summary>The left edge, full height.</summary>
    Left,
}

/// <summary>
/// A panel attached to a window edge over a backdrop, for forms and detail views that should not leave the page. The <c>trigger</c> slot holds the
/// element that opens it, the default slot the content (<see cref="SheetHeader"/>, <see cref="SheetTitle"/>, <see cref="SheetDescription"/>, a body,
/// <see cref="SheetFooter"/>).
/// </summary>
/// <remarks>
/// A sheet is a modal dialog placed at an edge, and follows the WAI-ARIA modal dialog pattern exactly as <see cref="Dialog"/> does: focus moves in on opening, Tab
/// stays inside, Escape and a click on the backdrop close it and focus returns to where it was. The element is <c>role="dialog"</c> with <c>aria-modal="true"</c>,
/// named by the <see cref="SheetTitle"/> and described by the <see cref="SheetDescription"/> that carry the same <see cref="Id"/>. The component keeps its own open
/// state; a parent that owns it passes <see cref="Open"/> and <see cref="OnOpenChange"/>. A right or left sheet is 75% of the window wide, at most <see cref="MaxWidth"/>.
/// All members are for the UI thread.
/// </remarks>
public partial class Sheet
{
    /// <summary>Whether the sheet is showing.</summary>
    [Param]
    public partial bool Open { get; set; }

    /// <summary>Called with <c>false</c> after the person closes the sheet and with <c>true</c> after the trigger opens it.</summary>
    [Param]
    public partial Action<bool>? OnOpenChange { get; set; }

    /// <summary>The edge the sheet is attached to. Default <see cref="SheetSide.Right"/>.</summary>
    [Param]
    public partial SheetSide Side { get; set; }

    /// <summary>Pairs the sheet with its <see cref="SheetTitle"/> and <see cref="SheetDescription"/>, as <see cref="Dialog.Id"/> does. Null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The accessible name when there is no <see cref="SheetTitle"/>; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>Whether a close button sits in the top-right corner. Default true.</summary>
    [Param]
    public partial bool ShowCloseButton { get; set; }

    /// <summary>The widest a left or right sheet gets, as a CSS length. Default <c>24rem</c>; ignored for a top or bottom sheet.</summary>
    [Param]
    public partial string MaxWidth { get; set; }

    /// <summary>The element that gets focus when the sheet opens, bound with <c>ref</c>; unbound or null means the sheet itself.</summary>
    [Param]
    public partial ElementRef? InitialFocus { get; set; }

    /// <summary>Creates a closed sheet on the right with a close button.</summary>
    public Sheet()
    {
        Side = SheetSide.Right;
        ShowCloseButton = true;
        MaxWidth = "24rem";
    }

    private string EffectiveMaxWidth => Side is SheetSide.Left or SheetSide.Right ? MaxWidth : "none";

    private void Changed(bool open)
    {
        Open = open;
        OnOpenChange?.Invoke(open);
    }
}
