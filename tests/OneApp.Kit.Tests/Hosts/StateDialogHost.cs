using OneUI.Components;

namespace OneApp.Kit.Tests;

/// <summary>A page that owns a dialog's open state and opens it from its own button, not from the dialog's trigger.</summary>
public partial class StateDialogHost
{
    [State]
    public partial bool IsOpen { get; set; }

    private void OpenIt() => IsOpen = true;

    private void Changed(bool open) => IsOpen = open;
}
