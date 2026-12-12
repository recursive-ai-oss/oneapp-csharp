using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A platform <c>select</c> dressed like the kit's other fields. Unlike <see cref="SelectBox"/> its list is the operating system's (on a phone, its picker), so it
/// needs no popup of ours. The content is <c>option</c> and <c>optgroup</c> elements.
/// </summary>
/// <remarks>
/// <see cref="Value"/> is the <c>value</c> of the chosen option. The control writes it when the person chooses and <see cref="OnValueChange"/> reports each change.
/// All members are for the UI thread.
/// </remarks>
public partial class NativeSelect
{
    /// <summary>The <c>value</c> of the selected option.</summary>
    [Param]
    public partial string Value { get; set; }

    /// <summary>The element id, so a <see cref="Label"/> can name it; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The form field name, or null for none.</summary>
    [Param]
    public partial string? Name { get; set; }

    /// <summary>The accessible name for a select without a visible label; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>The height of the select: <see cref="ControlSize.Default"/> (32 px) or <see cref="ControlSize.Sm"/> (28 px).</summary>
    [Param]
    public partial ControlSize Size { get; set; }

    /// <summary>Whether the select is dimmed and takes no input.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>Whether the value is wrong: draws the destructive border and sets <c>aria-invalid</c>.</summary>
    [Param]
    public partial bool Invalid { get; set; }

    /// <summary>Called with the chosen option's value after each change.</summary>
    [Param]
    public partial Action<string>? OnValueChange { get; set; }

    /// <summary>Creates a select with nothing chosen.</summary>
    public NativeSelect() => Value = "";

    private void Changed(DomEvent e)
    {
        if (e is InputEvent input)
        {
            OnValueChange?.Invoke(input.Value);
        }
    }
}
