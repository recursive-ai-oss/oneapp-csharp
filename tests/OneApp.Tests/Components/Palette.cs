using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A component whose root element listens for keys, for shortcuts that work with nothing focused, and has access keys.</summary>
public partial class Palette
{
    [State]
    public partial bool Open { get; set; }

    [State]
    public partial int Clicks { get; set; }

    private void OnKey(KeyboardEvent e)
    {
        if (e.Key == "k" && (e.Modifiers & EventModifiers.Control) != 0)
        {
            Open = !Open;
            e.PreventDefault();
        }
    }

    private void Go() => Clicks++;
}
