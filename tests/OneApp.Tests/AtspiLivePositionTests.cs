using OneApp.Accessibility;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneApp.Tests;

// A row that comes or goes moves the position and size of every member of its set and the row index of every row after it. The page's tree does not
// report those as changes (a browser sends no event for them either), so the picture reads them when asked. After every random edit, the positions
// the picture gives (the AT-SPI ones and the ones the Windows and macOS bridges read) equal what the document says.
public sealed partial class AtspiLiveTests
{
    private const string PositionPage = Frame + """
        <ul id=ul><li id=i1>One</li><li id=i2>Two</li><li id=i3>Three</li></ul>
        <div role=listbox id=lb aria-label=Box><div role=option id=o1>a</div><div role=option id=o2>b</div></div>
        <table id=t><thead><tr id=hr><th>Item</th><th>Qty</th></tr></thead>
        <tbody id=tb><tr id=r1><td>Apple</td><td>3</td></tr><tr id=r2><td>Pear</td><td>5</td></tr></tbody></table>
        </body></html>
        """;

    private static Edit[] PositionEdits() =>
    [
        (md, r) => AddBefore(md, "#ul", "li", "x" + r.Next(100), r),
        (md, r) => AddBefore(md, "#lb", "div", "y" + r.Next(100), r, ("role", "option")),
        (md, r) => AddBefore(md, "#tb", "tr", null, r),
        (md, r) => RemoveOne(md, "#ul > li", r),
        (md, r) => RemoveOne(md, "#lb > div", r),
        (md, r) => RemoveOne(md, "#tb > tr", r),
        (md, r) =>
        {
            var items = md.Root.QuerySelectorAll("#ul > li");
            if (items.Count > 1)
            {
                Q(md, "#ul").AppendChild(items[r.Next(items.Count)]);
            }
        },
        (md, r) =>
        {
            var rows = md.Root.QuerySelectorAll("#tb > tr");
            if (rows.Count > 1)
            {
                Q(md, "#tb").InsertBefore(rows[rows.Count - 1], rows[0]);
            }
        },
    ];

    private static void AddBefore(MutableDocument md, string parent, string tag, string? text, Random r, params (string, string)[] attrs)
    {
        var e = Make(md, tag, Fresh("p"), text, attrs);
        if (tag == "tr")
        {
            e.AppendChild(Make(md, "td", null, "p" + r.Next(9)));
            e.AppendChild(Make(md, "td", null, "q" + r.Next(9)));
        }

        var host = Q(md, parent);
        var kids = host.Children.ToList();
        if (kids.Count == 0 || r.Next(3) == 0)
        {
            host.AppendChild(e);
        }
        else
        {
            host.InsertBefore(e, kids[r.Next(kids.Count)]);
        }
    }

    private static void RemoveOne(MutableDocument md, string selector, Random r)
    {
        var all = md.Root.QuerySelectorAll(selector);
        if (all.Count > 1)
        {
            all[r.Next(all.Count)].Remove();
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void PositionsReadAfterRandomEditsEqualWhatTheDocumentSays(int seed)
    {
        var app = Start(PositionPage);
        var md = app.DefaultWindow.Page!.MutableDocument!;
        var live = new AtspiLive(app, "t", IdOf);
        live.Refresh();
        live.TakeChanges();
        var rnd = new Random(seed);
        var checkedSteps = 0;
        for (var step = 0; step < 50; step++)
        {
            try
            {
                PositionEdits()[rnd.Next(8)](md, rnd);
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or NullReferenceException)
            {
                continue;
            }

            app.Step(0);
            app.Step(0);
            var current = live.Refresh();
            live.TakeChanges();
            var name = $"seed {seed} step {step}";
            CheckSet(current, md, "#ul > li", "ul", name);
            CheckSet(current, md, "#lb > div", "lb", name);

            var rows = md.Root.QuerySelectorAll("#t tr");
            var page = app.DefaultWindow.Page!;
            foreach (var n in current.ById.Values.Where(n => n.AriaRole == "row"))
            {
                var id = page.GetAttribute(page.NodeOf(n.Source), "id");
                var at = Enumerable.Range(0, rows.Count).First(i => rows[i].GetAttribute("id") == id);
                var asked = AccessibilityMap.ToNode(n);
                Assert.True(at == asked.RowIndex, $"{name}: row {id} index {asked.RowIndex}, the document says {at}");
            }

            var table = current.ById.Values.First(n => n.AriaRole == "table");
            Assert.True(rows.Count == AccessibilityMap.ToNode(table).RowCount, $"{name}: the table says {AccessibilityMap.ToNode(table).RowCount} rows, the document {rows.Count}");
            Assert.Equal(Dump(AtspiSnapshot.Build(app, "t", IdOf)), Dump(current));
            checkedSteps++;
        }

        Assert.True(checkedSteps >= 25, checkedSteps + " of 50 edits fitted the page");
    }

    private void CheckSet(AtspiSnapshot picture, MutableDocument md, string selector, string holderId, string name)
    {
        var members = md.Root.QuerySelectorAll(selector);
        var page = _hosts[^1].DefaultWindow.Page!;
        var seen = 0;
        foreach (var n in picture.ById.Values)
        {
            var id = n.Source.IsNull ? null : page.GetAttribute(page.NodeOf(n.Source), "id");
            var at = id is null ? -1 : Enumerable.Range(0, members.Count).FirstOrDefault(i => members[i].GetAttribute("id") == id, -1);
            if (at < 0)
            {
                continue;
            }

            seen++;
            Assert.True(n.PosInSet == at + 1 && n.SetSize == members.Count, $"{name}: {id} in {holderId} reads {n.PosInSet} of {n.SetSize}, the document says {at + 1} of {members.Count}");
        }

        Assert.True(seen == members.Count, $"{name}: {seen} of {members.Count} members of {holderId} are in the picture");
    }
}
