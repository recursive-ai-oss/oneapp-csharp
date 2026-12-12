using OneUI.Components;

namespace AccessibleDataApp;

/// <summary>One row of the table.</summary>
public sealed record Order(int Id, string Item, string Qty);

/// <summary>One link of the list.</summary>
public sealed record Reference(int Id, string Text, string Url);

/// <summary>A table, a list of links and a labelled field, each changed by a button.</summary>
public partial class DataPage
{
    private int _next = 3;
    private int _edits;

    [State]
    public partial List<Order> Rows { get; set; }

    [State]
    public partial List<Reference> Links { get; set; }

    [State]
    public partial string LabelText { get; set; }

    [State]
    public partial string Status { get; set; }

    /// <summary>Makes the page with <paramref name="rows"/> table rows (two by default), to see what an edit costs as the page grows.</summary>
    public DataPage(int rows = 2)
    {
        Rows = [new Order(1, "Apple", "3"), new Order(2, "Pear", "5")];
        for (var i = 3; i <= rows; i++)
        {
            Rows.Add(new Order(i, "Item " + i, "1"));
        }

        _next = Math.Max(3, rows + 1);
        Status = "Ready";
        Links = [new Reference(1, "docs", "/docs")];
        LabelText = "Name";
    }

    private void EditCell()
    {
        _edits++;
        Rows = [Rows[0] with { Item = "Apricot " + _edits }, .. Rows.Skip(1)];
    }

    private void AddRow()
    {
        Rows = [.. Rows, new Order(_next++, "Plum", "1")];
        Status = "Row added";
    }

    private void RemoveRow()
    {
        if (Rows.Count > 0)
        {
            Rows = [.. Rows.Take(Rows.Count - 1)];
            Status = "Row removed";
        }
    }

    private void AddLink()
    {
        Links = [.. Links, new Reference(_next, "link " + _next, "/l" + _next)];
        _next++;
    }

    private void RenameLabel() => LabelText = "Full name";
}
