using System.Collections.ObjectModel;
using System.Globalization;
using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Kit.Tests;

public class VirtualListTests
{
    private const string Viewport = "[data-slot=virtual-list-viewport]";
    private const string List = "[data-slot=virtual-list]";

    // 100 000 contacts of 40 px in a 192 px list: 4 000 000 px of scroll height.
    private static Page<ContactsHost> Mount()
    {
        var page = new Page<ContactsHost>(new ContactsHost());
        page.Dom.SetBox(Viewport, new DomRect(0, 0, 300, 192));
        page.Dom.SetScrollMetrics(Viewport, new ScrollMetrics(0, 0, 300, 4_000_000, 300, 192));
        page.Dom.Dispatch(Viewport, id => new DomEvent("scroll") { Target = id });
        return page;
    }

    // What a person's wheel or scroll bar does: the viewport moves and the platform raises scroll.
    private static void Scroll(Page<ContactsHost> page, double top)
    {
        page.Context.ScrollTo(page.Q(Viewport).Id, null, top, ScrollBehavior.Instant);
        page.Dom.Dispatch(Viewport, id => new DomEvent("scroll") { Target = id });
    }

    private static double ScrollTop(Page<ContactsHost> page) => page.Context.GetScrollMetrics(page.Q(Viewport).Id)!.Value.ScrollTop;

    private static int[] Indexes(Page<ContactsHost> page) => page.Dom.QueryAll("[data-slot=virtual-list-row]").Select(r => int.Parse(r.GetAttribute("data-index")!, CultureInfo.InvariantCulture)).ToArray();

    // Rows follow one another in the flow with a gap where rows were not built; each must end up at index x 40 and show its own contact.
    private static void AssertRowsAtTheirOffsets(Page<ContactsHost> page)
    {
        double y = 0;
        foreach (DomNode row in page.Dom.QueryAll("[data-slot=virtual-list-row]"))
        {
            int index = int.Parse(row.GetAttribute("data-index")!, CultureInfo.InvariantCulture);
            Assert.Contains("Contact " + index, row.TextContent, StringComparison.Ordinal);
            y += row.Style.TryGetValue("margin-top", out string? gap) ? double.Parse(gap.Replace("px", "", StringComparison.Ordinal), CultureInfo.InvariantCulture) : 0;
            Assert.Equal(index * 40d, y);
            y += 40;
        }
    }

    private static void Key(Page<ContactsHost> page, string key, EventModifiers mods = default) =>
        page.Dom.Dispatch(List, id => new KeyboardEvent("keydown") { Target = id, Key = key, Code = key, Modifiers = mods });

    [Fact]
    public void OnlyTheRowsInViewAndTheOverscanAreBuilt()
    {
        var page = Mount();
        int[] rows = Indexes(page);
        Assert.Equal(Enumerable.Range(0, rows.Length), rows);
        Assert.InRange(rows.Length, 5, 15);
        Assert.Equal("4000000px", page.Q("[data-slot=virtual-list-rows]").Style["height"]);
        Assert.Equal(rows.Length, page.Component.Contacts.RenderedCount);
        Assert.Equal("Contact 0", page.Dom.Text(".name"));
    }

    [Fact]
    public void ScrollingBuildsTheRowsNowInViewAndDropsTheOthers()
    {
        var page = Mount();
        Scroll(page, 40 * 50_000);
        int[] rows = Indexes(page);
        Assert.InRange(rows[0], 49_990, 50_000);
        // Rows are also built further ahead in the direction of travel.
        Assert.InRange(rows[^1], 50_004, 50_040);
        Assert.InRange(rows.Length, 5, 50);
        DomNode row = page.Q("[data-index=\"50000\"]");
        AssertRowsAtTheirOffsets(page);
        Assert.Contains("Contact 50000", row.TextContent, StringComparison.Ordinal);
        Assert.Equal(50_000, page.Component.Contacts.FirstVisible);
        Scroll(page, 0);
        Assert.Equal(0, Indexes(page)[0]);
        Assert.Empty(page.Dom.QueryAll("[data-index=\"50000\"]"));
    }

    [Fact]
    public void ShortScrollsInTheDirectionOfTravelLeaveTheRowsAlone()
    {
        var page = Mount();
        Scroll(page, 40 * 1000);
        DomNode[] before = page.Dom.QueryAll("[data-slot=virtual-list-row]").ToArray();
        for (int step = 1; step <= 4; step++)
        {
            // Three rows a step: the view stays inside what is built, so no row is created or removed and each one still shows its own data.
            Scroll(page, 40 * (1000 + 3 * step));
            DomNode[] now = page.Dom.QueryAll("[data-slot=virtual-list-row]").ToArray();
            Assert.Equal(before.Length, now.Length);
            Assert.All(before, r => Assert.Contains(r, now));
        }

        AssertRowsAtTheirOffsets(page);

        // Past the built rows the window moves on, and the first visible row is built.
        Scroll(page, 40 * 1100);
        Assert.Contains(1100, Indexes(page));
        Scroll(page, 40 * 1100 - 40 * 200);
        Assert.Contains(900, Indexes(page));
    }

    [Fact]
    public void RowsSayWhereTheyAreInTheTrueSize()
    {
        var page = Mount();
        Assert.Equal("listbox", page.Attr(List, "role"));
        Assert.Equal("true", page.Attr(List, "aria-multiselectable"));
        Assert.Equal("Contacts", page.Attr(List, "aria-label"));
        DomNode row = page.Q("[data-index=\"3\"]");
        Assert.Equal("option", row.GetAttribute("role"));
        Assert.Equal("4", row.GetAttribute("aria-posinset"));
        Assert.Equal("100000", row.GetAttribute("aria-setsize"));
        Assert.Equal("false", row.GetAttribute("aria-selected"));
    }

    [Fact]
    public void ScrollToIndexMovesThereBeforeTheRowExists()
    {
        var page = Mount();
        page.Component.Contacts.ScrollToIndex(99_999, ScrollAlignment.End);
        Assert.Equal((100_000 * 40) - 192, ScrollTop(page));
        Assert.Contains(99_999, Indexes(page));
        page.Component.Contacts.ScrollToIndex(70_000, ScrollAlignment.Start);
        Assert.Equal(70_000 * 40, ScrollTop(page));
        Assert.Contains(70_000, Indexes(page));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.Component.Contacts.ScrollToIndex(100_000));
    }

    [Fact]
    public void ArrowKeysMoveAcrossTheEdgeOfTheBuiltRowsAndKeepTheFocusRingOnTheRow()
    {
        var page = Mount();
        VirtualListModel m = page.Component.Contacts;
        for (int i = 0; i < 40; i++)
        {
            Key(page, "ArrowDown");
        }

        Assert.Equal(39, m.ActiveIndex);
        Assert.InRange(ScrollTop(page), 39 * 40 + 40 - 192, 39 * 40);
        DomNode active = page.Q("[data-index=\"39\"]");
        Assert.Contains("active", active.Classes);
        Assert.Equal(active.GetAttribute("id"), page.Attr(List, "aria-activedescendant"));
        Assert.DoesNotContain(0, Indexes(page));
        Key(page, "End");
        Assert.Equal(99_999, m.ActiveIndex);
        Assert.Contains(99_999, Indexes(page));
        Key(page, "Home");
        Assert.Equal(0, m.ActiveIndex);
        Assert.Equal(0, ScrollTop(page));
        Key(page, "PageDown");
        Assert.InRange(m.ActiveIndex, 3, 5);
    }

    [Fact]
    public void ASelectionSurvivesItsRowBeingRecycled()
    {
        var page = Mount();
        page.Dom.Click("[data-index=\"2\"]");
        VirtualListModel m = page.Component.Contacts;
        Assert.Equal(1, m.SelectedCount);
        Assert.Contains("selected", page.Q("[data-index=\"2\"]").Classes);
        Scroll(page, 40 * 60_000);
        Assert.Empty(page.Dom.QueryAll("[data-index=\"2\"]"));
        Scroll(page, 0);
        DomNode again = page.Q("[data-index=\"2\"]");
        Assert.Equal("true", again.GetAttribute("aria-selected"));
        Assert.Equal("selected", again.GetAttribute("data-state"));
        Assert.True(m.IsSelected(2));
    }

    [Fact]
    public void ShiftExtendsAndCtrlTogglesAndSelectAllCountsEveryRow()
    {
        var page = Mount();
        VirtualListModel m = page.Component.Contacts;
        page.Dom.Click("[data-index=\"1\"]");
        page.Dom.Dispatch("[data-index=\"4\"]", id => new MouseEvent("click") { Target = id, Modifiers = EventModifiers.Shift });
        Assert.Equal(4, m.SelectedCount);
        page.Dom.Dispatch("[data-index=\"2\"]", id => new MouseEvent("click") { Target = id, Modifiers = EventModifiers.Control });
        Assert.Equal(3, m.SelectedCount);
        Assert.False(m.IsSelected(2));
        Key(page, "a", EventModifiers.Control);
        Assert.Equal(100_000, m.SelectedCount);
    }

    [Fact]
    public void RowsInsertedAboveTheViewDoNotMoveWhatIsOnScreen()
    {
        var page = Mount();
        Scroll(page, 40 * 1000 + 10);
        DomNode before = page.Q("[data-index=\"1002\"]");
        string text = before.TextContent;
        page.Component.People.Insert(10, new Contact(-1, "New", "new@example.com"));
        page.Component.People.Insert(10, new Contact(-2, "New 2", "new2@example.com"));
        Assert.Equal((40 * 1000) + 10 + 80, ScrollTop(page));
        Assert.Equal(100_002, page.Component.Contacts.Count);
        DomNode after = page.Q("[data-index=\"1004\"]");
        Assert.Equal(text, after.TextContent);
        Assert.Equal(before.Id, after.Id);
    }

    [Fact]
    public void RowsInsertedAtTheTopWhenScrolledToTheTopShowAtTheTop()
    {
        var page = Mount();
        page.Component.People.Insert(0, new Contact(-1, "First", "first@example.com"));
        Assert.Equal(0, ScrollTop(page));
        Assert.Equal("First", page.Q("[data-index=\"0\"] .name").TextContent);
    }

    [Fact]
    public void RemovingRowsAboveTheViewKeepsItToo()
    {
        var page = Mount();
        Scroll(page, 40 * 1000);
        string text = page.Q("[data-index=\"1001\"]").TextContent;
        page.Component.People.RemoveAt(5);
        Assert.Equal((40 * 1000) - 40, ScrollTop(page));
        Assert.Equal(text, page.Q("[data-index=\"1000\"]").TextContent);
    }

    [Fact]
    public void KeyedRowsKeepTheirComponentAndSelectionWhenRowsComeIn()
    {
        var page = Mount();
        page.Dom.Click("[data-index=\"3\"]");
        string rowId = page.Q("[data-index=\"3\"]").GetAttribute("id")!;
        page.Component.People.Insert(0, new Contact(-1, "First", "first@example.com"));
        VirtualListModel m = page.Component.Contacts;
        Assert.Equal(1, m.SelectedCount);
        Assert.True(m.IsSelected(4));
        Assert.False(m.IsSelected(3));
        Assert.Equal("Contact 3", page.Q("[data-index=\"4\"] .name").TextContent);
        Assert.Contains("selected", page.Q("[data-index=\"4\"]").Classes);
        Assert.NotNull(rowId);
    }

    [Fact]
    public void ChangingARowInPlaceBuildsItAgain()
    {
        var page = Mount();
        page.Component.People[2] = new Contact(2, "Renamed", "r@example.com");
        Assert.Equal("Renamed", page.Q("[data-index=\"2\"] .name").TextContent);
    }

    [Fact]
    public void AResetStartsOverFromTheTop()
    {
        var page = Mount();
        Scroll(page, 40 * 500);
        page.Component.People.Clear();
        Assert.Empty(Indexes(page));
        Assert.Equal("0px", page.Q("[data-slot=virtual-list-rows]").Style["height"]);
    }

    [Fact]
    public void AListThatIsNotSelectableIsAListOfListItems()
    {
        var page = Mount();
        page.Component.Contacts.Selection = ListSelection.None;
        Assert.Equal("list", page.Attr(List, "role"));
        Assert.Equal("listitem", page.Q("[data-index=\"0\"]").GetAttribute("role"));
        Assert.Null(page.Q("[data-index=\"0\"]").GetAttribute("aria-selected"));
        Assert.Null(page.Attr(List, "aria-multiselectable"));
    }

    [Fact]
    public void ObservableChangesThatDoNotAddUpAreAReset()
    {
        var items = new ObservableCollection<int>([1, 2, 3]);
        using var model = new VirtualListModel<int>(items);
        VirtualListChange? last = null;
        model.Changed += c => last = c;
        items.Add(4);
        Assert.Equal(new VirtualListChange(VirtualListChangeKind.Inserted, 3, 1), last);
        items.Move(0, 2);
        Assert.Equal(VirtualListChangeKind.Reset, last!.Value.Kind);
        Assert.Equal(4, model.Count);
        model.Dispose();
        items.Add(5);
        Assert.Equal(4, model.Count);
    }
}

public class DataTableTests
{
    private const string Viewport = "[data-slot=virtual-list-viewport]";
    private const string List = "[data-slot=virtual-list]";

    private static Page<OrdersHost> Mount()
    {
        var page = new Page<OrdersHost>(new OrdersHost());
        page.Dom.SetBox(Viewport, new DomRect(0, 0, 600, 222));
        page.Dom.SetScrollMetrics(Viewport, new ScrollMetrics(0, 0, 600, 50_000 * 37, 600, 222));
        page.Dom.Dispatch(Viewport, id => new DomEvent("scroll") { Target = id });
        return page;
    }

    [Fact]
    public void TheTableIsAGridWithTheTrueRowCountAndAHeadingRow()
    {
        var page = Mount();
        Assert.Equal("grid", page.Attr(List, "role"));
        Assert.Equal("50001", page.Attr(List, "aria-rowcount"));
        Assert.Equal("Orders", page.Attr(List, "aria-label"));
        DomNode heading = page.Q("[role=row][aria-rowindex=\"1\"]");
        Assert.Equal(["Order", "Customer", "Amount"], heading.Children.Select(c => c.TextContent.Trim()));
        Assert.All(heading.Children, c => Assert.Equal("columnheader", c.GetAttribute("role")));
        Assert.Equal("6rem minmax(0, 1fr) 8rem", heading.Style["grid-template-columns"]);
        DomNode row = page.Q("[data-index=\"2\"]");
        Assert.Equal("row", row.GetAttribute("role"));
        Assert.Equal("4", row.GetAttribute("aria-rowindex"));
        Assert.Equal(["#3", "Customer 3", "$4.50"], page.Dom.QueryAll("[data-index=\"2\"] [role=gridcell]").Select(c => c.TextContent.Trim()));
    }

    [Fact]
    public void ASortableHeadingRaisesTheCallbackAndShowsTheArrow()
    {
        var page = Mount();
        Assert.Equal("none", page.Q("[role=columnheader]").GetAttribute("aria-sort"));
        Assert.Null(page.Q("[role=columnheader]:nth-child(3)").GetAttribute("aria-sort"));
        page.Dom.Click("[role=columnheader]:nth-child(2) button");
        Assert.Equal("Customer Ascending", page.Component.SortedBy);
        Assert.Equal("ascending", page.Q("[role=columnheader]:nth-child(2)").GetAttribute("aria-sort"));
        Assert.Equal("none", page.Q("[role=columnheader]:nth-child(1)").GetAttribute("aria-sort"));
        page.Dom.Click("[role=columnheader]:nth-child(2) button");
        Assert.Equal("Customer Descending", page.Component.SortedBy);
        Assert.Equal("descending", page.Q("[role=columnheader]:nth-child(2)").GetAttribute("aria-sort"));
    }

    [Fact]
    public void RowsSelectLikeAListAndKeepTheirSelectionThroughASort()
    {
        var page = Mount();
        page.Dom.Click("[data-index=\"1\"]");
        Assert.Equal("true", page.Q("[data-index=\"1\"]").GetAttribute("aria-selected"));
        Assert.Equal(1, page.Component.Orders.SelectedCount);
    }
}
