using System.Diagnostics;
using System.Globalization;
using System.Text;
using OneApp.Accessibility;
using OnePlatform;
using Xunit;

namespace OneApp.Tests;

// A label rename, a row added or removed and Enter in an editor patch the accessibility picture, and the objects they work out again do not grow with the
// page: no look builds the picture afresh and few objects are built (the rows of a list that a row came to or left only get their new place in it).
public sealed partial class AtspiLiveTests
{
    [Theory]
    [InlineData(1000)]
    [InlineData(20000)]
    public void EditsOnAPageOfAnySizeBuildFewObjectsAndNoPictureAfresh(int rowCount)
    {
        var html = new StringBuilder("<!DOCTYPE html><style>.r{margin:0}.r:hover{background:#eee}#ed{min-height:20px;border:1px solid #888}</style><body style=\"margin:0;font:14px/20px sans-serif\">");
        html.Append("<label id=lb for=f>Name</label><input id=f value=hello style=\"width:300px;height:24px;box-sizing:border-box\">");
        html.Append("<div id=ed contenteditable=true><p>one</p><p>two</p></div><ul id=list style=\"margin:0;padding:0;list-style:none\">");
        for (var i = 0; i < rowCount; i++)
        {
            html.Append(CultureInfo.InvariantCulture, $"<li class=r>row {i}</li>");
        }

        html.Append("</ul></body>");
        var host = Start(html.ToString());
        var live = new AtspiLive(host, "t", IdOf);
        live.Refresh();
        live.TakeChanges();
        var md = host.Page!.MutableDocument!;
        var input = host.Platform.Injector;
        var id = host.Window.Id;
        var list = md.Root.QuerySelector("#list");
        var mid = list.FirstChild;
        for (var i = 0; i < rowCount / 2; i++)
        {
            mid = mid.NextSibling;
        }

        var added = new List<RecursiveAI.OneHtml.Mutation.MutableNode>();
        var n = 0;
        var ops = new List<(string Name, Action Do)>
        {
            ("label", () => md.Root.QuerySelector("#lb").SetTextContent("Name " + n++)),
            ("row add", () =>
            {
                var li = md.CreateElement("li");
                li.SetAttribute("class", "r");
                li.AppendChild(md.CreateTextNode("new " + n++));
                list.InsertBefore(li, mid);
                added.Add(li);
            }),
            ("row remove", () =>
            {
                added[^1].Remove();
                added.RemoveAt(added.Count - 1);
            }),
            ("enter", () =>
            {
                var b = host.BoundsOf("ed")!.Value;
                input.PointerMove(id, b.X + 5, b.Y + 5);
                input.PointerButton(id, MouseButton.Left, true);
                input.PointerButton(id, MouseButton.Left, false);
                host.Step(0);
                host.Step(0);
                live.Refresh();
                live.TakeChanges();
                input.KeyPress(id, Key.Enter);
            }),
        };
        foreach (var (name, op) in ops)
        {
            for (var rep = 0; rep < 3; rep++)
            {
                op();
                host.Step(0);
                host.Step(0);
                var (rebuilds, built) = (live.Rebuilds, live.ObjectsBuilt);
                var sw = Stopwatch.StartNew();
                live.Refresh();
                var ms = sw.Elapsed.TotalMilliseconds;
                live.TakeChanges();
                TestContext.Current.TestOutputHelper?.WriteLine($"{rowCount} {name}: refresh {ms:F2} ms, {live.ObjectsBuilt - built} objects built, rebuilt={live.Rebuilds - rebuilds}, {live.LastRebuildReason}");
                Assert.True(live.Rebuilds == rebuilds, $"{name} at {rowCount} rows built the picture afresh: {live.LastRebuildReason}");
                Assert.True(live.ObjectsBuilt - built < 60, $"{name} at {rowCount} rows: {live.ObjectsBuilt - built} objects built");
            }
        }
    }
}
