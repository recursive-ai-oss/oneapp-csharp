using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A search or filter field for the top of a <see cref="Sidebar"/>.</summary>
/// <remarks>Works like <see cref="Input"/>: <see cref="Value"/> is the text and <see cref="OnValueChange"/> reports each edit. All members are for the UI thread.</remarks>
public partial class SidebarInput
{
    /// <summary>The text in the field.</summary>
    [Param]
    public partial string Value { get; set; }

    /// <summary>The hint shown while the field is empty, or null for none.</summary>
    [Param]
    public partial string? Placeholder { get; set; }

    /// <summary>The accessible name; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>Called with the new text after every edit.</summary>
    [Param]
    public partial Action<string>? OnValueChange { get; set; }

    /// <summary>Creates an empty field.</summary>
    public SidebarInput() => Value = "";

    private void Changed(InputEvent e) => OnValueChange?.Invoke(e.Value);
}
