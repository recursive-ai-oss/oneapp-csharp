using OneUI.Components;

namespace OneApp.Kit;

/// <summary>An on/off toggle.</summary>
/// <remarks>
/// Behaves like <see cref="Checkbox"/> (controlled when <see cref="OnCheckedChange"/> is set, otherwise it keeps its own state) with
/// <c>role="switch"</c>. All members are for the UI thread.
/// </remarks>
public partial class Switch
{
    /// <summary>Whether the switch is on.</summary>
    [Param]
    public partial bool Checked { get; set; }

    /// <summary>Whether the switch is dimmed and takes no input.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>The size: <see cref="ControlSize.Default"/> or <see cref="ControlSize.Sm"/>.</summary>
    [Param]
    public partial ControlSize Size { get; set; }

    /// <summary>The element id, so a <see cref="Label"/> can name it; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The accessible name for a switch without a visible label; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>Called with the new value after the person flips the switch. Not called while <see cref="Disabled"/>.</summary>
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
