using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A row (or column) of <see cref="ToggleGroupItem"/>s of which one or several can be on, sharing a <see cref="ToggleGroupModel"/>.
/// </summary>
/// <remarks>
/// It is a <c>role="group"</c>; name it with <c>aria-label</c> on the tag. Only one item is in the Tab order and the arrow keys move between the
/// items, as the WAI-ARIA toolbar pattern asks. The items' look and spacing come from the model. Attributes the page writes on the tag that are not parameters go to the group's element. All members are for the UI thread.
/// </remarks>
public partial class ToggleGroup
{
    /// <summary>The shared state. Required.</summary>
    [Param(Required = true)]
    public partial ToggleGroupModel Model { get; set; }

    private string GapPx => (Model.Spacing * 4).ToString(System.Globalization.CultureInfo.InvariantCulture) + "px";

    private bool Vertical => Model.Orientation == Orientation.Vertical;

    private bool Joined => Model.Spacing == 0;

    /// <summary>Creates the group with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public ToggleGroup() => Model = new ToggleGroupModel();
}
