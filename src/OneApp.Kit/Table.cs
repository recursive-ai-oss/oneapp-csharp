using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A data table: a real <c>table</c> element in a container that scrolls sideways when the table is wider than the space it has. Build it from
/// <see cref="TableHeader"/>, <see cref="TableBody"/>, <see cref="TableFooter"/>, <see cref="TableRow"/>, <see cref="TableHead"/>, <see cref="TableCell"/> and
/// <see cref="TableCaption"/>, which map one to one onto the HTML table elements, so assistive technology reads rows and columns as usual.
/// </summary>
/// <remarks>All members are for the UI thread. The kit adds no sorting, paging or selection logic: the app decides which rows are <see cref="TableRow.Selected"/>.</remarks>
public partial class Table
{
    /// <summary>The accessible name of the table, when it has no <see cref="TableCaption"/>; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>The id of the element that describes the table; null for none.</summary>
    [Param]
    public partial string? AriaDescribedBy { get; set; }
}
