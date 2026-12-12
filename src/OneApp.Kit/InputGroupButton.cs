using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A small button inside an <see cref="InputGroupAddon"/>: a copy button, a clear button, a send button.</summary>
/// <remarks>The content is the label or an icon. A button with only an icon needs <see cref="AriaLabel"/>. All members are for the UI thread.</remarks>
public partial class InputGroupButton
{
    /// <summary>The look of the button. Default <see cref="ButtonVariant.Ghost"/>.</summary>
    [Param]
    public partial ButtonVariant Variant { get; set; }

    /// <summary>Whether the button is a square icon button (24 px) rather than a text button.</summary>
    [Param]
    public partial bool IconOnly { get; set; }

    /// <summary>Whether the button ignores input and is drawn dimmed.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>The accessible name, for an icon-only button; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>Called when the button is clicked or activated from the keyboard.</summary>
    [Param]
    public partial Action? OnClick { get; set; }

    /// <summary>Creates a ghost text button.</summary>
    public InputGroupButton() => Variant = ButtonVariant.Ghost;

    private void Clicked()
    {
        if (!Disabled)
        {
            OnClick?.Invoke();
        }
    }
}
