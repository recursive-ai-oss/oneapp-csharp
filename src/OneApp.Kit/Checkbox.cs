using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A box that is checked or not.</summary>
/// <remarks>
/// A click, or Space, asks for the opposite value. With <see cref="OnCheckedChange"/> set the box is controlled: it calls the handler with
/// the requested value and shows only what <see cref="Checked"/> says, so a parent that refuses the change leaves the box as it was
/// (<c>Checked="{x}"</c> and <c>OnCheckedChange="{v => x = v}"</c>). Without a handler the box keeps its own state.
/// The element is a button with <c>role="checkbox"</c> and <c>aria-checked</c>, so a <see cref="Label"/> with <see cref="Label.For"/> activates it.
/// All members are for the UI thread.
/// </remarks>
public partial class Checkbox
{
    /// <summary>Whether the box is checked.</summary>
    [Param]
    public partial bool Checked { get; set; }

    /// <summary>Whether the box is dimmed and takes no input.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>Whether the value is wrong: draws the destructive border and sets <c>aria-invalid</c>.</summary>
    [Param]
    public partial bool Invalid { get; set; }

    /// <summary>The element id, so a <see cref="Label"/> can name it; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The accessible name for a box without a visible label; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>Called with the new value after the person flips the box. Not called while <see cref="Disabled"/>.</summary>
    [Param]
    public partial Action<bool>? OnCheckedChange { get; set; }

    private void Toggle()
    {
        if (Disabled)
        {
            return;
        }

        if (OnCheckedChange is { } changed)
        {
            // Controlled: the parent decides, and a value it accepts comes back through Checked.
            changed(!Checked);
            return;
        }

        Checked = !Checked;
    }
}
