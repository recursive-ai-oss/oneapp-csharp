using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A heading cell (a <c>th</c>) of a <see cref="Table"/>: 40 px high, medium weight, on one line.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class TableHead
{
    /// <summary>Where the text sits horizontally. Use <see cref="CellAlign.End"/> over a column of numbers.</summary>
    [Param]
    public partial CellAlign Align { get; set; }

    /// <summary>What the heading labels: its column (the default) or its row.</summary>
    [Param]
    public partial TableScope Scope { get; set; }

    /// <summary>
    /// The width of the column as a CSS length (<c>100px</c>), for a column that should not take its share of the spare width; null leaves it to the table.
    /// A table's columns follow the widest width any of their cells asks for.
    /// </summary>
    [Param]
    public partial string? Width { get; set; }

    /// <summary>The number of columns the cell spans; values below 2 mean one.</summary>
    [Param]
    public partial int ColSpan { get; set; }
}
