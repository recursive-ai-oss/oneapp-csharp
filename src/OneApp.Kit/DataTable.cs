using System.Globalization;
using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A table of any number of rows: a heading row that stays at the top and rows built only as they come into view, in shadcn/ui's data-table look. It is a
/// <see cref="VirtualList"/> (so the same <see cref="VirtualListModel"/> drives the rows, the selection and the scrolling) with a heading and cells in columns.
/// </summary>
/// <remarks>
/// <para>Sorting is the app's: a <see cref="DataColumn.Sortable"/> heading raises <see cref="OnSort"/> with the column and direction, the app orders its data and calls
/// <see cref="VirtualListModel.Reset(int)"/> (or <see cref="VirtualListModel.Invalidate"/>), and the table shows the arrow. To the platform's accessibility API it is a <c>grid</c> with
/// <c>aria-rowcount</c>, <c>aria-rowindex</c> on every row and <c>aria-sort</c> on the sorted heading.</para>
/// <para>Rows are one fixed height, <see cref="RowHeight"/>, and columns are CSS grid tracks, so every row lines up with the heading however many rows are built. All members are for the UI thread.</para>
/// </remarks>
public partial class DataTable
{
    private string? _sortColumn;
    private ColumnSort _sortDirection;
    private Func<int, Component>? _rowTemplate;

    /// <summary>The rows, selection and scrolling. Required.</summary>
    [Param(Required = true)]
    public partial VirtualListModel Model { get; set; }

    /// <summary>The columns, left to right. Required; changing them after rows were built shows in rows built afterwards, so call <see cref="VirtualListModel.Invalidate"/> as well.</summary>
    [Param(Required = true)]
    public partial IReadOnlyList<DataColumn> Columns { get; set; }

    /// <summary>The height of a data row in CSS pixels, its 1 px rule included. The default is 37, the height of a shadcn/ui table row.</summary>
    [Param]
    public partial double RowHeight { get; set; }

    /// <summary>The height of the table as a CSS length (<c>24rem</c> by default).</summary>
    [Param]
    public partial string? Height { get; set; }

    /// <summary>The width of the table as a CSS length; null for the width the layout gives it.</summary>
    [Param]
    public partial string? Width { get; set; }

    /// <summary>Whether the table has a 1 px border and rounded corners, as shadcn/ui's data table does. The default is true.</summary>
    [Param]
    public partial bool Bordered { get; set; }

    /// <summary>The accessible name of the table.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>A CSS length the table is at least as wide as, so narrow windows scroll sideways instead of squeezing the columns; null for none.</summary>
    [Param]
    public partial string? MinWidth { get; set; }

    /// <summary>The id of the column the data is sorted by, shown on its heading; null to show the table's own last click.</summary>
    [Param]
    public partial string? SortColumn { get; set; }

    /// <summary>The direction of <see cref="SortColumn"/>.</summary>
    [Param]
    public partial ColumnSort SortDirection { get; set; }

    /// <summary>Called when the person presses a sortable heading, with the column and the direction asked for (ascending first, then flipping). The table shows the arrow at once.</summary>
    [Param]
    public partial Action<DataColumn, ColumnSort>? OnSort { get; set; }

    /// <summary>Counts sort changes made by clicking, so the headings are read again.</summary>
    [State]
    private partial int Clicks { get; set; }

    /// <summary>Creates a table over no rows and no columns.</summary>
    public DataTable()
    {
        Model = new VirtualListModel();
        Columns = [];
        RowHeight = 37;
        Height = "24rem";
        Bordered = true;
    }

    private const double HeadingHeight = 41;

    private static double HeaderHeight => HeadingHeight;

    private string GridTemplate => string.Join(' ', Columns.Select(c => c.Track));

    private Func<int, Component> RowTemplate => _rowTemplate ??= i => new DataTableRow { Columns = Columns, Index = i, GridTemplate = GridTemplate };

    private IReadOnlyList<DataHeading> Headings
    {
        get
        {
            _ = Clicks;
            string? sorted = SortColumn ?? _sortColumn;
            ColumnSort dir = SortColumn is not null ? SortDirection : _sortDirection;
            var list = new List<DataHeading>(Columns.Count);
            foreach (DataColumn c in Columns)
            {
                ColumnSort d = c.Sortable && sorted == c.Id ? dir : ColumnSort.None;
                list.Add(new DataHeading(c, d, d switch { ColumnSort.Ascending => "ascending", ColumnSort.Descending => "descending", _ => c.Sortable ? "none" : null }));
            }

            return list;
        }
    }

    private void HeadingClicked(DataColumn column)
    {
        if (!column.Sortable)
        {
            return;
        }

        string? sorted = SortColumn ?? _sortColumn;
        ColumnSort now = SortColumn is not null ? SortDirection : _sortDirection;
        ColumnSort next = sorted == column.Id && now == ColumnSort.Ascending ? ColumnSort.Descending : ColumnSort.Ascending;
        _sortColumn = column.Id;
        _sortDirection = next;
        Clicks++;
        OnSort?.Invoke(column, next);
    }

    private static string Px(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture) + "px";
}

/// <summary>A heading of a <see cref="DataTable"/> with the sort it shows.</summary>
internal sealed record DataHeading(DataColumn Column, ColumnSort Sort, string? AriaSort);
