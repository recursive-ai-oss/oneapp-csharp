using OneUI.Components;

namespace OneApp.Kit.Tests;

public sealed record Order(int Number, string Customer, decimal Amount);

public partial class OrdersHost
{
    private readonly List<Order> _orders = Enumerable.Range(1, 50_000).Select(i => new Order(i, $"Customer {i % 97}", i * 1.5m)).ToList();

    public OrdersHost()
    {
        Orders = new VirtualListModel<Order>(_orders) { Selection = ListSelection.One };
        Columns =
        [
            new DataColumn("Order", i => "#" + _orders[i].Number) { Width = "6rem", Sortable = true },
            new DataColumn("Customer", i => _orders[i].Customer) { Sortable = true },
            new DataColumn("Amount", i => "$" + _orders[i].Amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)) { Width = "8rem", Align = CellAlign.End },
        ];
    }

    public VirtualListModel<Order> Orders { get; }

    public IReadOnlyList<DataColumn> Columns { get; }

    public string? SortedBy { get; private set; }

    private void Sorted(DataColumn column, ColumnSort direction)
    {
        SortedBy = column.Id + " " + direction;
        _orders.Sort((a, b) => (column.Id == "Order" ? a.Number.CompareTo(b.Number) : string.CompareOrdinal(a.Customer, b.Customer)) * (direction == ColumnSort.Ascending ? 1 : -1));
        Orders.Invalidate();
    }
}
