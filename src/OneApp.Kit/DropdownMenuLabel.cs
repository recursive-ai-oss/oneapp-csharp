using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A small heading above a group of items in a <see cref="DropdownMenu"/>.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class DropdownMenuLabel
{
    /// <summary>Whether the label is indented to line up with items that have an indicator.</summary>
    [Param]
    public partial bool Inset { get; set; }
}
