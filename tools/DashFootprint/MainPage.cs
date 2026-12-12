using OneApp.Kit;
using OneUI.Components;

namespace DashFootprint;

public sealed record Order(int Number, string Customer, decimal Amount);
public sealed record Bar(int X, int H);

public partial class MainPage
{
    private readonly List<Order> _all;
    private List<Order> _shown;

    [State] private partial bool Dark { get; set; }
    [State] private partial string Filter { get; set; }
    [State] private partial string Status { get; set; }
    [State] private partial string Note { get; set; }
    [State] private partial IReadOnlyList<Bar> Bars { get; set; }

    public TabsModel TabModel { get; } = new("orders");
    public VirtualListModel<Order> Orders { get; }
    public IReadOnlyList<DataColumn> Columns { get; }

    public MainPage(int rows)
    {
        _all = Enumerable.Range(1, rows).Select(i => new Order(i, $"Customer {i % 97}", i * 1.5m)).ToList();
        Filter = ""; Status = "ready"; Note = "";
        _shown = _all;
        Bars = Enumerable.Range(0, 20).Select(i => new Bar(i * 20, 10 + (i * 37) % 140)).ToList();
        Orders = new VirtualListModel<Order>(_shown) { Selection = ListSelection.One };
        Columns =
        [
            new DataColumn("Order", i => "#" + _shown[i].Number) { Width = "6rem", Sortable = true },
            new DataColumn("Customer", i => _shown[i].Customer) { Sortable = true },
            new DataColumn("Amount", i => "$" + _shown[i].Amount.ToString("0.00")) { Width = "8rem", Align = CellAlign.End },
        ];
    }

    private void SetFilter(string v)
    {
        Filter = v;
        _shown = v.Length == 0 ? _all : _all.Where(o => o.Customer.Contains(v, StringComparison.OrdinalIgnoreCase)).ToList();
        Orders.Reset(_shown.Count);
        Status = _shown.Count + " rows";
    }

    private void Sorted(DataColumn c, ColumnSort d)
    {
        var s = d == ColumnSort.Ascending ? 1 : -1;
        _shown = _shown.ToList();
        _shown.Sort((a, b) => (c.Id == "Order" ? a.Number.CompareTo(b.Number) : string.CompareOrdinal(a.Customer, b.Customer)) * s);
        Orders.Invalidate();
        Status = "sorted " + c.Id;
    }
}
