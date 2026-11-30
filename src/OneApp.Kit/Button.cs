using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A push button. The content is the button's label (text, or a glyph for the icon sizes).
/// </summary>
/// <remarks>All members are for the UI thread. A disabled button gets no click events and is skipped by the Tab key.</remarks>
public partial class Button
{
    /// <summary>The look of the button.</summary>
    [Param]
    public partial ButtonVariant Variant { get; set; }

    /// <summary>The size of the button.</summary>
    [Param]
    public partial ButtonSize Size { get; set; }

    /// <summary>Whether the button ignores input and is drawn dimmed.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>The HTML button type: <c>button</c> (the default), <c>submit</c> or <c>reset</c>.</summary>
    [Param]
    public partial string Type { get; set; }

    /// <summary>The element id, or null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The accessible name, for a button whose content is only a glyph; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>For a button that opens a popup: the kind of popup (<c>menu</c>, <c>listbox</c>, <c>dialog</c>, <c>true</c>); null for none.</summary>
    [Param]
    public partial string? AriaHasPopup { get; set; }

    /// <summary>For a button that opens something: <c>true</c> while it is open, <c>false</c> while it is closed; null for none.</summary>
    [Param]
    public partial string? AriaExpanded { get; set; }

    /// <summary>The id of the element the button controls (the popup it opens); null for none.</summary>
    [Param]
    public partial string? AriaControls { get; set; }

    /// <summary>The id of the element that describes the button (a tooltip, for example); null for none.</summary>
    [Param]
    public partial string? AriaDescribedBy { get; set; }

    /// <summary>Called when the button is clicked or activated from the keyboard. Not called while <see cref="Disabled"/>.</summary>
    [Param]
    public partial Action? OnClick { get; set; }

    /// <summary>Creates a default-variant, default-size button.</summary>
    public Button() => Type = "button";

    private void Clicked()
    {
        if (!Disabled)
        {
            OnClick?.Invoke();
        }
    }
}
