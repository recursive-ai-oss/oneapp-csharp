using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A panel that opens next to its trigger and holds any content. The <c>trigger</c> slot holds the element that opens it (a <see cref="Button"/>),
/// the default slot the panel's content.
/// </summary>
/// <remarks>
/// Clicking the trigger toggles it; Escape and a click outside close it. Opening moves focus to the panel (or to <see cref="InitialFocus"/>), and closing
/// returns it to the control inside the trigger that had it. Give the trigger button <c>AriaHasPopup="dialog"</c>, <c>AriaExpanded</c> bound to
/// <see cref="Open"/> and <c>AriaControls</c> set to <see cref="Id"/>, which the kit cannot set on an element it does not own. The component keeps
/// its own open state, so it works without a parent; a parent that owns the state passes <c>Open</c> and <c>OnOpenChange</c>. All members are for the UI thread.
/// </remarks>
public partial class Popover
{
    private int _opener;

    /// <summary>Whether the panel is showing.</summary>
    [Param]
    public partial bool Open { get; set; }

    /// <summary>Called with the new open state after the person opens or closes the panel.</summary>
    [Param]
    public partial Action<bool>? OnOpenChange { get; set; }

    /// <summary>The panel's element id, for the trigger's <c>aria-controls</c>; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The panel's accessible name; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>The side of the trigger the panel opens on. Default <see cref="OverlaySide.Bottom"/>.</summary>
    [Param]
    public partial OverlaySide Side { get; set; }

    /// <summary>How the panel lines up with the trigger. Default <see cref="OverlayAlign.Center"/>.</summary>
    [Param]
    public partial OverlayAlign Align { get; set; }

    /// <summary>The gap between trigger and panel in CSS pixels. Default 4.</summary>
    [Param]
    public partial int SideOffset { get; set; }

    /// <summary>The panel's width as a CSS length. Default <c>18rem</c>.</summary>
    [Param]
    public partial string Width { get; set; }

    /// <summary>Whether the panel has no padding of its own, for content that brings its own (a <see cref="Calendar"/>).</summary>
    [Param]
    public partial bool Flush { get; set; }

    /// <summary>The element that gets focus when the panel opens, bound with <c>ref</c> in the declaring component's template; unbound or null means the panel itself.</summary>
    [Param]
    public partial ElementRef? InitialFocus { get; set; }

    private ElementRef Panel { get; } = new();

    private ElementRef Wrapper { get; } = new();

    /// <summary>Creates a closed popover below its trigger.</summary>
    public Popover()
    {
        Align = OverlayAlign.Center;
        SideOffset = 4;
        Width = "18rem";
    }

    private void TriggerFocused(FocusEvent e)
    {
        // Only the trigger's own elements report here; the content is outside the trigger wrapper.
        _opener = e.Target;
    }

    private void Toggle() => SetOpen(!Open);

    private void Dismiss() => SetOpen(false);

    private void SetOpen(bool open)
    {
        if (Open != open)
        {
            Open = open;
            OnOpenChange?.Invoke(open);
        }
    }

    private void Keys(KeyboardEvent e)
    {
        if (e.Key == "Escape")
        {
            e.PreventDefault();
            e.StopPropagation();
            SetOpen(false);
        }
    }

    private void FocusIn()
    {
        if (InitialFocus is { IsBound: true })
        {
            InitialFocus.Focus();
        }
        else if (Panel.IsBound && !(Context.HasQueries && Panel.FocusFirstTabbable()))
        {
            Panel.Focus();
        }
    }

    private void FocusOut()
    {
        if (_opener != 0)
        {
            Context.Focus(_opener);
        }
    }
}
