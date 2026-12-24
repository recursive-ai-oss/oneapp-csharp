using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A keyed list of fields that can be reordered, a form with no submit button and a field that reports being selected.</summary>
public partial class KeyedFields
{
    [State]
    public partial string[]? Items { get; set; }

    public KeyedFields() => Items = ["a", "b", "c"];

    public int Submitted { get; private set; }

    public int Selected { get; private set; }

    private void Submit(DomEvent e)
    {
        e.PreventDefault();
        Submitted++;
    }

    private void Select() => Selected++;
}
