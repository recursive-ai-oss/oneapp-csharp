using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A modal dialog: a window over the page with a backdrop. The <c>trigger</c> slot holds the element that opens it, the default slot the
/// content (<see cref="DialogHeader"/>, <see cref="DialogTitle"/>, <see cref="DialogDescription"/>, a body, <see cref="DialogFooter"/>).
/// </summary>
/// <remarks>
/// Follows the WAI-ARIA modal dialog pattern. Opening moves focus into the dialog (to <see cref="InitialFocus"/> when it is set, else to its first control that Tab reaches, else to the
/// dialog itself); Tab and Shift+Tab stay inside it, wrapping from the last control to the first and back (this needs a host that answers layout and focus queries, as the native host and the browser bridge do); Escape
/// and a click on the backdrop close it; closing returns focus to the element that had it when the dialog opened (the trigger's control when the trigger opened it, or whatever the page had focused when the page opened it), else to the trigger's first control. The element is
/// <c>role="dialog"</c> with <c>aria-modal="true"</c>, named by the <see cref="DialogTitle"/> and described by the <see cref="DialogDescription"/>
/// that carry the same <see cref="Id"/>. The backdrop covers the page and takes its clicks, which keeps the page behind from being used;
/// the page behind is not marked inert. The component keeps its own open state, so it works without a parent; a parent that owns the state
/// passes <c>Open</c> and <c>OnOpenChange</c>. All members are for the UI thread.
/// </remarks>
public partial class Dialog
{
    private int _opener;
    private int _returnTo;
    private int _lastInside;
    private int _triggerFirst;

    /// <summary>Whether the dialog is showing.</summary>
    [Param]
    public partial bool Open { get; set; }

    /// <summary>Called with <c>false</c> after the person closes the dialog (Escape, the backdrop or the close button) and with <c>true</c> after the trigger opens it.</summary>
    [Param]
    public partial Action<bool>? OnOpenChange { get; set; }

    /// <summary>
    /// Pairs the dialog with its parts: <see cref="DialogTitle.DialogId"/> and <see cref="DialogDescription.DialogId"/> with the same value
    /// give the dialog <c>aria-labelledby</c> and <c>aria-describedby</c>. Null for none.
    /// </summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The accessible name when there is no <see cref="DialogTitle"/>; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>The ARIA role: <c>dialog</c> (the default) or <c>alertdialog</c>.</summary>
    [Param]
    public partial string Role { get; set; }

    /// <summary>Whether a close button sits in the top-right corner. Default true.</summary>
    [Param]
    public partial bool ShowCloseButton { get; set; }

    /// <summary>Whether a click on the backdrop closes the dialog. Default true.</summary>
    [Param]
    public partial bool CloseOnOutsideClick { get; set; }

    /// <summary>The widest the dialog gets, as a CSS length. Default <c>24rem</c>.</summary>
    [Param]
    public partial string MaxWidth { get; set; }

    /// <summary>The element that gets focus when the dialog opens, bound with <c>ref</c> in the declaring component's template; unbound or null means the dialog itself.</summary>
    [Param]
    public partial ElementRef? InitialFocus { get; set; }

    /// <summary>The window edge a sheet or drawer is attached to; null for a centred dialog. Set by <see cref="Sheet"/> and <see cref="Drawer"/>.</summary>
    [Param]
    internal partial SheetSide? Edge { get; set; }

    /// <summary>Whether the panel floats 8 px off the window's edges with large rounded corners, as a drawer does.</summary>
    [Param]
    internal partial bool Floating { get; set; }

    /// <summary>Whether a grab handle is drawn at the top of the panel, as a drawer does.</summary>
    [Param]
    internal partial bool Handle { get; set; }

    /// <summary>Whether the panel has no padding and sits in the upper third of the window, as a command palette does. Set by <see cref="CommandDialog"/>.</summary>
    [Param]
    internal partial bool Palette { get; set; }

    private string OverlaySlot => Edge is null ? "dialog-overlay" : Floating ? "drawer-overlay" : "sheet-overlay";

    private string ContentSlot => Edge is null ? "dialog-content" : Floating ? "drawer-content" : "sheet-content";

    private ElementRef Content { get; } = new();

    private ElementRef Trigger { get; } = new();

    /// <summary>Creates a closed dialog with a close button.</summary>
    public Dialog()
    {
        Role = "dialog";
        ShowCloseButton = true;
        CloseOnOutsideClick = true;
        MaxWidth = "24rem";
    }

    private bool Alert => Role == "alertdialog";

    private string? LabelledBy => Id is null || AriaLabel is not null ? null : Id + "-title";

    private string? DescribedBy => Id is null ? null : Id + "-description";

    private void TriggerFocused(FocusEvent e)
    {
        // Only the trigger's own elements report here; the content is outside the trigger wrapper.
        _opener = e.Target;
    }

    private void TriggerClicked() => SetOpen(true);

    private void OutsideClicked()
    {
        if (CloseOnOutsideClick)
        {
            SetOpen(false);
        }
        else if (Context.HasQueries && Content.IsBound)
        {
            // The press on the backdrop took focus away from the dialog; the dialog is modal, so put it back where it was. Without this,
            // keys go to the page and Escape no longer reaches the dialog (WAI-ARIA authoring practices, dialog (modal): focus stays inside).
            int active = Context.GetActiveElement();
            if (active == 0 || !Content.Contains(active))
            {
                if (_lastInside != 0 && Content.Contains(_lastInside))
                {
                    Context.Focus(_lastInside);
                }
                else
                {
                    FocusIn();
                }
            }
        }
    }

    private void Inside(FocusEvent e) => _lastInside = e.Target;

    private void Close() => SetOpen(false);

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
        else if (e.Key == "Tab")
        {
            TrapTab(e);
        }
    }

    // Tab stays inside: at the last control it wraps to the first and Shift+Tab at the first wraps to the last, using the document's own tab
    // order, so controls that are disabled, hidden or inert are skipped as they are for the person. Anywhere else the browser or window moves focus.
    private void TrapTab(KeyboardEvent e)
    {
        if (!Content.IsBound || !Context.HasQueries)
        {
            return;
        }

        IReadOnlyList<int> order = Content.GetTabbableNodes();
        if (order.Count == 0)
        {
            e.PreventDefault();
            return;
        }

        int active = Context.GetActiveElement();
        bool back = (e.Modifiers & EventModifiers.Shift) != 0;
        bool inside = active != 0 && Content.Contains(active);
        if (back && (!inside || active == order[0] || active == Content.Node))
        {
            e.PreventDefault();
            Context.Focus(order[^1]);
        }
        else if (!back && (!inside || active == order[^1]))
        {
            e.PreventDefault();
            Context.Focus(order[0]);
        }
    }

    private void FocusIn()
    {
        // Remember where focus was as the dialog opens: when the page opened it (not the trigger), that is the only place to return to.
        _returnTo = 0;
        if (Context.HasQueries)
        {
            int active = Context.GetActiveElement();
            if (active != 0 && !(Content.IsBound && Content.Contains(active)))
            {
                _returnTo = active;
            }
        }

        // Where to return when nothing else is known: the trigger's first control, found now because focus queries are not allowed while the dialog is being removed.
        _triggerFirst = Trigger.IsBound && Context.HasQueries && Trigger.GetTabbableNodes() is { Count: > 0 } first ? first[0] : 0;
        if (InitialFocus is { IsBound: true })
        {
            InitialFocus.Focus();
        }
        else if (Content.IsBound && !(Context.HasQueries && Content.FocusFirstTabbable()))
        {
            Content.Focus();
        }
    }

    private void FocusOut()
    {
        // The element that had focus when the dialog opened, else the control in the trigger that had it last, else the trigger's first control.
        int target = _returnTo != 0 ? _returnTo : _opener;
        if (target != 0)
        {
            Context.Focus(target);
        }
        else if (_triggerFirst != 0)
        {
            Context.Focus(_triggerFirst);
        }

        _returnTo = 0;
        _triggerFirst = 0;
    }
}
