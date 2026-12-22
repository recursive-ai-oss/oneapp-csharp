using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The multi-line text control inside an <see cref="InputGroup"/>; use it with a block-aligned <see cref="InputGroupAddon"/>.</summary>
/// <remarks>Works like <see cref="Textarea"/>. All members are for the UI thread.</remarks>
public partial class InputGroupTextarea
{
    /// <summary>The text in the field.</summary>
    [Param]
    public partial string Value { get; set; }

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

    /// <summary>Whether the value is wrong: sets <c>aria-invalid</c>.</summary>
    [Param]
    public partial bool Invalid { get; set; }

    /// <summary>Called with the new text after every edit.</summary>
    [Param]
    public partial Action<string>? OnValueChange { get; set; }

    /// <summary>Creates an empty text area.</summary>
    public InputGroupTextarea() => Value = "";

    private ElementRef Element { get; } = new();

    /// <inheritdoc/>
    protected override void OnMounted() => InputGroupControls.Add(Context, Element);

    /// <inheritdoc/>
    protected override void OnDisposed() => InputGroupControls.Remove(Context, Element);

    private void Changed(InputEvent e) => OnValueChange?.Invoke(e.Value);
}
