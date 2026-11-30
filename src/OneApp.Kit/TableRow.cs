using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A row of a <see cref="Table"/> (a <c>tr</c>) with a rule under it. It is tinted under the pointer, and more so while <see cref="Selected"/>.
/// </summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class TableRow
{
    /// <summary>
    /// Whether the app has selected this row. A selected row is tinted, has <c>data-state="selected"</c> and <c>aria-selected="true"</c>; an unselected row has neither,
    /// so a table that is not selectable says nothing about selection.
    /// </summary>
    [Param]
    public partial bool Selected { get; set; }
}
