using System.Text;
using OneApp.Accessibility;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneApp.Tests;

// A picture made for the AT-SPI bridge makes the children of an object with very many as they are asked for, and works out what only the bridge reads
// (relations, table grids, selection, text with links) for each object as it is made. An object made that way must read as it does in a picture made
// whole, before and after the page changes.
public sealed partial class AtspiLiveTests
{
    private const string Extras = "<div role=listbox aria-label=Pick><div role=option aria-selected=true>a</div><div role=option>b</div></div>"
        + "<p id=lp>See <a href=\"/x\">one</a> and <a href=\"/y\">two</a> here</p><span id=nm>Who</span><input id=who aria-labelledby=nm>";

    // What the bridge reads of every object that is made now, by key (the numbers depend on the order objects were made in).
    private static Dictionary<string, string> MadeDump(AtspiSnapshot s)
    {
        var map = new Dictionary<string, string>();
        foreach (var n in s.ById.Values.ToList())
        {
            var sb = new StringBuilder();
            sb.Append("parent=").Append(n.Parent?.Key).Append(" count=").Append(n.ChildCount).Append(" idx=").Append(n.IndexInParent)
                .Append(" role=").Append(n.Role).Append('/').Append(n.AriaRole).Append(" name=").Append(n.Name).Append(" states=").Append(n.States)
                .Append(" if=").Append((int)n.Interfaces).Append(" text=").Append(n.Text).Append(" pos=").Append(n.PosInSet).Append('/').Append(n.SetSize);
            foreach (var (type, list) in n.Relations.OrderBy(r => r.Key))
            {
                sb.Append(" rel").Append(type).Append('=').AppendJoin(',', list.Select(r => r.Key).Order(StringComparer.Ordinal));
            }

            if (n.TableNode is not null)
            {
                sb.Append(" table=").Append(n.TableNode.Key).Append(" cell=").Append(n.Row).Append(',').Append(n.Column).Append(',').Append(n.RowSpan).Append(',').Append(n.ColumnSpan);
            }

            if (n.Grid is { } g)
            {
                sb.Append(" grid=").Append(g.RowCount).Append('x').Append(g.ColumnCount);
                foreach (var r in new[] { 0, 1, 2, g.RowCount - 1 }.Where(r => r >= 0 && r < g.RowCount).Distinct())
                {
                    sb.Append(" r").Append(r).Append('=').Append(g.RowAt(r)?.Key);
                    for (var c = 0; c < g.ColumnCount; c++)
                    {
                        sb.Append(' ').Append(g.CellAt(r, c)?.Key);
                    }
                }
            }

            if (n.Links.Count > 0)
            {
                sb.Append(" links=").AppendJoin(',', n.Links.Select(l => l.Key + "@" + l.LinkStart));
            }

            if ((n.Interfaces & AtspiInterfaces.Selection) != 0)
            {
                sb.Append(" selected=").Append(string.Join(',', AtspiSnapshot.SelectionItems(n).Where(i => AtspiSnapshot.IsSelected(n, i)).Select(i => i.Key)));
            }

            map[n.Key] = sb.ToString();
        }

        return map;
    }

    private static void AssertMadeAsWhole(AtspiSnapshot whole, AtspiSnapshot lazy, string when)
    {
        var want = MadeDump(whole);
        foreach (var (key, got) in MadeDump(lazy))
        {
            Assert.True(want.TryGetValue(key, out var w), $"{when}: the lazy picture has {key}, a whole one does not");
            Assert.True(w == got, $"{when}: {key}\nwant {w}\ngot  {got}");
        }
    }

    [Fact]
    public void ALazyAtspiPictureGivesWhatAWholeBuildGives()
    {
        var host = Start(BigPage(40, Extras));
        var whole = AtspiSnapshot.Build(host, "t", IdOf);
        var lazy = AtspiSnapshot.Build(host, "t", IdOf, lazy: true, lazyMinimum: 3, atspi: true);
        Assert.True(lazy.HasLazy);
        Assert.True(lazy.ById.Count < whole.ById.Count / 4, $"{lazy.ById.Count} of {whole.ById.Count} objects were made at first");
        AssertMadeAsWhole(whole, lazy, "first look");

        // The table answers by place without its rows being made.
        var table = ObjectFor(host, lazy, "#tbl");
        Assert.IsType<AtspiLazyGrid>(table.Grid);
        var made = lazy.ById.Count;
        Assert.Equal(41, table.Grid!.RowCount);
        var cell = table.Grid.CellAt(40, 1)!;
        Assert.Equal("Item 39", cell.Name);
        Assert.Equal((40, 1), (cell.Row, cell.Column));
        Assert.True(lazy.ById.Count - made < 12, $"{lazy.ById.Count - made} objects for one cell");
        AssertMadeAsWhole(whole, lazy, "after a cell");

        lazy.MakeAllObjects();
        AssertMadeAsWhole(whole, lazy, "everything made");
        Assert.Equal(MadeDump(whole).Count, MadeDump(lazy).Count);
    }

    [Fact]
    public void ALazyAtspiPictureFollowsEditsAsAFreshOneWould()
    {
        var host = Start(BigPage(40, Extras));
        var live = new AtspiLive(host, "t", IdOf, lazy: true, lazyMinimum: 3, atspi: true);
        live.Refresh();
        live.TakeChanges();
        var md = host.Page!.MutableDocument!;
        var tb = md.Root.QuerySelector("#tb");
        var table = ObjectFor(host, live.Current!, "#tbl");
        table.Grid!.CellAt(5, 0);
        table.Grid.CellAt(30, 2);

        var edits = new (string Name, Action Do)[]
        {
            ("row insert", () =>
            {
                var tr = md.CreateElement("tr");
                tr.AppendChild(md.CreateElement("td")).AppendChild(md.CreateTextNode("new"));
                tb.InsertBefore(tr, tb.FirstChild.NextSibling);
            }),
            ("row remove", () => tb.LastChild.Remove()),
            ("made cell", () => tb.FirstChild.NextSibling.NextSibling.FirstChild.SetTextContent("changed")),
            ("unmade cell", () => tb.LastChild.FirstChild.SetTextContent("far")),
            ("label", () => md.Root.QuerySelector("#nm").SetTextContent("Whom")),
            ("row move", () => tb.AppendChild(tb.FirstChild)),
            ("selected", () => md.Root.QuerySelector("[role=option]").SetAttribute("aria-selected", "false")),
        };
        var rebuilds = live.Rebuilds;
        foreach (var (name, edit) in edits)
        {
            edit();
            host.Step(0);
            host.Step(0);
            live.Refresh();
            live.TakeChanges();
            var fresh = AtspiSnapshot.Build(host, "t", IdOf);
            AssertMadeAsWhole(fresh, live.Current!, "after " + name);
        }

        Assert.Equal(rebuilds, live.Rebuilds);
    }
}
