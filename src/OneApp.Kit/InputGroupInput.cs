using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The single-line text control inside an <see cref="InputGroup"/>; it has no border or ring of its own.</summary>
/// <remarks>Works like <see cref="Input"/>: <see cref="Value"/> is the text and <see cref="OnValueChange"/> reports each edit. All members are for the UI thread.</remarks>
public partial class InputGroupInput
{
    /// <summary>The text in the field.</summary>
    [Param]
    public partial string Value { get; set; }

    /// <summary>The HTML input type, as for <see cref="Input.Type"/>.</summary>
    [Param]
    public partial string Type { get; set; }

    /// <summary>The hint shown while the field is empty, or null for none.</summary>
    [Param]
    public partial string? Placeholder { get; set; }

    /// <summary>The element id, or null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The accessible name for a field without a visible label; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>Whether the field is dimmed and takes no input.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>Whether the value is wrong: sets <c>aria-invalid</c>, which draws the group's border in the destructive colour.</summary>
    [Param]
    public partial bool Invalid { get; set; }

    /// <summary>Called with the new text after every edit.</summary>
    [Param]
    public partial Action<string>? OnValueChange { get; set; }

    /// <summary>Creates an empty text field.</summary>
    public InputGroupInput()
    {
        Value = "";
        Type = "text";
    }

    private ElementRef Element { get; } = new();

    /// <inheritdoc/>
    protected override void OnMounted() => InputGroupControls.Add(Context, Element);

    /// <inheritdoc/>
    protected override void OnDisposed() => InputGroupControls.Remove(Context, Element);

    private void Changed(InputEvent e) => OnValueChange?.Invoke(e.Value);
}
