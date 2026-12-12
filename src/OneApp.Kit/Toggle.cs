using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The look of a <see cref="Toggle"/> or a <see cref="ToggleGroupModel"/>'s items.</summary>
public enum ToggleVariant
{
    /// <summary>No border or background until hovered or pressed.</summary>
    Default,

    /// <summary>A border and a faint shadow.</summary>
    Outline,
}

/// <summary>The size of a <see cref="Toggle"/> or a <see cref="ToggleGroupModel"/>'s items. All are at least as wide as they are tall.</summary>
public enum ToggleSize
{
    /// <summary>32 px high.</summary>
    Default,

    /// <summary>28 px high, 12.8 px text.</summary>
    Sm,

    /// <summary>40 px high.</summary>
    Lg,
}

/// <summary>
/// A two-state button, such as bold in an editor. Its content (text, or an icon with an <c>aria-label</c> on the tag) is the label.
/// </summary>
/// <remarks>
/// It is a button with <c>aria-pressed</c> (WAI-ARIA button pattern, toggle). Like <see cref="Switch"/> it is controlled when <see cref="OnPressedChange"/> is set
/// (the parent decides and a value it accepts comes back through <see cref="Pressed"/>) and otherwise keeps its own state. Attributes the page writes on the tag that are not parameters
/// (<c>aria-label</c>, <c>class</c>, <c>style</c>, <c>data-*</c>, events) go to the button. All members are for the UI thread.
/// </remarks>
public partial class Toggle
{
    /// <summary>Whether the toggle is on.</summary>
    [Param]
    public partial bool Pressed { get; set; }

    /// <summary>Whether the toggle is dimmed and takes no input.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>The look of the toggle.</summary>
    [Param]
    public partial ToggleVariant Variant { get; set; }

    /// <summary>The size of the toggle.</summary>
    [Param]
    public partial ToggleSize Size { get; set; }

    /// <summary>Called with the new value after the person flips the toggle. Not called while <see cref="Disabled"/>.</summary>
    [Param]
    public partial Action<bool>? OnPressedChange { get; set; }

    private void Flip()
    {
        if (Disabled)
        {
            return;
        }

        if (OnPressedChange is { } changed)
        {
            changed(!Pressed);
            return;
        }

        Pressed = !Pressed;
    }
}
