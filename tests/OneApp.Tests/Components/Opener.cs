using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A button whose click handler inserts a panel under the pointer and measures it at once, as a kit overlay does to place itself.</summary>
public partial class Opener
{
    [State]
    public partial bool Shown { get; set; }

    public ElementRef Panel { get; } = new();

    public List<string> Notes { get; } = [];

    public DomRect? Measured { get; private set; }

    private void Note(string what) => Notes.Add(what);

    private void Show()
    {
        Shown = true;
        Context.Commit();
        Measured = Panel.GetBoundingClientRect();
    }
}
