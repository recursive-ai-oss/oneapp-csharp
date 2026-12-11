using OneUI.Components;

namespace OneApp.Kit;

/// <summary>Which way a <see cref="DataTable"/> column is sorted, as its heading shows.</summary>
public enum ColumnSort
{
    /// <summary>Not sorted by this column.</summary>
    None,

    /// <summary>Smallest first.</summary>
    Ascending,

    /// <summary>Largest first.</summary>
    Descending,
}

/// <summary>One column of a <see cref="DataTable"/>: its heading, its width and how a row's cell is made.</summary>
/// <remarks>Set <see cref="Text"/> for a cell of plain text or <see cref="Cell"/> for a cell of components (a badge, a button, a menu); with both, <see cref="Cell"/> wins. All members are for the UI thread.</remarks>
public sealed class DataColumn
{
    private string? _id;

    /// <summary>Creates a column.</summary>
    /// <param name="header">The heading text.</param>
    /// <param name="text">Gives row <c>i</c>'s cell text; null when <see cref="Cell"/> is used.</param>
    /// <exception cref="ArgumentNullException"><paramref name="header"/> is null.</exception>
    public DataColumn(string header, Func<int, string>? text = null)
    {
        Header = header ?? throw new ArgumentNullException(nameof(header));
        Text = text;
    }

    /// <summary>The heading text; also the accessible name of the column.</summary>
    public string Header { get; }

    /// <summary>Names the column in sort callbacks and keys its cells. Defaults to <see cref="Header"/>; columns of one table need different ids.</summary>
    public string Id
    {
        get => _id ?? Header;
        init => _id = value;
    }

    /// <summary>
    /// The width of the column as a CSS grid track: a length (<c>120px</c>, <c>8rem</c>), a percentage, or a share of the spare width (<c>1fr</c>, <c>2fr</c>, which never
    /// shrinks below the cell's content width of 0). The default is <c>1fr</c>.
    /// </summary>
    public string Width { get; init; } = "1fr";

    /// <summary>Where the cell text sits horizontally. Use <see cref="CellAlign.End"/> over numbers.</summary>
    public CellAlign Align { get; init; }

    /// <summary>Whether the heading is a button that raises the table's <see cref="DataTable.OnSort"/> callback.</summary>
    public bool Sortable { get; init; }

    /// <summary>Gives the text of row <c>i</c>'s cell. Called when the row comes into view, on the UI thread.</summary>
    public Func<int, string>? Text { get; init; }

    /// <summary>Creates the component of row <c>i</c>'s cell. Called when the row comes into view, on the UI thread.</summary>
    public Func<int, Component>? Cell { get; init; }

    internal string Track => Width.EndsWith("fr", StringComparison.Ordinal) && Width.Length > 2 && char.IsAsciiDigit(Width[0]) ? "minmax(0, " + Width + ")" : Width;
}
