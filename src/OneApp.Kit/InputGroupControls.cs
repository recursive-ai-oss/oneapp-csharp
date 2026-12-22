using System.Runtime.CompilerServices;
using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The controls of the mounted input groups, per UI context, so a group can find its own: a component cannot ask for its children's elements.</summary>
internal static class InputGroupControls
{
    private static readonly ConditionalWeakTable<UiContext, List<ElementRef>> s_controls = new();

    public static void Add(UiContext context, ElementRef control) => s_controls.GetOrCreateValue(context).Add(control);

    public static void Remove(UiContext context, ElementRef control)
    {
        if (s_controls.TryGetValue(context, out List<ElementRef>? controls))
        {
            controls.Remove(control);
        }
    }

    /// <summary>Focuses the first control inside <paramref name="group"/>.</summary>
    public static void FocusIn(UiContext context, ElementRef group)
    {
        if (!s_controls.TryGetValue(context, out List<ElementRef>? controls))
        {
            return;
        }

        foreach (ElementRef control in controls)
        {
            if (control.IsBound && group.Contains(control.Node))
            {
                control.Focus();
                return;
            }
        }
    }
}
