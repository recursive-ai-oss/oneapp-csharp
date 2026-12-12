using System.Diagnostics;
using System.Globalization;
using System.Text;
using OneApp.Accessibility;
using OnePlatform;
using OnePlatform.Accessibility;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneApp.Tests;

// A picture made for a platform's accessibility service makes the children of an object with very many as they are asked for. Whatever a client
// reads from it must be what the same picture gives with every object made, before and after the page changes.
public sealed partial class AtspiLiveTests
{
    private static string BigPage(int rows) => BigPage(rows, "");

    private static string BigPage(int rows, string extra)
    {
        var html = new StringBuilder("<!DOCTYPE html><body style=\"margin:0;font:14px/20px sans-serif\"><h1 id=t>Orders</h1><label id=lb for=f>Name</label><input id=f value=abc>");
        html.Append("<table id=tbl><caption>All</caption><thead><tr><th>Id<th>Item<th>Qty</tr></thead><tbody id=tb>");
        for (var i = 0; i < rows; i++)
        {
            html.Append(CultureInfo.InvariantCulture, $"<tr><td>{i}<td>Item {i}<td colspan=1>1</tr>");
        }

        html.Append("</tbody></table><div class=wrap><div class=inner id=inner>");
        for (var i = 0; i < rows; i++)
        {
            html.Append(CultureInfo.InvariantCulture, $"<p class=row><button id=b{i}>Go {i}</button></p>");
        }

        html.Append("</div></div><ul id=list>");
        for (var i = 0; i < rows; i++)
        {
            html.Append(CultureInfo.InvariantCulture, $"<li>row {i}</li>");
        }

        html.Append("</ul>").Append(extra).Append("</body>");
        return html.ToString();
    }

    // What a platform client reads from each object, with the neighbours named by key (the numbers depend on the order objects were made in).
    private static string PlatformDump(AtspiSnapshot s)
    {
        s.MakeAllObjects();
        var sb = new StringBuilder();
        foreach (var n in s.ById.Values.OrderBy(n => n.Key, StringComparer.Ordinal))
        {
            var a = AccessibilityMap.ToNode(n);
            sb.Append(n.Key).Append(" parent=").Append(n.Parent?.Key).Append(" idx=").Append(n.IndexInParent).Append(" kids=").AppendJoin(',', n.Children.Select(c => c.Key))
                .Append(" role=").Append(a.Role).Append(" name=").Append(a.Name).Append(" desc=").Append(a.Description).Append(" ph=").Append(a.Placeholder)
                .Append(" value=").Append(a.Value).Append(" num=").Append(a.NumberValue).Append('/').Append(a.Minimum).Append('/').Append(a.Maximum)
                .Append(" states=").Append(a.States).Append(" actions=").Append(a.Actions).Append(" bounds=").Append(a.Bounds).Append(" level=").Append(a.Level)
                .Append(" live=").Append(a.Live).Append(" text=").Append(a.Text).Append(" sel=").Append(a.SelectionStart).Append('-').Append(a.SelectionEnd)
                .Append(" table=").Append(a.RowCount).Append('x').Append(a.ColumnCount).Append(" cell=").Append(a.RowIndex).Append(',').Append(a.ColumnIndex).Append(',').Append(a.RowSpan).Append(',').Append(a.ColumnSpan)
                .Append(" pos=").Append(n.PosInSet).Append('/').Append(n.SetSize).AppendLine();
        }

        sb.Append("focused=").Append(s.Focused?.Key);
        return sb.ToString();
    }

    // The object for an element, made with the ones around it on the way down from the document.
    private static AtspiNode ObjectFor(AppHost host, AtspiSnapshot s, string selector)
    {
        var dom = host.Page!.NodeOf(host.Page.MutableDocument!.Root.QuerySelector(selector));
        s.MakeFor(host.MainWindow, dom);
        return s.ById.Values.Single(n => !n.Source.IsNull && host.Page.NodeOf(n.Source) == dom);
    }

    [Fact]
    public void ALazyPictureOfAPageGivesWhatAWholeBuildGives()
    {
        var host = Start(BigPage(40, "<div role=listbox aria-label=Pick><div role=option aria-selected=true>a</div><div role=option>b</div></div>"));
        var whole = AtspiSnapshot.Build(host, "t", IdOf, lazy: true, lazyMinimum: int.MaxValue);
        var lazy = AtspiSnapshot.Build(host, "t", IdOf, lazy: true, lazyMinimum: 3);
        Assert.True(lazy.HasLazy);

        // Asking for one child makes that one only.
        var tb = ObjectFor(host, lazy, "#tbl");
        Assert.Equal(42, tb.ChildCount);
        var before = lazy.ObjectsBuilt;
        var fifth = tb.ChildAt(5)!;
        Assert.Equal(5, fifth.IndexInParent);
        Assert.True(lazy.ObjectsBuilt - before < 12, $"{lazy.ObjectsBuilt - before} objects for one row");
        Assert.True(tb.Lazy is not null);

        Assert.Equal(PlatformDump(whole), PlatformDump(lazy));
        Assert.False(lazy.HasLazy && lazy.ById.Values.Any(n => n.Lazy is not null));
    }

    [Fact]
    public void ALazyPictureFollowsEditsToWhatIsMadeAndWhatIsNot()
    {
        var host = Start(BigPage(40));
        var live = new AtspiLive(host, "t", IdOf, lazy: true, lazyMinimum: 3);
        live.Refresh();
        live.TakeChanges();
        var md = host.Page!.MutableDocument!;
        var tb = md.Root.QuerySelector("#tb");

        // Make a few rows, then change a made cell, an unmade cell, a row's place, the label and the input.
        var snap = live.Current!;
        var tbNode = ObjectFor(host, snap, "#tbl");
        tbNode.ChildAt(2);
        tbNode.ChildAt(3);
        var rebuilds = live.Rebuilds;
        var ops = new List<Action>
        {
            () => md.Root.QuerySelector("#lb").SetTextContent("Name 2"),
            () => tb.FirstChild.NextSibling.NextSibling.FirstChild.SetTextContent("changed 2"),
            () => tb.LastChild.PreviousSibling.FirstChild.NextSibling.SetTextContent("changed unmade"),
            () =>
            {
                var tr = md.CreateElement("tr");
                var td = md.CreateElement("td");
                td.AppendChild(md.CreateTextNode("new"));
                tr.AppendChild(td);
                tb.InsertBefore(tr, tb.FirstChild.NextSibling);
            },
            () => tb.LastChild.Remove(),
            () => md.Root.QuerySelector("#f").SetAttribute("aria-label", "Typed"),
            () => md.Root.QuerySelector("#b30").SetTextContent("Pressed"),

            // A change that reaches most of the page builds the picture again, and the two pictures are compared whole.
            () => md.Root.QuerySelector("body").SetAttribute("style", "margin:0;font:14px/20px sans-serif;color:#336"),
        };
        var step = 0;
        foreach (var op in ops)
        {
            step++;
            op();
            host.Step(0);
            host.Step(0);
            live.Refresh();
            live.TakeChanges();
            var fresh = AtspiSnapshot.Build(host, "t", IdOf, lazy: true, lazyMinimum: int.MaxValue);
            var (want, got) = (PlatformDump(fresh).Split('\n'), PlatformDump(live.Current!).Split('\n'));
            var bad = want.Zip(got).FirstOrDefault(p => p.First != p.Second);
            Assert.True(want.Length == got.Length && bad == default, $"after step {step} (rebuilds {live.Rebuilds - rebuilds}, {live.LastRebuildReason}):\nwant {bad.First}\ngot  {bad.Second}");
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"rebuilds {live.Rebuilds - rebuilds}, patches {live.Patches}");
        Assert.True(live.Patches >= 7);
    }

    [Fact]
    public void ALazyPictureTellsWhatChangedAsAWholeOneDoes()
    {
        var host = Start(BigPage(40));
        var whole = new AtspiLive(host, "t", IdOf, lazy: true, lazyMinimum: int.MaxValue);
        var lazy = new AtspiLive(host, "t", IdOf, lazy: true, lazyMinimum: 3);
        whole.Refresh();
        lazy.Refresh();
        whole.TakeChanges();
        lazy.TakeChanges();
        var md = host.Page!.MutableDocument!;
        var tb = md.Root.QuerySelector("#tb");
        var table = ObjectFor(host, lazy.Current!, "#tbl");
        table.ChildAt(4);
        var ops = new (string Name, Action Do)[]
        {
            ("row insert", () =>
            {
                var tr = md.CreateElement("tr");
                tr.AppendChild(md.CreateElement("td")).AppendChild(md.CreateTextNode("new"));
                tb.InsertBefore(tr, tb.FirstChild.NextSibling);
            }),
            ("row remove", () => tb.LastChild.Remove()),
            ("made cell", () => tb.FirstChild.NextSibling.NextSibling.NextSibling.FirstChild.SetTextContent("changed")),
            ("label", () => md.Root.QuerySelector("#lb").SetTextContent("Name 2")),
        };
        foreach (var (name, op) in ops)
        {
            op();
            host.Step(0);
            host.Step(0);
            var (w, l) = (whole.Refresh(), lazy.Refresh());
            var (we, le) = (Events(whole.TakeChanges(), w).Split('\n'), Events(lazy.TakeChanges(), l).Split('\n'));
            Assert.True(le.All(e => e.Length == 0 || we.Contains(e)), $"{name}: the lazy picture reports {string.Join(" | ", le.Except(we))} that a whole one does not");
            if (name.StartsWith("row", StringComparison.Ordinal))
            {
                Assert.Contains(le, e => e.StartsWith("StructureChanged", StringComparison.Ordinal));
            }

            Assert.Equal(0, lazy.Rebuilds - 1);
        }
    }

    [Fact]
    public void AnEditToAHugeTableKeepsItsRowsUnmadeAndCostsWhatWasChanged()
    {
        var host = Start(BigPage(20000));
        var live = new AtspiLive(host, "t", IdOf, lazy: true);
        live.Refresh();
        live.TakeChanges();
        var md = host.Page!.MutableDocument!;
        var tb = md.Root.QuerySelector("#tb");
        var table = ObjectFor(host, live.Current!, "#tbl");
        var count = table.ChildCount;
        var name = AccessibilityMap.ToNode(table).Name;
        Assert.Equal("All", name);
        var first = table.ChildAt(6)!;
        var built = live.ObjectsBuilt;
        var tr = md.CreateElement("tr");
        tr.AppendChild(md.CreateElement("td")).AppendChild(md.CreateTextNode("new row"));
        tb.InsertBefore(tr, tb.FirstChild.NextSibling.NextSibling);
        host.Step(0);
        host.Step(0);
        var sw = Stopwatch.StartNew();
        live.Refresh();
        var ms = sw.Elapsed.TotalMilliseconds;
        var log = live.TakeChanges();
        TestContext.Current.TestOutputHelper?.WriteLine($"row insert at 20000: refresh {ms:F0} ms, {live.ObjectsBuilt - built} objects, rebuilds {live.Rebuilds - 1}");
        Assert.Equal(0, live.Rebuilds - 1);
        Assert.NotNull(table.Lazy);
        Assert.Equal(count + 1, table.ChildCount);
        Assert.Equal(name, AccessibilityMap.ToNode(table).Name);
        Assert.Equal(20002, AccessibilityMap.ToNode(table).RowCount);
        Assert.True(live.ObjectsBuilt - built < 40, $"{live.ObjectsBuilt - built} objects built");
        Assert.Contains(AccessibilityDiff.Compare(log, live.Current!), c => c.Kind == AccessibilityNotificationKind.StructureChanged && c.Id == table.Id);

        // The made row stays the same object, now one place further down, and the new row is made when it is asked for.
        Assert.Same(first, table.ChildAt(7));
        Assert.Equal(7, first.IndexInParent);
        Assert.Equal("new row", AccessibilityMap.ToNode(table.ChildAt(4)!.ChildAt(0)!).Name);
    }

    [Fact]
    public void ALazyPictureHasTheFocusedElementWhereverItIs()
    {
        var host = Start(BigPage(40));
        var md = host.Page!.MutableDocument!;
        host.Page.Focus(md.Root.QuerySelector("#b37"), cancellationToken: TestContext.Current.CancellationToken);
        host.Step(0);
        host.Step(0);
        var lazy = AtspiSnapshot.Build(host, "t", IdOf, lazy: true, lazyMinimum: 3);
        Assert.Equal("button", lazy.Focused?.AriaRole);
        Assert.Equal("Go 37", lazy.Focused?.Name);
        Assert.Equal(AtspiSnapshot.Build(host, "t", IdOf, lazy: true, lazyMinimum: int.MaxValue).Focused?.Key, lazy.Focused?.Key);
    }

    [Theory]
    [InlineData(20000)]
    [InlineData(100000)]
    public void TheFirstLookAtAHugeTableMakesFewObjectsAndTheProviderAnswersByPosition(int rows)
    {
        var host = Start(BigPage(rows));
        var sw = Stopwatch.StartNew();
        var lazy = AtspiSnapshot.Build(host, "t", IdOf, lazy: true);
        TestContext.Current.TestOutputHelper?.WriteLine($"first look {sw.ElapsedMilliseconds} ms, {lazy.ObjectsBuilt} objects");
        Assert.True(lazy.ObjectsBuilt < 1000, $"{lazy.ObjectsBuilt} objects built by the first look");
        var built = lazy.ObjectsBuilt;
        var tb = ObjectFor(host, lazy, "#tbl");
        Assert.Equal(rows + 2, tb.ChildCount);
        var table = tb;
        var node = AccessibilityMap.ToNode(table);
        Assert.Equal(rows + 1, node.RowCount);
        Assert.Equal(3, node.ColumnCount);
        var last = tb.ChildAt(rows + 1)!;
        var row = AccessibilityMap.ToNode(last);
        Assert.Equal(AccessibleRole.Row, row.Role);
        Assert.Equal(rows, row.RowIndex);
        var cell = AccessibilityMap.ToNode(last.ChildAt(2)!);
        Assert.Equal(AccessibleRole.Cell, cell.Role);
        Assert.Equal(2, cell.ColumnIndex);
        Assert.Equal(rows + 1, last.IndexInParent);
        Assert.True(lazy.ObjectsBuilt - built < 120, $"{lazy.ObjectsBuilt - built} objects for the table's rows read");
    }
}

public sealed class PlatformAccessibilityLazyTests : IDisposable
{
    private readonly AppHost _host;
    private readonly PlatformAccessibility _hub;
    private readonly IAccessibilityProvider _provider;

    public PlatformAccessibilityLazyTests()
    {
        var html = new StringBuilder("<!DOCTYPE html><body style=\"margin:0;font:14px/20px sans-serif\"><button id=first>First</button><table id=tbl><caption>Orders</caption><thead><tr><th>Id<th>Item</tr></thead><tbody>");
        for (var i = 0; i < 3000; i++)
        {
            html.Append(CultureInfo.InvariantCulture, $"<tr><td>{i}<td>Item {i}</tr>");
        }

        html.Append("</tbody></table></body>");
        _host = AppHost.Create(new AppOptions(html.ToString())
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 500,
            Height = 400,
            Title = "Lazy provider",
            AppId = "org.example.LazyProvider",
            Accessibility = AccessibilityMode.Off,
        });
        _host.Step(0);
        _hub = new PlatformAccessibility(_host, AccessibilityMode.On, "Lazy provider", requireSupport: false);
        _hub.Attach(_host.MainWindow);
        _provider = _hub.ProviderOf(_host.MainWindow)!;
    }

    public void Dispose()
    {
        _hub.Dispose();
        _host.Dispose();
    }

    private int Table()
    {
        var root = _provider.RootId;
        for (var i = 0; i < _provider.GetChildCount(root); i++)
        {
            if (_provider.GetNode(_provider.GetChildId(root, i)) is { Role: AccessibleRole.Table } t)
            {
                return t.Id;
            }
        }

        throw new InvalidOperationException("no table");
    }

    [Fact]
    public void AClientWalksAHugeTableAsThePageHasItWithoutTheRowsBeingMade()
    {
        // The table's children are what the page's accessibility tree has: the caption, the head's row group and then the body's rows (an implicit
        // body is no object of its own, as in browsers).
        var table = Table();
        var built = _hub.Snapshot.ObjectsBuilt;
        Assert.Equal(3002, _provider.GetChildCount(table));
        var caption = _provider.GetNode(_provider.GetChildId(table, 0))!;
        Assert.Equal("Orders", _provider.GetNode(caption.Children[0])!.Name);
        Assert.Equal(0, _provider.GetIndexInParent(caption.Id));
        var head = _provider.GetNode(_provider.GetChildId(table, 1))!;
        Assert.Equal(AccessibleRole.RowGroup, head.Role);
        Assert.Equal(table, head.ParentId);
        Assert.Equal(AccessibleRole.Row, _provider.GetNode(head.Children[0])!.Role);
        Assert.Equal(3001, _provider.GetNode(table)!.RowCount);

        var last = _provider.GetChildId(table, 3001);
        Assert.Equal(3001, _provider.GetIndexInParent(last));
        var row = _provider.GetNode(last)!;
        Assert.Equal(AccessibleRole.Row, row.Role);
        Assert.Equal(table, row.ParentId);
        Assert.Equal(3000, row.RowIndex);
        var cell = _provider.GetNode(_provider.GetChildId(last, 1))!;
        Assert.Equal("Item 2999", cell.Name);
        Assert.Equal(1, cell.ColumnIndex);

        // The first and the middle row by the same calls; none of this made the other rows.
        _ = _provider.GetNode(_provider.GetChildId(table, 1500));
        Assert.True(_hub.Snapshot.ObjectsBuilt - built < 60, $"{_hub.Snapshot.ObjectsBuilt - built} objects made");

        // A point on a row finds the row's cell by halving the rows on their tops.
        var mid = _provider.GetNode(_provider.GetChildId(table, 8))!;
        var cellMid = _provider.GetNode(_provider.GetChildId(mid.Id, 1))!;
        var hit = _provider.HitTest(cellMid.Bounds.X + 2, cellMid.Bounds.Y + 2);
        Assert.Equal(cellMid.Id, hit);
        Assert.True(_hub.Snapshot.ObjectsBuilt - built < 120, $"{_hub.Snapshot.ObjectsBuilt - built} objects made");
    }

    [Fact]
    public void ANumberFromAnEarlierPictureStillFindsItsObject()
    {
        var rowId = _provider.GetChildId(Table(), 2000);
        var name = _provider.GetNode(_provider.GetChildId(rowId, 1))!.Name;

        // Building the picture again leaves the row unmade; asking for it by its old number makes it.
        _hub.MarkDirty();
        _host.Page!.MutableDocument!.Root.QuerySelector("body").SetAttribute("style", "margin:0;font:14px/20px sans-serif;color:#336");
        _host.Step(0);
        _host.Step(0);
        _hub.MarkDirty();
        Assert.Equal(AccessibleRole.Row, _provider.GetNode(rowId)!.Role);
        Assert.Equal(name, _provider.GetNode(_provider.GetChildId(rowId, 1))!.Name);
    }
}

// What a platform client reads of a small table with a caption, a head and a body, and of the cells that span rows and columns.
public sealed class PlatformAccessibilityTableShapeTests : IDisposable
{
    private readonly AppHost _host;
    private readonly PlatformAccessibility _hub;
    private readonly IAccessibilityProvider _provider;

    public PlatformAccessibilityTableShapeTests()
    {
        _host = AppHost.Create(new AppOptions("""
            <!DOCTYPE html><body style="margin:0;font:14px/20px sans-serif"><table><caption>Plan</caption>
            <thead><tr><th>Item<th>Qty<th>Note</tr></thead>
            <tbody><tr><td rowspan=2>Tall<td colspan=2>Wide</tr><tr><td>Two<td>2</tr>
            <tr><td rowspan=0>Rest<td>Three<td>3</tr><tr><td>Four<td>4</tr></tbody></table></body>
            """)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 500,
            Height = 400,
            Title = "Shape",
            AppId = "org.example.Shape",
            Accessibility = AccessibilityMode.Off,
        });
        _host.Step(0);
        _hub = new PlatformAccessibility(_host, AccessibilityMode.On, "Shape", requireSupport: false);
        _hub.Attach(_host.MainWindow);
        _provider = _hub.ProviderOf(_host.MainWindow)!;
    }

    public void Dispose()
    {
        _hub.Dispose();
        _host.Dispose();
    }

    private AccessibleNode? Find(int id, Func<AccessibleNode, bool> match)
    {
        if (_provider.GetNode(id) is not { } n)
        {
            return null;
        }

        if (match(n))
        {
            return n;
        }

        for (var i = 0; i < _provider.GetChildCount(id); i++)
        {
            if (Find(_provider.GetChildId(id, i), match) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    [Fact]
    public void ACaptionAHeadGroupAndRowsAreTheTablesChildrenAndCellsSayTheirSpans()
    {
        var table = Find(_provider.RootId, n => n.Role == AccessibleRole.Table)!;
        Assert.Equal(6, _provider.GetChildCount(table.Id)); // caption, head group, four rows
        Assert.Equal(AccessibleRole.RowGroup, _provider.GetNode(_provider.GetChildId(table.Id, 1))!.Role);
        Assert.Equal(5, table.RowCount);
        Assert.Equal(3, table.ColumnCount);

        AccessibleNode Cell(string name) => Find(table.Id, n => n.Role == AccessibleRole.Cell && n.Name == name)!;
        Assert.Equal((2, 1), (Cell("Tall").RowSpan, Cell("Tall").ColumnSpan));
        Assert.Equal((1, 2), (Cell("Wide").RowSpan, Cell("Wide").ColumnSpan));
        Assert.Equal((0, 1), (Cell("Rest").RowSpan, Cell("Rest").ColumnSpan));
        Assert.Equal((1, 1), (Cell("Four").RowSpan, Cell("Four").ColumnSpan));
    }
}

// A span is passed to the platform as the page gives it, however long.
public sealed class PlatformAccessibilityLongSpanTests
{
    [Fact]
    public void ASpanOfTwoThousandRowsReachesThePlatformAsWritten()
    {
        var html = new StringBuilder("<!DOCTYPE html><body style=\"margin:0\"><table><tr><td rowspan=2000 colspan=1500>Long<td>0</tr>");
        for (var i = 1; i < 2000; i++)
        {
            html.Append(CultureInfo.InvariantCulture, $"<tr><td>{i}</tr>");
        }

        html.Append("</table></body>");
        using var host = AppHost.Create(new AppOptions(html.ToString())
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 500,
            Height = 400,
            Title = "Span",
            AppId = "org.example.Span",
            Accessibility = AccessibilityMode.Off,
        });
        host.Step(0);
        using var hub = new PlatformAccessibility(host, AccessibilityMode.On, "Span", requireSupport: false);
        hub.Attach(host.MainWindow);
        var provider = hub.ProviderOf(host.MainWindow)!;
        var root = provider.RootId;
        var table = Enumerable.Range(0, provider.GetChildCount(root)).Select(i => provider.GetNode(provider.GetChildId(root, i))!).First(n => n.Role == AccessibleRole.Table);
        var cell = provider.GetNode(provider.GetChildId(provider.GetChildId(table.Id, 0), 0))!;
        Assert.Equal("Long", cell.Name);
        Assert.Equal((2000, 1500), (cell.RowSpan, cell.ColumnSpan));
    }
}
