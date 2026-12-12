using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A drop-down list that is the system's own <c>&lt;select&gt;</c> in the kit's look. Put <c>&lt;option&gt;</c> elements (or <c>&lt;optgroup&gt;</c>) inside it. Use it for
/// short lists on a phone, where the system's list is what a person expects; <see cref="SelectBox"/> is the styled popup for desktop apps.
/// </summary>
/// <remarks>
/// <see cref="Value"/> is the <c>value</c> of the chosen option. The control writes it when the person chooses and <see cref="OnValueChange"/> reports each change; a parent that
/// wants two-way binding passes <c>Value="{plan}"</c> and <c>OnValueChange="{v => plan = v}"</c>. Class, style, data and aria attributes and the native attributes and events go to the
/// <c>select</c> element. All members are for the UI thread.
/// </remarks>
public partial class NativeSelect
{
    /// <summary>The value of the chosen option.</summary>
    [Param]
    public partial string Value { get; set; }

    /// <summary>The element id, so a <see cref="Label"/> can name it with <see cref="Label.For"/>; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The form field name, or null for none.</summary>
    [Param]
    public partial string? Name { get; set; }

    /// <summary>The accessible name for a list without a visible label; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>The height of the list: <see cref="ControlSize.Default"/> (32 px) or <see cref="ControlSize.Sm"/> (28 px).</summary>
    [Param]
    public partial ControlSize Size { get; set; }

    /// <summary>Whether the list is dimmed and takes no input.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>Whether a choice is required.</summary>
    [Param]
    public partial bool Required { get; set; }

    /// <summary>Whether the value is wrong: draws the destructive border and sets <c>aria-invalid</c>.</summary>
    [Param]
    public partial bool Invalid { get; set; }

    /// <summary>Called with the chosen option's value after every change.</summary>
    [Param]
    public partial Action<string>? OnValueChange { get; set; }

    /// <summary>Creates a list with no choice made.</summary>
    public NativeSelect() => Value = "";

    private void Changed(InputEvent e) => OnValueChange?.Invoke(e.Value);
}
