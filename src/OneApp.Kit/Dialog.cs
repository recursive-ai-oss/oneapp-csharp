using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A modal dialog: a window over the page with a backdrop. The <c>trigger</c> slot holds the element that opens it, the default slot the
/// content (<see cref="DialogHeader"/>, <see cref="DialogTitle"/>, <see cref="DialogDescription"/>, a body, <see cref="DialogFooter"/>).
/// </summary>
/// <remarks>
/// Follows the WAI-ARIA modal dialog pattern. Opening moves focus into the dialog (to <see cref="InitialFocus"/> when it is set, else to the
/// dialog itself, so the first Tab reaches its first control); Tab and Shift+Tab stay inside it, wrapping through the close button; Escape
/// and a click on the backdrop close it; closing returns focus to the control inside the trigger that had it last. The element is
/// <c>role="dialog"</c> with <c>aria-modal="true"</c>, named by the <see cref="DialogTitle"/> and described by the <see cref="DialogDescription"/>
/// that carry the same <see cref="Id"/>. The backdrop covers the page and takes its clicks, which keeps the page behind from being used;
/// the page behind is not marked inert. The component keeps its own open state, so it works without a parent; a parent that owns the state
/// passes <c>Open</c> and <c>OnOpenChange</c>. All members are for the UI thread.
/// </remarks>
public partial class Dialog
{
    private int _opener;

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

    private ElementRef Anchor { get; } = new();

    private ElementRef StartSentinel { get; } = new();

    private ElementRef EndSentinel { get; } = new();

    private ElementRef CloseButton { get; } = new();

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
    }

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
    }

    // Tab stays inside because two focusable sentinels bracket the controls: reaching one means focus was about to leave. The anchor, which
    // takes focus when the dialog opens, is not in the Tab order, so a Tab from it goes straight to the first control.
    private void ReachedStart(FocusEvent e)
    {
        // Shift+Tab off the first control (or off the anchor): wrap to the last control, the close button when there is one.
        if (e.RelatedTarget == EndSentinel.Node)
        {
            return;
        }

        if (ShowCloseButton && CloseButton.IsBound)
        {
            CloseButton.Focus();
        }
        else
        {
            EndSentinel.Focus();
        }
    }

    private void ReachedEnd(FocusEvent e)
    {
        // Tab off the last control wraps to the anchor, so the next Tab reaches the first control. Arriving here from the start sentinel
        // is the backward wrap above: stay, so the next Shift+Tab reaches the last control.
        if (e.RelatedTarget != StartSentinel.Node)
        {
            Anchor.Focus();
        }
    }

    private void FocusIn()
    {
        if (InitialFocus is { IsBound: true })
        {
            InitialFocus.Focus();
        }
        else if (Anchor.IsBound)
        {
            Anchor.Focus();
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
