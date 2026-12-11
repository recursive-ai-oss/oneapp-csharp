using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The cells of one row of a <see cref="DataTable"/>. Internal to the kit.</summary>
internal partial class DataTableRow
{
    private List<DataCellView>? _cells;

    [Param(Required = true)]
    public partial IReadOnlyList<DataColumn> Columns { get; set; }

    [Param]
    public partial int Index { get; set; }

    [Param]
    public partial string? GridTemplate { get; set; }

    public DataTableRow() => Columns = [];

    // Built when the row is first drawn, once: a cell's component is mounted once and lives as long as the row.
    private IReadOnlyList<DataCellView> Cells => _cells ??= Columns.Select(c => new DataCellView(c, c.Cell is null ? c.Text?.Invoke(Index) ?? "" : null, c.Cell?.Invoke(Index))).ToList();
}

/// <summary>One cell of a <see cref="DataTableRow"/>: text or a component.</summary>
internal sealed record DataCellView(DataColumn Column, string? Text, Component? Content);
