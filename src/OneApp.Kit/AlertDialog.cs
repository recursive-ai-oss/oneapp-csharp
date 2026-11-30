using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A modal dialog that interrupts to ask for a decision: a <see cref="Dialog"/> with <c>role="alertdialog"</c>, no close button and no
/// dismissal by a click on the backdrop. Escape still cancels. Fill it like a dialog; put the <c>Cancel</c> and <c>Action</c> buttons in a <see cref="DialogFooter"/>.
/// </summary>
/// <remarks>Set <see cref="InitialFocus"/> to the least destructive button. All members are for the UI thread.</remarks>
public partial class AlertDialog
{
    /// <summary>Whether the dialog is showing.</summary>
    [Param]
    public partial bool Open { get; set; }

    /// <summary>Called with the new open state after the trigger opens the dialog or Escape closes it.</summary>
    [Param]
    public partial Action<bool>? OnOpenChange { get; set; }

    /// <summary>Pairs the dialog with its <see cref="DialogTitle"/> and <see cref="DialogDescription"/>; see <see cref="Dialog.Id"/>.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The element that gets focus when the dialog opens; see <see cref="Dialog.InitialFocus"/>.</summary>
    [Param]
    public partial ElementRef? InitialFocus { get; set; }

    private void Changed(bool open)
    {
        Open = open;
        OnOpenChange?.Invoke(open);
    }
}
