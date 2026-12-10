using OneApp;
using OnePlatform.DBus;

namespace OneApp.Tests;

// Relations, selection, tables, live regions, text attributes, links and images of the AT-SPI bridge, read by a client written from the
// interface definitions against the fake accessibility bus of AccessibilityBridgeTests.
public sealed partial class AccessibilityBridgeTests
{
    private const string Rel = "org.a11y.atspi.Accessible";

    private static string Doc(string body) => "<html><head><title>t</title></head><body style=\"margin:0;font-size:14px\">" + body + "</body></html>";

    private (string, string) FindNamed((string, string) from, string name)
    {
        foreach (var c in Children(from))
        {
            if (NameOf(c) == name)
            {
                return c;
            }

            try
            {
                return FindNamed(c, name);
            }
            catch (InvalidOperationException)
            {
            }
        }

        throw new InvalidOperationException("No object named '" + name + "'.");
    }

    // Elements that take no name from their content (a label, a paragraph, a caption) hold their words in a static text child.
    private string TextOfChild((string, string) o) => NameOf(Children(o).Single());

    private Dictionary<uint, List<(string, string)>> Relations((string, string) o) =>
        Call(o, Rel, "GetRelationSet").Body[0].Items.ToDictionary(r => r.Items[0].GetUInt32(), r => r.Items[1].Items.Select(Ref).ToList());

    [Fact]
    public void GroupsAreAPanelAndScrollBarsAreAScrollBarWithAValue()
    {
        Start(html: Doc("""
            <div role="group" aria-label="Options"><button id="b">Go</button></div>
            <div role="radiogroup" aria-label="Size"><div role="radio" aria-checked="true" aria-label="Small"></div></div>
            <div id="live" style="height:40px;overflow:auto">text</div>
            <div role="scrollbar" aria-label="Live scroll" aria-controls="live" aria-valuenow="0" aria-valuemin="0" aria-valuemax="100" tabindex="0" style="width:10px;height:40px"></div>
            """));
        var frame = Children(Connected())[0];
        // Core-AAM 1.2: group and radiogroup are ROLE_PANEL, scrollbar is ROLE_SCROLL_BAR, which is one of the Value holders.
        Assert.Equal(39u, RoleOf(FindNamed(frame, "Options")));
        Assert.Equal(39u, RoleOf(FindNamed(frame, "Size")));
        var bar = FindNamed(frame, "Live scroll");
        Assert.Equal(48u, RoleOf(bar));
        Assert.Contains("org.a11y.atspi.Value", Call(bar, Rel, "GetInterfaces").Body[0].GetStrings());
    }

    [Fact]
    public void RelationsComeFromLabelsDescriptionsAndControls()
    {
        Start(html: Doc("""
            <label for="n" id="lab">Full name</label><input id="n" type="text" style="width:120px;height:20px">
            <p id="hint">Use your legal name</p><input id="m" type="text" aria-label="Middle" aria-describedby="hint" style="width:120px;height:20px">
            <button id="b" aria-controls="panel">Show</button><div id="panel" role="region" aria-label="Details panel">Body</div>
            """));
        var frame = Children(Connected())[0];
        var entry = Find(frame, 79, "Full name");
        var labels = Relations(entry)[2];
        var label = labels.Single();
        Assert.Equal("Full name", TextOfChild(label));
        Assert.Contains(entry, Relations(label)[1]);

        var middle = Find(frame, 79, "Middle");
        var described = Relations(middle)[18];
        Assert.Equal("Use your legal name", TextOfChild(described.Single()));
        Assert.Contains(middle, Relations(described[0])[17]);

        var button = Find(frame, 43, "Show");
        var panel = Relations(button)[3].Single();
        Assert.Equal("Details panel", NameOf(panel));
        Assert.Equal(button, Relations(panel)[4].Single());
    }

    [Fact]
    public void AModalDialogStaysAmongThePageAndSaysItIsModal()
    {
        Start(html: Doc("""
            <button id="behind" style="width:80px;height:24px">Behind</button>
            <div role="dialog" aria-modal="true" aria-label="Sign in"><button id="ok" style="width:80px;height:24px">Continue</button></div>
            """));
        var frame = Children(Connected())[0];
        var document = Children(frame).Single();
        var dialog = Children(document).Single(c => NameOf(c) == "Sign in");
        Assert.True(Has(StatesOf(dialog), 16), "STATE_MODAL");
        Assert.Equal("Continue", NameOf(FindNamed(frame, "Continue")));
        // What is behind it is still there: removing it destroyed the object a screen reader had focused, and the reader then said nothing of the dialog.
        Assert.Equal("Behind", NameOf(FindNamed(frame, "Behind")));
        Assert.False(Has(StatesOf(FindNamed(frame, "Behind")), 16));
    }

    private const string TabsPage = """
        <div role="tablist" id="tabs" aria-label="Sections">
          <button role="tab" id="t1" aria-selected="true" style="width:80px;height:24px">One</button>
          <button role="tab" id="t2" aria-selected="false" style="width:80px;height:24px">Two</button>
          <button role="tab" id="t3" aria-selected="false" style="width:80px;height:24px">Three</button>
        </div>
        <div role="listbox" id="lb" aria-label="Fruit" aria-multiselectable="true">
          <div role="option" id="o1" aria-selected="false" style="height:20px">Apple</div>
          <div role="option" id="o2" aria-selected="true" style="height:20px">Pear</div>
        </div>
        """;

    // A click on a tab or an option selects it, as the page's own script would.
    private static void SelectOnClick(AppHost host, params string[] ids)
    {
        var page = PageOf(host);
        foreach (var id in ids)
        {
            var el = page.FindElement(id);
            var group = ids;
            page.Events.AddEventListener(OneRender.Interaction.EventTarget.Of(el), "click", _ =>
            {
                if (id.StartsWith('t'))
                {
                    foreach (var other in group.Where(g => g.StartsWith('t')))
                    {
                        page.SetAttribute(page.FindElement(other), "aria-selected", other == id ? "true" : "false", TestContext.Current.CancellationToken);
                    }
                }
                else
                {
                    // A node found before an edit belongs to the earlier layout: look it up again.
                    var now = page.FindElement(id);
                    var on = page.GetAttribute(now, "aria-selected") == "true";
                    page.SetAttribute(now, "aria-selected", on ? "false" : "true", TestContext.Current.CancellationToken);
                }
            });
        }
    }

    [Fact]
    public void SelectionContainersListAndChangeTheirSelection()
    {
        var host = Start(html: Doc(TabsPage));
        SelectOnClick(host, "t1", "t2", "t3", "o1", "o2");
        Listen();
        var frame = Children(Connected())[0];
        var tabs = Find(frame, 38, "Sections");
        Assert.Contains("org.a11y.atspi.Selection", Call(tabs, Rel, "GetInterfaces").Body[0].GetStrings());
        const string Sel = "org.a11y.atspi.Selection";
        Assert.Equal(1, Prop(tabs, Sel, "NSelectedChildren").GetInt32());
        Assert.Equal("One", NameOf(Ref(Call(tabs, Sel, "GetSelectedChild", DBusValue.FromInt32(0)).Body[0])));
        Assert.True(Call(tabs, Sel, "IsChildSelected", DBusValue.FromInt32(0)).Body[0].GetBoolean());
        Assert.False(Call(tabs, Sel, "IsChildSelected", DBusValue.FromInt32(1)).Body[0].GetBoolean());
        var two = Find(frame, 37, "Two");
        Assert.True(Has(StatesOf(two), 22), "a tab with aria-selected is selectable");
        Assert.False(Has(StatesOf(two), 23));

        Assert.True(Call(tabs, Sel, "SelectChild", DBusValue.FromInt32(1)).Body[0].GetBoolean());
        PumpUntil(() => SawEvent("SelectionChanged", "", null, tabs.Item2), "no selection-changed event");
        Assert.True(Has(StatesOf(two), 23));
        Assert.Equal("Two", NameOf(Ref(Call(tabs, Sel, "GetSelectedChild", DBusValue.FromInt32(0)).Body[0])));
        Assert.False(Call(tabs, Sel, "DeselectChild", DBusValue.FromInt32(1)).Body[0].GetBoolean());
        var bad = Assert.Throws<DBusErrorException>(() => Call(tabs, Sel, "GetSelectedChild", DBusValue.FromInt32(5)));
        Assert.Equal("org.freedesktop.DBus.Error.InvalidArgs", bad.ErrorName);

        // A multi-selectable list can have a selected option deselected and others added.
        var list = Find(frame, 98, "Fruit");
        Assert.True(Call(list, Sel, "SelectAll").Body[0].GetBoolean());
        PumpUntil(() => Prop(list, Sel, "NSelectedChildren").GetInt32() == 2, "select all did not select both options");
        Assert.True(Call(list, Sel, "ClearSelection").Body[0].GetBoolean());
        PumpUntil(() => Prop(list, Sel, "NSelectedChildren").GetInt32() == 0, "clear did not deselect");
    }

    private const string TablePage = """
        <table id="t" aria-label="Invoices"><caption>Recent invoices</caption>
          <thead><tr><th>Invoice</th><th>Status</th><th>Amount</th></tr></thead>
          <tbody>
            <tr><td>INV001</td><td colspan="2">Paid in full</td></tr>
            <tr><td rowspan="2">INV002</td><td>Pending</td><td>$150</td></tr>
            <tr><td>Unpaid</td><td>$350</td></tr>
          </tbody></table>
        """;

    [Fact]
    public void ATableHasRowsColumnsHeadersAndSpans()
    {
        Start(html: Doc(TablePage));
        var frame = Children(Connected())[0];
        var table = Find(frame, 55, "Invoices");
        const string T = "org.a11y.atspi.Table";
        const string C = "org.a11y.atspi.TableCell";
        Assert.Contains(T, Call(table, Rel, "GetInterfaces").Body[0].GetStrings());
        Assert.Equal(4, Prop(table, T, "NRows").GetInt32());
        Assert.Equal(3, Prop(table, T, "NColumns").GetInt32());
        Assert.Equal("Recent invoices", TextOfChild(Ref(Prop(table, T, "Caption"))));

        var head = Ref(Call(table, T, "GetColumnHeader", DBusValue.FromInt32(1)).Body[0]);
        Assert.Equal("Status", NameOf(head));
        Assert.Equal("Status", Call(table, T, "GetColumnDescription", DBusValue.FromInt32(1)).Body[0].GetString());

        var wide = Ref(Call(table, T, "GetAccessibleAt", DBusValue.FromInt32(1), DBusValue.FromInt32(2)).Body[0]);
        Assert.Equal("Paid in full", NameOf(wide));
        Assert.Equal(2, Prop(wide, C, "ColumnSpan").GetInt32());
        Assert.Equal(1, Prop(wide, C, "RowSpan").GetInt32());
        var pos = Prop(wide, C, "Position").Items;
        Assert.Equal((1, 1), (pos[0].GetInt32(), pos[1].GetInt32()));
        Assert.Equal(table, Ref(Prop(wide, C, "Table")));
        Assert.Equal("Status", NameOf(Prop(wide, C, "ColumnHeaderCells").Items.Select(Ref).First()));

        // The cell with rowspan covers the row below it, and indexes count the grid, not the cells.
        var tall = Ref(Call(table, T, "GetAccessibleAt", DBusValue.FromInt32(3), DBusValue.FromInt32(0)).Body[0]);
        Assert.Equal("INV002", NameOf(tall));
        Assert.Equal(2, Prop(tall, C, "RowSpan").GetInt32());
        Assert.Equal(2, Call(table, T, "GetRowExtentAt", DBusValue.FromInt32(3), DBusValue.FromInt32(0)).Body[0].GetInt32());
        Assert.Equal(7, Call(table, T, "GetIndexAt", DBusValue.FromInt32(2), DBusValue.FromInt32(1)).Body[0].GetInt32());
        Assert.Equal(2, Call(table, T, "GetRowAtIndex", DBusValue.FromInt32(7)).Body[0].GetInt32());
        var ext = Call(table, T, "GetRowColumnExtentsAtIndex", DBusValue.FromInt32(5)).Body;
        Assert.True(ext[0].GetBoolean());
        Assert.Equal((1, 1, 1, 2), (ext[1].GetInt32(), ext[2].GetInt32(), ext[3].GetInt32(), ext[4].GetInt32()));
        var ex = Assert.Throws<DBusErrorException>(() => Call(table, T, "GetAccessibleAt", DBusValue.FromInt32(9), DBusValue.FromInt32(0)));
        Assert.Equal("org.freedesktop.DBus.Error.InvalidArgs", ex.ErrorName);
    }

    [Fact]
    public void LiveRegionChangesAreAnnouncedWithTheirPoliteness()
    {
        var host = Start(html: Doc("""
            <div id="polite" aria-live="polite" aria-label="Messages">First</div>
            <div id="atomic" aria-live="polite" aria-atomic="true"><span id="a1">Count:</span> <span id="a2">1</span></div>
            <div id="alert" role="alert">ok</div>
            <div id="quiet" aria-live="off">still</div>
            """));
        var page = PageOf(host);
        Listen();
        var frame = Children(Connected())[0];
        var region = FindNamed(frame, "Messages");
        var attrs = Ask(() => ReadAttributes(region));
        Assert.Equal("polite", attrs["live"]);
        Assert.Equal("polite", Ask(() => ReadAttributes(Children(region)[0]))["container-live"]);

        string Last() => _events.ToArray().Last(m => m.Member == "Announcement").Body[3].GetVariant().GetString();
        int Politeness() => _events.ToArray().Last(m => m.Member == "Announcement").Body[1].GetInt32();

        page.SetTextContent(page.FindElement("polite"), "Second", TestContext.Current.CancellationToken);
        host.MainWindow.Invalidate();
        PumpUntil(() => SawEvent("Announcement", ""), "a change to a polite live region was not announced");
        Assert.Equal("Second", Last());
        Assert.Equal(1, Politeness());

        var before = _events.Count(m => m.Member == "Announcement");
        page.SetTextContent(page.FindElement("quiet"), "changed", TestContext.Current.CancellationToken);
        page.SetTextContent(page.FindElement("alert"), "Disk full", TestContext.Current.CancellationToken);
        host.MainWindow.Invalidate();
        PumpUntil(() => _events.Count(m => m.Member == "Announcement") > before, "the alert was not announced");
        Assert.Equal("Disk full", Last());
        Assert.Equal(2, Politeness());
        Assert.Equal(before + 1, _events.Count(m => m.Member == "Announcement"));

        // An atomic region is read whole, not just the part that changed.
        page.SetTextContent(page.FindElement("a2"), "2", TestContext.Current.CancellationToken);
        host.MainWindow.Invalidate();
        PumpUntil(() => Last().Contains("Count:", StringComparison.Ordinal), "an atomic region was not read whole");
        Assert.Contains("2", Last());
    }

    [Fact]
    public void LinksTextAttributesAndImagesAreDescribed()
    {
        Start(html: Doc("""
            <p id="p" style="font-weight:700;font-style:italic;color:#ff0000;font-family:serif;font-size:20px">See <a href="https://example.org/docs" id="l" style="color:#0000ff">the docs</a> now</p>
            <img alt="Company logo" style="width:40px;height:20px">
            """));
        var frame = Children(Connected())[0];
        var para = Find(frame, 73, "");
        const string Ht = "org.a11y.atspi.Hypertext";
        const string Hl = "org.a11y.atspi.Hyperlink";
        const string Tx = "org.a11y.atspi.Text";
        Assert.Equal(1, Call(para, Ht, "GetNLinks").Body[0].GetInt32());
        Assert.Equal("See \uFFFCnow".Replace("now", " now"), Call(para, Tx, "GetText", DBusValue.FromInt32(0), DBusValue.FromInt32(-1)).Body[0].GetString());
        Assert.Equal(0, Call(para, Ht, "GetLinkIndex", DBusValue.FromInt32(4)).Body[0].GetInt32());
        Assert.Equal(-1, Call(para, Ht, "GetLinkIndex", DBusValue.FromInt32(0)).Body[0].GetInt32());
        var link = Ref(Call(para, Ht, "GetLink", DBusValue.FromInt32(0)).Body[0]);
        Assert.Equal(88u, RoleOf(link));
        Assert.Equal("the docs", NameOf(link));
        Assert.Equal("https://example.org/docs", Call(link, Hl, "GetURI", DBusValue.FromInt32(0)).Body[0].GetString());
        Assert.Equal((4, 5), (Prop(link, Hl, "StartIndex").GetInt32(), Prop(link, Hl, "EndIndex").GetInt32()));
        Assert.Equal(1, Prop(link, Hl, "NAnchors").GetInt32());
        Assert.Equal(link, Ref(Call(link, Hl, "GetObject", DBusValue.FromInt32(0)).Body[0]));
        Assert.Contains(Hl, Call(link, Rel, "GetInterfaces").Body[0].GetStrings());

        Dictionary<string, string> Attrs(DBusMessage m) => m.Body[0].Items.ToDictionary(e => e.Items[0].GetString(), e => e.Items[1].GetString());
        var first = Call(para, Tx, "GetAttributeRun", DBusValue.FromInt32(1), DBusValue.FromBoolean(true));
        var run = Attrs(first);
        Assert.Equal((0, 4), (first.Body[1].GetInt32(), first.Body[2].GetInt32()));
        Assert.Equal("700", run["weight"]);
        Assert.Equal("italic", run["style"]);
        Assert.Equal("65535,0,0", run["fg-color"]);
        Assert.Equal("15", run["size"]);
        Assert.Equal("none", run["underline"]);
        var second = Call(para, Tx, "GetAttributeRun", DBusValue.FromInt32(4), DBusValue.FromBoolean(false));
        Assert.Equal((4, 5), (second.Body[1].GetInt32(), second.Body[2].GetInt32()));
        Assert.Equal("0,0,65535", Attrs(second)["fg-color"]);
        Assert.Equal("single", Attrs(second)["underline"]);
        Assert.Equal("0,0,65535", Call(para, Tx, "GetAttributeValue", DBusValue.FromInt32(4), DBusValue.FromString("fg-color")).Body[0].GetString());
        Assert.Equal("700", Attrs(Call(para, Tx, "GetDefaultAttributes"))["weight"]);

        var image = Find(frame, 27, "Company logo");
        const string Im = "org.a11y.atspi.Image";
        Assert.Equal("Company logo", Prop(image, Im, "ImageDescription").GetString());
        // Position and size are two separate results, as the interface definition has them.
        var size = Call(image, Im, "GetImageSize").Body;
        Assert.Equal((40, 20), (size[0].GetInt32(), size[1].GetInt32()));
        Assert.Equal(2, Call(frame, "org.a11y.atspi.Component", "GetPosition", DBusValue.FromUInt32(1)).Body.Count);
    }
}
