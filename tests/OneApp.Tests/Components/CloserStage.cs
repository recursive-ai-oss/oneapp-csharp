using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A component whose button closes the window it is in, and which goes on working afterwards.</summary>
public partial class CloserStage
{
    public Action? Closer { get; set; }

    public bool Closed { get; private set; }

    public ElementRef Box { get; } = new();

    public ElementRef Field { get; } = new();

    [State]
    public partial int Count { get; set; }

    private void Close()
    {
        Closed = true;
        Closer?.Invoke();
        Count++;
        Field.Focus();
    }

    public void Later()
    {
        Count++;
        Box.ShowModal();
        Field.Focus();
        Box.Close();
        Field.RequestFullscreen();
    }
}
