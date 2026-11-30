using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A data cell (a <c>td</c>) of a <see cref="Table"/>, padded 8 px and on one line.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class TableCell
{
    /// <summary>Where the text sits horizontally. Use <see cref="CellAlign.End"/> over a column of numbers.</summary>
    [Param]
    public partial CellAlign Align { get; set; }

    /// <summary>Whether the text is medium weight, as the identifying first column of a table often is.</summary>
    [Param]
    public partial bool Medium { get; set; }

    /// <summary>The number of columns the cell spans; values below 2 mean one.</summary>
    [Param]
    public partial int ColSpan { get; set; }
}
