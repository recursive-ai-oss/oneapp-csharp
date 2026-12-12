using OneApp.Accessibility;
using OnePlatform;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneApp.Tests;

// The pieces of the picture that are worked out over several objects (tables, links in text, relations, selection containers, moved objects, new
// ids, the find bar, windows) follow edits in place too: after every edit the patched picture and the events told equal a fresh build, and the
// number of objects worked out per edit does not depend on the size of the page.
public sealed partial class AtspiLiveTests
{
    private delegate void Edit(MutableDocument md, Random rnd);

    private const string Frame = "<!DOCTYPE html><html><head><title>Structure</title></head><body style=\"margin:0;font:14px/20px sans-serif\">";

    private const string TablePage = Frame + """
        <table id=t><caption id=cap>Sales</caption>
        <thead><tr id=hr><th id=h1>Item</th><th id=h2>Qty</th></tr></thead>
        <tbody id=tb>
        <tr id=r1><td id=c11>Apple</td><td id=c12>3</td></tr>
        <tr id=r2><td id=c21>Pear</td><td id=c22>5</td></tr>
        <tr id=r3><td id=wide colspan=2>Total</td></tr>
        </tbody></table>
        <div id=grid role=grid aria-label=Grid><div role=row id=gr1><span role=gridcell id=g11>a</span><span role=gridcell id=g12>b</span></div>
        <div role=row id=gr2><span role=gridcell id=g21 aria-rowspan=1>c</span><span role=gridcell id=g22>d</span></div></div>
        </body></html>
        """;

    private const string LinkPage = Frame + """
        <p id=p1>Read <a id=a1 href="/one">one</a> and <a id=a2 href="/two">two</a> now.</p>
        <p id=p2>No links here</p>
        <ul id=ul><li id=i1><a id=la href="/x">x</a></li><li id=i2>plain</li></ul>
        <nav id=nav aria-label=Site><a id=n1 href="/n1">N1</a> <a id=n2 href="/n2">N2</a></nav>
        </body></html>
        """;

    private const string FormPage = Frame + """
        <form id=form>
        <label id=l1 for=name>Name</label><input id=name>
        <label id=l2>Email <input id=email></label>
        <span id=lb1>Pass</span><span id=lb2>word</span><input id=pw aria-labelledby="lb1 lb2">
        <input id=ph aria-describedby=hint><div id=hint>Hint text</div>
        <input id=late aria-describedby=later>
        <button id=go aria-controls=out>Go</button><div id=out role=status>ok</div>
        </form></body></html>
        """;

    private const string MovePage = Frame + """
        <div id=box1><section id=s1 aria-label=One><h2 id=h>Head</h2><p id=pp>Para <a id=mv href="/m">link</a></p></section></div>
        <div id=box2><section id=s2 aria-label=Two></section></div>
        <ul id=ula><li id=a1>A1</li><li id=a2>A2</li><li id=a3>A3</li></ul>
        <ul id=ulb><li id=b1>B1</li></ul>
        <div role=listbox id=lba aria-label=LA><div role=option id=oa1 aria-selected=true>x</div><div role=option id=oa2>y</div></div>
        <div role=listbox id=lbb aria-label=LB><div role=option id=ob1>z</div></div>
        <table id=ta><tbody id=tba><tr id=ra1><td>1</td><td>2</td></tr><tr id=ra2><td>3</td><td>4</td></tr></tbody></table>
        <table id=tb2><tbody id=tbb><tr id=rb1><td>5</td><td>6</td></tr></tbody></table>
        </body></html>
        """;

    private static MutableNode Q(MutableDocument md, string sel) => md.Root.QuerySelector(sel);

    private static MutableNode Make(MutableDocument md, string tag, string? id = null, string? text = null, params (string, string)[] attributes)
    {
        var e = md.CreateElement(tag);
        if (id is not null)
        {
            e.SetAttribute("id", id);
        }

        foreach (var (k, v) in attributes)
        {
            e.SetAttribute(k, v);
        }

        if (text is not null)
        {
            e.AppendChild(md.CreateTextNode(text));
        }

        return e;
    }

    private static int _serial;

    private static string Fresh(string stem) => "z" + stem + (++_serial).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static Edit[] TableEdits() =>
    [
        (md, r) => Q(md, "#c11").SetTextContent("A" + r.Next(100)),
        (md, r) => Q(md, "#h1").SetTextContent("Head" + r.Next(100)),
        (md, r) =>
        {
            var row = Make(md, "tr", Fresh("nr"));
            row.AppendChild(Make(md, "td", null, "x" + r.Next(9)));
            row.AppendChild(Make(md, "td", null, "y" + r.Next(9)));
            var rows = md.Root.QuerySelectorAll("#tb > tr");
            if (rows.Count == 0 || r.Next(3) == 0)
            {
                Q(md, "#tb").AppendChild(row);
            }
            else
            {
                Q(md, "#tb").InsertBefore(row, rows[r.Next(rows.Count)]);
            }
        },
        (md, r) =>
        {
            var rows = md.Root.QuerySelectorAll("#tb > tr");
            if (rows.Count > 1)
            {
                rows[r.Next(rows.Count)].Remove();
            }
        },
        (md, r) =>
        {
            var cells = md.Root.QuerySelectorAll("#tb td");
            if (cells.Count > 0)
            {
                var c = cells[r.Next(cells.Count)];
                if (r.Next(2) == 0)
                {
                    c.SetAttribute("colspan", (1 + r.Next(3)).ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                else
                {
                    c.SetAttribute("rowspan", (1 + r.Next(3)).ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }
        },
        (md, r) =>
        {
            var rows = md.Root.QuerySelectorAll("#tb > tr");
            if (rows.Count > 1)
            {
                Q(md, "#tb").AppendChild(rows[r.Next(rows.Count - 1)]);
            }
        },
        (md, _) => Q(md, "#cap").SetTextContent("Totals"),
        (md, r) =>
        {
            if (Q(md, "#cap").IsStale || !Q(md, "#t").HasAttribute("data-x"))
            {
                Q(md, "#t").SetAttribute("data-x", "1");
            }

            var cap = Q(md, "#cap");
            if (!cap.IsStale && r.Next(2) == 0)
            {
                cap.Remove();
            }
        },
        (md, r) => Q(md, "#t").SetAttribute("aria-label", "T" + r.Next(5)),
        (md, _) => Q(md, "#tb").SetInnerHtml("<tr id=r1><td id=c11>Again</td><td id=c12>9</td></tr><tr id=r2><td id=c21>Pear</td><td id=c22>5</td></tr>"),
        (md, r) => Q(md, "#t").SetAttribute("role", r.Next(2) == 0 ? "grid" : "table"),
        (md, r) =>
        {
            var cells = md.Root.QuerySelectorAll("#tb td");
            if (cells.Count > 0)
            {
                cells[r.Next(cells.Count)].SetAttribute("role", r.Next(2) == 0 ? "columnheader" : "cell");
            }
        },
        (md, r) =>
        {
            var row = Make(md, "div", Fresh("gr"), null, ("role", "row"));
            row.AppendChild(Make(md, "span", null, "n" + r.Next(9), ("role", "gridcell")));
            row.AppendChild(Make(md, "span", null, "m" + r.Next(9), ("role", "gridcell")));
            Q(md, "#grid").AppendChild(row);
        },
        (md, r) =>
        {
            var rows = md.Root.QuerySelectorAll("#grid > [role=row]");
            if (rows.Count > 1)
            {
                rows[r.Next(rows.Count)].Remove();
            }
        },
        (md, _) => Q(md, "#g11").SetTextContent("edited"),
        (md, r) => Q(md, "#t").SetAttribute("style", r.Next(2) == 0 ? "display:none" : "display:table"),
    ];

    private static Edit[] LinkEdits() =>
    [
        (md, r) => Q(md, "#a1").SetTextContent("one" + r.Next(100)),
        (md, r) =>
        {
            var a = Make(md, "a", Fresh("na"), "more" + r.Next(9), ("href", "/m" + r.Next(9)));
            Q(md, "#p1").InsertBefore(a, Q(md, "#p1").LastChild);
            Q(md, "#p1").InsertBefore(md.CreateTextNode(" and "), a);
        },
        (md, r) =>
        {
            var links = md.Root.QuerySelectorAll("#p1 a");
            if (links.Count > 0)
            {
                links[r.Next(links.Count)].Remove();
            }
        },
        (md, r) => Q(md, "#a2").SetAttribute("href", "/two" + r.Next(9)),
        (md, r) =>
        {
            var a = Q(md, "#a2");
            if (r.Next(2) == 0)
            {
                a.RemoveAttribute("href");
            }
            else
            {
                a.SetAttribute("href", "/back");
            }
        },
        (md, r) => Q(md, "#p1").FirstChild.SetTextContent("Look " + r.Next(100) + " "),
        (md, r) => Q(md, "#a1").SetAttribute("id", Fresh("a1x")),
        (md, _) => Q(md, "#nav").AppendChild(Q(md, "#a1")),
        (md, r) => Q(md, "#ul").AppendChild(Make(md, "li", Fresh("li"), "it" + r.Next(9))),
        (md, r) => Q(md, "#i2").SetInnerHtml("see <a href=\"/q\">q" + r.Next(9) + "</a>"),
        (md, _) => Q(md, "#p2").SetInnerHtml("<a href=\"/z\">zz</a>"),
        (md, r) => Q(md, "#p1").SetAttribute("style", "color:" + (r.Next(2) == 0 ? "red" : "blue")),
        (md, r) => Q(md, "#nav").SetAttribute("hidden", r.Next(2) == 0 ? "" : "until-found"),
        (md, _) => Q(md, "#nav").RemoveAttribute("hidden"),
        (md, _) => Q(md, "#p1").SetInnerHtml("Fresh <a id=" + Fresh("fa") + " href=\"/one\">one</a> <a id=" + Fresh("fb") + " href=\"/two\">two</a>"),
    ];

    private static Edit[] FormEdits() =>
    [
        (md, r) => Q(md, "#l1").SetTextContent("Name" + r.Next(100)),
        (md, r) => Q(md, "#l1").SetAttribute("for", r.Next(2) == 0 ? "email" : "name"),
        (md, _) => Q(md, "#l1").Remove(),
        (md, _) =>
        {
            if (Q(md, "#l1").IsStale)
            {
                Q(md, "#form").InsertBefore(Make(md, "label", "l1", "Name", ("for", "name")), Q(md, "#name"));
            }
        },
        (md, r) => Q(md, "#pw").SetAttribute("aria-labelledby", r.Next(2) == 0 ? "lb1" : "lb1 lb2"),
        (md, r) => Q(md, "#lb2").SetTextContent("w" + r.Next(9)),
        (md, _) => Q(md, "#hint").Remove(),
        (md, _) =>
        {
            if (Q(md, "#hint").IsStale)
            {
                Q(md, "#form").AppendChild(Make(md, "div", "hint", "Hint again"));
            }
        },
        (md, _) =>
        {
            if (Q(md, "#later").IsStale)
            {
                Q(md, "#form").AppendChild(Make(md, "div", "later", "Arrived"));
            }
        },
        (md, _) => Q(md, "#later").Remove(),
        (md, r) =>
        {
            // Two elements never share an id here: a picture of a page that does is not one a fresh build gets right either.
            if (!Q(md, "#hint").IsStale && Q(md, "#hint2").IsStale)
            {
                Q(md, "#hint").SetAttribute("id", "hint2");
            }
            else if (!Q(md, "#hint2").IsStale && Q(md, "#hint").IsStale)
            {
                Q(md, "#hint2").SetAttribute("id", "hint");
            }
        },
        (md, r) => Q(md, "#ph").SetAttribute("aria-describedby", r.Next(2) == 0 ? "hint hint2" : "hint"),
        (md, r) => Q(md, "#lb1").SetAttribute("style", r.Next(2) == 0 ? "display:none" : "display:inline"),
        (md, r) => Q(md, "#l2").SetAttribute("hidden", ""),
        (md, _) => Q(md, "#l2").RemoveAttribute("hidden"),
        (md, r) =>
        {
            var id = Fresh("in");
            var f = Q(md, "#form");
            f.AppendChild(Make(md, "label", null, "Extra " + r.Next(9), ("for", id)));
            f.AppendChild(Make(md, "input", id));
        },
        (md, _) => Q(md, "#out").SetTextContent("done"),
        (md, r) => Q(md, "#go").SetAttribute("aria-controls", r.Next(2) == 0 ? "out" : "hint"),
        (md, _) => Q(md, "#out").SetAttribute("id", "out2"),
        (md, _) => Q(md, "#out2").SetAttribute("id", "out"),
    ];

    private static Edit[] MoveEdits() =>
    [
        (md, _) => Q(md, "#s2").AppendChild(Q(md, "#pp")),
        (md, _) => Q(md, "#s1").AppendChild(Q(md, "#pp")),
        (md, _) => Q(md, "#box2").AppendChild(Q(md, "#s1")),
        (md, _) => Q(md, "#box1").AppendChild(Q(md, "#s1")),
        (md, r) => Q(md, r.Next(2) == 0 ? "#ula" : "#ulb").AppendChild(Q(md, "#a" + (1 + r.Next(3)))),
        (md, r) =>
        {
            var items = md.Root.QuerySelectorAll("#ula > li");
            if (items.Count > 1)
            {
                Q(md, "#ula").InsertBefore(items[items.Count - 1], items[0]);
            }
        },
        (md, _) => Q(md, "#lbb").AppendChild(Q(md, "#oa1")),
        (md, _) => Q(md, "#lba").AppendChild(Q(md, "#oa1")),
        (md, r) => Q(md, "#oa2").SetAttribute("aria-selected", r.Next(2) == 0 ? "true" : "false"),
        (md, _) => Q(md, "#tbb").AppendChild(Q(md, "#ra1")),
        (md, _) => Q(md, "#tba").AppendChild(Q(md, "#ra1")),
        (md, _) => Q(md, "#tba").InsertBefore(Q(md, "#ra2"), Q(md, "#ra1")),
        (md, r) => Q(md, "#h").SetAttribute("id", Fresh("hh")),
        (md, r) => Q(md, "#s1").SetAttribute("hidden", ""),
        (md, _) => Q(md, "#s1").RemoveAttribute("hidden"),
        (md, _) => Q(md, "#mv").SetAttribute("id", Fresh("mv")),
        (md, r) => Q(md, "#lba").SetAttribute("role", r.Next(2) == 0 ? "listbox" : "group"),
    ];

    private (int Patched, int Total) RunEdits(string html, Edit[] edits, int seed, int steps, string label, Action<AppHost, int>? host = null)
    {
        var app = Start(html);
        var window = app.DefaultWindow;
        var md = window.Page!.MutableDocument!;
        var live = new AtspiLive(app, "t", IdOf);
        var first = live.Refresh();
        live.TakeChanges();
        var previous = AtspiSnapshot.Build(app, "t", IdOf);
        Assert.Equal(Dump(previous), Dump(first));
        var rnd = new Random(seed);
        var patched = 0;
        var skipped = 0;
        var reasons = new List<string>();
        for (var step = 0; step < steps; step++)
        {
            var pick = rnd.Next(edits.Length);
            try
            {
                edits[pick](md, rnd);
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or NullReferenceException)
            {
                // An edit that does not fit the page as it is now (its target is gone) is skipped.
                skipped++;
                continue;
            }

            host?.Invoke(app, step);
            app.Step(0);
            app.Step(0);
            var before = live.Patches;
            var current = live.Refresh();
            var log = live.TakeChanges();
            var name = $"{label} seed {seed} step {step} edit {pick}";
            var ok = live.Patches > before;
            patched += ok ? 1 : 0;
            if (!ok)
            {
                reasons.Add(name + ": " + live.LastRebuildReason);
            }

            var fresh = AtspiSnapshot.Build(app, "t", IdOf);
            Assert.True(Dump(fresh) == Dump(current), name + ": the patched picture differs from a fresh one" + Environment.NewLine + FirstDifference(Dump(fresh), Dump(current)));
            var expected = Events(AtspiChangeLog.Between(previous, null, fresh), fresh);
            Assert.True(expected == Events(log, current), name + ": the events differ" + Environment.NewLine + "fresh:" + Environment.NewLine + expected + Environment.NewLine + "patched:" + Environment.NewLine + Events(log, current));
            previous = fresh;
        }

        foreach (var r in reasons)
        {
            TestContext.Current.TestOutputHelper?.WriteLine("built afresh: " + r);
        }

        Assert.True(skipped <= steps / 2, skipped + " of " + steps + " edits did not fit the page");
        Assert.True(reasons.Count == 0, "looks that built the picture afresh:" + Environment.NewLine + string.Join(Environment.NewLine, reasons));
        return (patched, steps);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void RandomEditsOfATableKeepThePatchedPictureEqualToAFreshBuild(int seed) => RunEdits(TablePage, TableEdits(), seed, 60, "table");

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void RandomEditsOfLinksKeepThePatchedPictureEqualToAFreshBuild(int seed) => RunEdits(LinkPage, LinkEdits(), seed, 60, "links");

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void RandomEditsOfALabelledFormKeepThePatchedPictureEqualToAFreshBuild(int seed) => RunEdits(FormPage, FormEdits(), seed, 60, "form");

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void RandomMovesAndNewIdsKeepThePatchedPictureEqualToAFreshBuild(int seed) => RunEdits(MovePage, MoveEdits(), seed, 60, "moves");

    [Fact]
    public void TheFindBarAndASecondWindowComeAndGoInPlace()
    {
        var app = Start(LinkPage);
        var live = new AtspiLive(app, "t", IdOf);
        live.Refresh();
        live.TakeChanges();
        var previous = AtspiSnapshot.Build(app, "t", IdOf);
        AppWindow? dialog = null;
        var steps = new List<(string Name, Action Do)>
        {
            ("open find", () => app.MainWindow.OpenFind("one")),
            ("find again", () => app.MainWindow.OpenFind("two")),
            ("close find", () => app.MainWindow.CloseFind()),
            ("open dialog", () => dialog = app.OpenWindow(new AppWindowOptions("<html><body><h2>Sure?</h2><table><tr><td>a</td><td>b</td></tr></table><button>Yes</button></body></html>") { Title = "Confirm", Parent = app.MainWindow })),
            ("edit in main", () => Q(app.DefaultWindow.Page!.MutableDocument!, "#a1").SetTextContent("changed")),
            ("find in main", () => app.MainWindow.OpenFind("changed")),
            ("close dialog", () => dialog!.Close()),
            ("close find", () => app.MainWindow.CloseFind()),
        };
        foreach (var (name, doit) in steps)
        {
            doit();
            app.Step(0);
            app.Step(0);
            var before = live.Patches;
            var current = live.Refresh();
            var log = live.TakeChanges();
            TestContext.Current.TestOutputHelper?.WriteLine($"{name}: {(live.Patches > before ? "patched" : "built afresh: " + live.LastRebuildReason)}");
            Assert.True(live.Patches > before, name + " built the picture afresh: " + live.LastRebuildReason);
            var fresh = AtspiSnapshot.Build(app, "t", IdOf);
            Assert.True(Dump(fresh) == Dump(current), name + ": the patched picture differs from a fresh one" + Environment.NewLine + FirstDifference(Dump(fresh), Dump(current)));
            var expected = Events(AtspiChangeLog.Between(previous, null, fresh), fresh);
            Assert.True(expected == Events(log, current), name + ": the events differ" + Environment.NewLine + "fresh:" + Environment.NewLine + expected + Environment.NewLine + "patched:" + Environment.NewLine + Events(log, current));
            previous = fresh;
        }
    }

    // How many objects an edit works out, on a page with the same small part to edit and a body of filler of the given size.
    private long BuiltBy(string small, int filler, Func<MutableDocument, Action> edits)
    {
        var rows = string.Concat(Enumerable.Range(0, filler).Select(i => $"<p style=\"margin:0\">row {i}</p>"));
        var app = Start(Frame + small + "<div id=filler>" + rows + "</div></body></html>");
        var md = app.DefaultWindow.Page!.MutableDocument!;
        var live = new AtspiLive(app, "t", IdOf);
        live.Refresh();
        live.TakeChanges();
        var edit = edits(md);
        var (patches, rebuilds, built) = (live.Patches, live.Rebuilds, live.ObjectsBuilt);
        edit();
        app.Step(0);
        app.Step(0);
        live.Refresh();
        live.TakeChanges();
        Assert.True(rebuilds == live.Rebuilds, "the picture was built afresh: " + live.LastRebuildReason);
        Assert.Equal(patches + 1, live.Patches);
        return live.ObjectsBuilt - built;
    }

    public static TheoryData<string> CountCases() => new() { "cell text", "add row", "remove row", "move row", "span", "link text", "add link", "remove link", "label text", "add target", "new id", "move item" };

    private const string CountSmall = """
        <table id=t><tbody id=tb><tr id=r1><td id=c11>Apple</td><td>3</td></tr><tr id=r2><td>Pear</td><td>5</td></tr></tbody></table>
        <p id=p1>Read <a id=a1 href="/one">one</a> and <a id=a2 href="/two">two</a> now.</p>
        <label id=l1 for=name>Name</label><input id=name><input id=late aria-describedby=later>
        <ul id=ula><li id=i1>A</li><li id=i2>B</li></ul><ul id=ulb><li id=i3>C</li></ul>
        """;

    private static Action CountEdit(string name, MutableDocument md) => name switch
    {
        "cell text" => () => Q(md, "#c11").SetTextContent("Apricot"),
        "add row" => () =>
        {
            var row = Make(md, "tr", "r9");
            row.AppendChild(Make(md, "td", null, "x"));
            row.AppendChild(Make(md, "td", null, "y"));
            Q(md, "#tb").InsertBefore(row, Q(md, "#r2"));
        },
        "remove row" => () => Q(md, "#r2").Remove(),
        "move row" => () => Q(md, "#tb").AppendChild(Q(md, "#r1")),
        "span" => () => Q(md, "#c11").SetAttribute("colspan", "2"),
        "link text" => () => Q(md, "#a1").SetTextContent("uno"),
        "add link" => () => Q(md, "#p1").InsertBefore(Make(md, "a", "a3", "three", ("href", "/3")), Q(md, "#a2")),
        "remove link" => () => Q(md, "#a2").Remove(),
        "label text" => () => Q(md, "#l1").SetTextContent("Full name"),
        "add target" => () => Q(md, "#ula").AppendChild(Make(md, "div", "later", "Arrived")),
        "new id" => () => Q(md, "#i1").SetAttribute("id", "i1b"),
        "move item" => () => Q(md, "#ulb").AppendChild(Q(md, "#i1")),
        _ => throw new ArgumentException(name),
    };

    [Theory]
    [MemberData(nameof(CountCases))]
    public void AnEditWorksOutTheSameFewObjectsOnAPageOfAnySize(string edit)
    {
        var counts = new List<long>();
        foreach (var size in new[] { 1000, 20000, 100000 })
        {
            counts.Add(BuiltBy(CountSmall, size, md => CountEdit(edit, md)));
        }

        TestContext.Current.TestOutputHelper?.WriteLine(edit + ": objects worked out at 1k, 20k, 100k = " + string.Join(", ", counts));
        Assert.Equal(counts[0], counts[1]);
        Assert.Equal(counts[0], counts[2]);
        Assert.True(counts[0] <= 12, edit + " worked out " + counts[0] + " objects");
    }
}
