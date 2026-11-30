using OneUI.Components;

namespace OneApp.Kit.Gallery;

/// <summary>One row of the invoice table.</summary>
/// <param name="Id">The invoice number.</param>
/// <param name="Status">Paid, Pending or Unpaid.</param>
/// <param name="Method">How it is paid.</param>
/// <param name="Amount">The formatted amount.</param>
public sealed record Invoice(string Id, string Status, string Method, string Amount);

/// <summary>The kit's data components: tables and scroll areas. When <see cref="Show"/> names one demo only that demo is built.</summary>
public partial class DataGallery
{
    private static readonly string[] Names = ["Ornella Binni", "Tom Byrom", "Vladimir Malyavko"];

    /// <summary>A grey 3:4 picture (an SVG data URI), standing in for a photograph.</summary>
    public const string Picture = "data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' width='300' height='400'><rect width='300' height='400' fill='%23d4d4d8'/><circle cx='150' cy='150' r='60' fill='%23a1a1aa'/><rect x='60' y='240' width='180' height='200' rx='90' fill='%23a1a1aa'/></svg>";

    /// <summary>The demo to build: <c>table</c>, <c>table-footer</c>, <c>table-actions</c>, <c>table-selected</c>, <c>scroll-area</c>, <c>scroll-area-horizontal</c> or <c>scroll-area-both</c>. Null builds every demo.</summary>
    [Param]
    public partial string? Show { get; set; }

    /// <summary>All seven invoices.</summary>
    public Invoice[] Invoices { get; } =
    [
        new("INV001", "Paid", "Credit Card", "$250.00"),
        new("INV002", "Pending", "PayPal", "$150.00"),
        new("INV003", "Unpaid", "Bank Transfer", "$350.00"),
        new("INV004", "Paid", "Credit Card", "$450.00"),
        new("INV005", "Paid", "PayPal", "$550.00"),
        new("INV006", "Pending", "Bank Transfer", "$200.00"),
        new("INV007", "Unpaid", "Credit Card", "$300.00"),
    ];

    /// <summary>The first three invoices.</summary>
    public Invoice[] FirstInvoices => [Invoices[0], Invoices[1], Invoices[2]];

    /// <summary>Fifty release tags, newest first.</summary>
    public string[] Tags { get; } = [.. Enumerable.Range(0, 50).Select(i => $"v1.2.0-beta.{50 - i}")];

    /// <summary>Three photographers.</summary>
    public string[] Photographers { get; } = Names;

    /// <summary>Twenty rows of text wider than the area they sit in.</summary>
    public string[] Lines { get; } = [.. Enumerable.Range(1, 20).Select(i => $"Row {i}: the quick brown fox jumps over the lazy dog, again and again, until the line is wide")];

    /// <summary>The row the selected-row demo shows as selected.</summary>
    public string SelectedId { get; } = "INV002";

    private bool Shows(string name) => Show is null || Show == name;
}
