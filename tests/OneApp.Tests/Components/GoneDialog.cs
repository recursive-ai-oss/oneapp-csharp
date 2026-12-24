using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A modal dialog that leaves the page while it is open, and a button behind it.</summary>
public partial class GoneDialog
{
    public ElementRef Box { get; } = new();

    [State]
    public partial bool Gone { get; set; }

    public int Behind { get; private set; }

    private void Open() => Box.ShowModal();

    private void Remove() => Gone = true;

    private void Press() => Behind++;
}
