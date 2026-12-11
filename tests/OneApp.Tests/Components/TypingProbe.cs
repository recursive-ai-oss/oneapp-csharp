using OneUI.Components;

namespace OneApp.Tests;

/// <summary>Fields whose key handlers record, stop or cancel the keys typed into them.</summary>
public partial class TypingProbe
{
    public List<string> Log { get; } = [];

    private void OnKey(KeyboardEvent e) => Log.Add($"keydown:{e.Key}:composing={e.IsComposing}");

    private void OnStop(KeyboardEvent e)
    {
        Log.Add($"keydown:{e.Key}:composing={e.IsComposing}");
        e.StopPropagation();
    }

    private void OnCancel(KeyboardEvent e)
    {
        Log.Add($"keydown:{e.Key}:composing={e.IsComposing}");
        e.PreventDefault();
    }

    private void OnCancelPress(KeyboardEvent e)
    {
        Log.Add($"keypress:{e.Key}");
        e.PreventDefault();
    }
}
