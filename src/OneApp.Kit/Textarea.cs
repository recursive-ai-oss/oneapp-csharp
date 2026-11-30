using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A multi-line text field, at least 64 px high.</summary>
/// <remarks>Same parameters and two-way pattern as <see cref="Input"/>. All members are for the UI thread.</remarks>
public partial class Textarea
{
    /// <summary>The text in the field.</summary>
    [Param]
    public partial string Value { get; set; }

    /// <summary>The hint shown while the field is empty, or null for none.</summary>
    [Param]
    public partial string? Placeholder { get; set; }

    /// <summary>The element id, so a <see cref="Label"/> can name it; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The form field name, or null for none.</summary>
    [Param]
    public partial string? Name { get; set; }

    /// <summary>The accessible name for a field without a visible label; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>Whether the field is dimmed and takes no input.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>Whether the text can be selected and copied but not edited.</summary>
    [Param]
    public partial bool ReadOnly { get; set; }

    /// <summary>Whether the field must be filled in.</summary>
    [Param]
    public partial bool Required { get; set; }

    /// <summary>Whether the value is wrong: draws the destructive border and sets <c>aria-invalid</c>.</summary>
    [Param]
    public partial bool Invalid { get; set; }

    /// <summary>Called with the new text after every edit.</summary>
    [Param]
    public partial Action<string>? OnValueChange { get; set; }

    /// <summary>Creates an empty text area.</summary>
    public Textarea() => Value = "";

    private void Changed(InputEvent e) => OnValueChange?.Invoke(e.Value);
}
