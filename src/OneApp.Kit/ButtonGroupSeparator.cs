using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A divider between the buttons of a <see cref="ButtonGroup"/>; use it between two buttons that have no border of their own, such as secondary ones.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class ButtonGroupSeparator
{
    /// <summary>The direction of the line: vertical (the default) in a horizontal group.</summary>
    [Param]
    public partial Orientation Orientation { get; set; }

    /// <summary>Creates a vertical separator.</summary>
    public ButtonGroupSeparator() => Orientation = Orientation.Vertical;
}
