using System.Globalization;
using System.Text;
using OneApp.Accessibility;
using OnePlatform.DBus;
using Xunit;

namespace OneApp.Tests;

// A screen reader on a page with a table of very many rows: the bridge makes the objects of rows as the client asks for them, answers the table
// interface from the page's own row and column places, and tells the client of the changes to what it has seen.
public sealed partial class AccessibilityBridgeTests
{
    private static string BigTablePage(int rows)
    {
        var html = new StringBuilder("<!DOCTYPE html><body style=\"margin:0;font:14px/20px sans-serif\"><label for=f>Name</label><input id=f value=abc>");
        html.Append("<table id=tbl><caption>All</caption><thead><tr><th>Id<th>Item<th>Qty</tr></thead><tbody id=tb>");
        for (var i = 0; i < rows; i++)
        {
            html.Append(CultureInfo.InvariantCulture, $"<tr><td>{i}<td>Item {i}<td>q{i}</tr>");
        }

        return html.Append("</tbody></table></body>").ToString();
    }

    private int TableInt((string, string) o, string name) => Prop(o, "org.a11y.atspi.Table", name).GetInt32();

    private (string, string) CellAt((string, string) table, int row, int column) =>
        Ref(Call(table, "org.a11y.atspi.Table", "GetAccessibleAt", DBusValue.FromInt32(row), DBusValue.FromInt32(column)).Body[0]);

    [Theory]
    [InlineData(3000)]
    [InlineData(100000)]
    public void ABigTableIsMadeAsAClientAsksAndItsEditsAreFollowedAndAnnounced(int rows)
    {
        var host = Start(AccessibilityMode.On, html: BigTablePage(rows));
        var app = Connected();
        host.Step(0);
        var frame = Children(app).Single();
        var document = Children(frame).Single();
        var table = Children(document).Single(c => RoleOf(c) == Atspi.Table);

        // The whole page is far fewer objects than its 3000 rows, and what a client asks for is made.
        var work = host.AccessibilityWork;
        Assert.True(work.ObjectsBuilt < 200, work.ObjectsBuilt + " objects were made to show the page to a client");
        Assert.Equal(rows + 1, TableInt(table, "NRows"));
        Assert.Equal(3, TableInt(table, "NColumns"));
        var cell = CellAt(table, rows, 1);
        Assert.Equal("Item " + (rows - 1), NameOf(cell));
        var position = Prop(cell, "org.a11y.atspi.TableCell", "Position").Items;
        Assert.Equal((rows, 1), (position[0].GetInt32(), position[1].GetInt32()));
        Assert.Equal(Ref(Prop(cell, "org.a11y.atspi.TableCell", "Table")), table);
        Assert.Equal("q0", NameOf(CellAt(table, 1, 2)));
        Assert.Equal("Item", NameOf(CellAt(table, 0, 1)));
        Assert.Contains("org.a11y.atspi.TableCell", Call(cell, "org.a11y.atspi.Accessible", "GetInterfaces").Body[0].GetStrings());

        // The last row, reached by its place among the table's children (the caption and the head come first; the body adds no object of its own).
        var body = table;
        Assert.Equal(rows + 2, Prop(body, "org.a11y.atspi.Accessible", "ChildCount").GetInt32());
        var last = Ref(Call(body, "org.a11y.atspi.Accessible", "GetChildAtIndex", DBusValue.FromInt32(rows + 1)).Body[0]);
        Assert.Equal(rows + 1, Call(last, "org.a11y.atspi.Accessible", "GetIndexInParent").Body[0].GetInt32());
        Assert.Equal(Ref(Prop(last, "org.a11y.atspi.Accessible", "Parent")), body);
        Assert.Equal(3, Prop(last, "org.a11y.atspi.Accessible", "ChildCount").GetInt32());
        Assert.True(host.AccessibilityWork.ObjectsBuilt < 400, host.AccessibilityWork.ObjectsBuilt + " objects after walking to the last row");

        // A row comes at the end, one goes at the front: the client is told, and the table says what it has now.
        Listen();
        var md = host.DefaultWindow.Page!.MutableDocument!;
        var tb = md.Root.QuerySelector("#tb");
        var before = host.AccessibilityWork;
        var tr = md.CreateElement("tr");
        foreach (var text in new[] { "new", "Item new", "qnew" })
        {
            tr.AppendChild(md.CreateElement("td")).AppendChild(md.CreateTextNode(text));
        }

        tb.AppendChild(tr);
        host.Step(0);
        host.Step(0);
        PumpUntil(() => SawEvent("ChildrenChanged", "add", rows + 2, body.Item2), "the client was not told of the new row");
        Assert.Equal(rows + 2, TableInt(table, "NRows"));
        Assert.Equal("Item new", NameOf(CellAt(table, rows + 1, 1)));
        var gone = Ref(Call(body, "org.a11y.atspi.Accessible", "GetChildAtIndex", DBusValue.FromInt32(2)).Body[0]);
        Assert.Equal("0", NameOf(Children(gone)[0]));
        tb.FirstChild.Remove();
        host.Step(0);
        host.Step(0);
        tb.FirstChild.NextSibling.FirstChild.FirstChild.SetTextContent("edited");
        host.Step(0);
        host.Step(0);
        Assert.Equal("edited", NameOf(CellAt(table, 2, 0)));
        Assert.Equal(rows + 1, TableInt(table, "NRows"));
        Assert.Equal("Item 1", NameOf(CellAt(table, 1, 1)));
        Assert.Equal("Item new", NameOf(CellAt(table, rows, 1)));
        var after = host.AccessibilityWork;
        Assert.True(before.Rebuilds == after.Rebuilds, "the whole picture was built again: " + after.Reason);
        Assert.True(after.Patches >= before.Patches + 3, "the edits were followed in place");
        Assert.True(after.ObjectsBuilt - before.ObjectsBuilt < 100, (after.ObjectsBuilt - before.ObjectsBuilt) + " objects were worked out for two row edits");
    }
}
