using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A panel that floats off a window edge with rounded corners and, at the bottom, a grab handle: the touch-friendly sibling of <see cref="Sheet"/>. Its
/// parts are the sheet's (<see cref="SheetHeader"/>, <see cref="SheetTitle"/>, <see cref="SheetDescription"/>, <see cref="SheetFooter"/>); the header text is
/// centred for a top or bottom drawer and left-aligned at the sides.
/// </summary>
/// <remarks>
/// A modal dialog like <see cref="Sheet"/>, with the same focus, Tab, Escape and backdrop behaviour and the same ARIA roles. It does not follow a finger
/// to dismiss: the close button, Escape and the backdrop close it. The component keeps its own open state; a parent that owns it passes
/// <see cref="Open"/> and <see cref="OnOpenChange"/>. All members are for the UI thread.
/// </remarks>
public partial class Drawer
{
    /// <summary>Whether the drawer is showing.</summary>
    [Param]
    public partial bool Open { get; set; }

    /// <summary>Called with <c>false</c> after the person closes the drawer and with <c>true</c> after the trigger opens it.</summary>
    [Param]
    public partial Action<bool>? OnOpenChange { get; set; }

    /// <summary>The edge the drawer comes from. Default <see cref="SheetSide.Bottom"/>.</summary>
    [Param]
    public partial SheetSide Side { get; set; }

    /// <summary>Pairs the drawer with its title and description, as <see cref="Dialog.Id"/> does. Null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The accessible name when there is no title; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>Whether a close button sits in the top-right corner. Default false; a drawer usually closes from its footer.</summary>
    [Param]
    public partial bool ShowCloseButton { get; set; }

    /// <summary>The widest a left or right drawer gets, as a CSS length. Default <c>24rem</c>; ignored for a top or bottom drawer.</summary>
    [Param]
    public partial string MaxWidth { get; set; }

    /// <summary>The element that gets focus when the drawer opens, bound with <c>ref</c>; unbound or null means the drawer itself.</summary>
    [Param]
    public partial ElementRef? InitialFocus { get; set; }

    /// <summary>Creates a closed bottom drawer.</summary>
    public Drawer()
    {
        Side = SheetSide.Bottom;
        MaxWidth = "24rem";
    }

    private string EffectiveMaxWidth => Side is SheetSide.Left or SheetSide.Right ? MaxWidth : "none";

    private bool HasHandle => Side == SheetSide.Bottom;

    private void Changed(bool open)
    {
        Open = open;
        OnOpenChange?.Invoke(open);
    }
}
