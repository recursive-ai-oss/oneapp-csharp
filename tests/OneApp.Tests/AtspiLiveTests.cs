using System.Globalization;
using System.Text;
using OneApp.Accessibility;
using OnePlatform;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneApp.Tests;

// A look at an app whose page changed a little patches the accessibility picture in place instead of building it again. The patched picture must be
// the one a fresh build gives, and what a screen reader is told must be what comparing two fresh builds finds.
public sealed partial class AtspiLiveTests : IDisposable
{
    private const string Page = """
        <!DOCTYPE html><html><head><title>Live</title></head><body style="margin:0;font:14px/20px sans-serif">
        <h1 id=t>Title</h1>
        <nav aria-label=Menu><ul id=list><li id=l1>One</li><li id=l2>Two</li><li id=l3>Three</li></ul></nav>
        <main><p id=p>Some text</p><button id=b>Go</button><label for=f>Name</label><input id=f value=abc>
        <div id=live aria-live=polite>ready</div>
        <div role=listbox id=lb aria-label=Pick><div role=option id=o1 aria-selected=true>a</div><div role=option id=o2>b</div></div>
        <div id=box contenteditable=true>edit me</div>
        <a id=lnk href="/x">link</a></main></body></html>
        """;

    private readonly List<AppHost> _hosts = [];
    private readonly Dictionary<string, int> _ids = [];

    public void Dispose()
    {
        foreach (var h in _hosts)
        {
            h.Dispose();
        }
    }

    private int IdOf(string key)
    {
        if (key == "app")
        {
            return 0;
        }

        if (!_ids.TryGetValue(key, out var id))
        {
            _ids[key] = id = _ids.Count + 1;
        }

        return id;
    }

    private AppHost Start(string html)
    {
        var host = AppHost.Create(new AppOptions(html)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 500,
            Height = 400,
            Title = "Live test",
            AppId = "org.example.Live",
            Accessibility = AccessibilityMode.Off,
        });
        _hosts.Add(host);
        host.Step(0);
        return host;
    }

    // Everything the picture says about each object, as text.
    private static string Dump(AtspiSnapshot s)
    {
        var sb = new StringBuilder();
        foreach (var n in s.ById.Values.OrderBy(n => n.Id))
        {
            sb.Append(n.Id).Append(" parent=").Append(n.Parent?.Id).Append(" kids=").AppendJoin(',', n.Children.Select(c => c.Id))
                .Append(" role=").Append(n.Role).Append('/').Append(n.AriaRole).Append(" name=").Append(n.Name).Append(" desc=").Append(n.Description)
                .Append(" states=").Append(n.States).Append(" if=").Append((int)n.Interfaces).Append(" text=").Append(n.Text).Append(" caret=").Append(n.Caret)
                .Append(" sel=").Append(n.SelectionStart).Append('-').Append(n.SelectionEnd).Append(" val=").Append(n.ValueNow).Append(n.FieldValue)
                .Append(" lvl=").Append(n.Level).Append('/').Append(n.PosInSet).Append('/').Append(n.SetSize).Append(" live=").Append(n.Live)
                .Append(" table=").Append(AccessibilityMap.ToNode(n) is var pn ? $"{pn.RowCount},{pn.ColumnCount},{pn.RowIndex},{pn.ColumnIndex}" : "")
                .Append(" box=").Append(n.Box).Append(" action=").Append(n.ActionName).Append(" runs=").Append(n.Runs.Count);
            // The back relations list their objects in the order the changes met them, so they are compared as sets.
            foreach (var (type, list) in n.Relations.OrderBy(r => r.Key))
            {
                sb.Append(" rel").Append(type).Append('=').AppendJoin(',', list.Select(r => r.Id).Order());
            }

            if (n.TableNode is not null || n.Grid is not null)
            {
                sb.Append(" table=").Append(n.TableNode?.Id).Append(" cell=").Append(n.Row).Append(',').Append(n.Column).Append(',').Append(n.RowSpan).Append(',').Append(n.ColumnSpan);
                if (n.Grid is { } g)
                {
                    sb.Append(" grid=").Append(g.RowCount).Append('x').Append(g.ColumnCount).Append(':');
                    for (var r = 0; r < g.RowCount; r++)
                    {
                        for (var c = 0; c < g.ColumnCount; c++)
                        {
                            sb.Append(g.CellAt(r, c)?.Id ?? -1).Append(' ');
                        }
                    }

                    sb.Append(" rows=").AppendJoin(',', Enumerable.Range(0, g.RowCount).Select(r => g.RowAt(r)?.Id ?? -1)).Append(" caption=").Append(n.Caption?.Id);
                }
            }

            if (n.Links.Count > 0 || n.Role == Atspi.Link)
            {
                sb.Append(" links=").AppendJoin(',', n.Links.Select(l => l.Id + "@" + l.LinkStart)).Append(" url=").Append(n.Url);
            }

            sb.AppendLine();
        }

        sb.Append("focused=").Append(s.Focused?.Id);
        return sb.ToString();
    }

    private static string Events(AtspiChangeLog log, AtspiSnapshot next) =>
        string.Join('\n', AccessibilityDiff.Compare(log, next).Select(c => $"{c.Kind} {c.Id} {c.Text}").OrderBy(x => x, StringComparer.Ordinal));

    [Fact]
    public void APatchedPictureAndTheChangesItReportsEqualAFreshBuild()
    {
        var host = Start(Page);
        var window = host.DefaultWindow;
        var md = window.Page!.MutableDocument!;
        var input = host.Platform.Injector;
        var id = host.Window.Id;
        var live = new AtspiLive(host, "t", IdOf);
        var first = live.Refresh();
        live.TakeChanges();
        var previous = AtspiSnapshot.Build(host, "t", IdOf);
        Assert.Equal(Dump(previous), Dump(first));

        MutableNode El(string sel) => md.Root.QuerySelector(sel);
        var edits = new List<(string Name, Action Do)>
        {
            ("label", () => El("#b").SetAttribute("aria-label", "Go now")),
            ("text", () => El("#p").SetTextContent("Other text")),
            ("pressed", () => El("#b").SetAttribute("aria-pressed", "true")),
            ("add item", () =>
            {
                var li = md.CreateElement("li");
                li.SetAttribute("id", "l4");
                li.AppendChild(md.CreateTextNode("Four"));
                El("#list").AppendChild(li);
            }),
            ("insert item", () =>
            {
                var li = md.CreateElement("li");
                li.AppendChild(md.CreateTextNode("Zero"));
                El("#list").InsertBefore(li, El("#l1"));
            }),
            ("remove item", () => El("#l2").Remove()),
            ("live text", () => El("#live").SetTextContent("saved")),
            ("select option", () =>
            {
                El("#o1").SetAttribute("aria-selected", "false");
                El("#o2").SetAttribute("aria-selected", "true");
            }),
            ("host text", () => El("#box").SetTextContent("edited text")),
            ("style", () => El("#p").SetAttribute("style", "color:red")),
            ("disable", () => El("#b").SetAttribute("disabled", "")),
            ("heading text", () => El("#t").SetTextContent("New title")),
            ("link text", () => El("#lnk").SetTextContent("another link")),
            ("hide", () => El("#p").SetAttribute("hidden", "")),
            ("type", () =>
            {
                var b = host.BoundsOf("f")!.Value;
                input.PointerMove(id, b.X + 5, b.Y + 5);
                input.PointerButton(id, MouseButton.Left, true);
                input.PointerButton(id, MouseButton.Left, false);
                input.Text(id, "xy");
            }),
            ("tab", () => input.KeyPress(id, Key.Tab)),
        };

        var patched = 0;
        foreach (var (name, edit) in edits)
        {
            edit();
            host.Step(0);
            host.Step(0);
            var before = live.Patches;
            var current = live.Refresh();
            var log = live.TakeChanges();
            patched += live.Patches - before;
            TestContext.Current.TestOutputHelper?.WriteLine($"{name}: {(live.Patches > before ? "patched" : "built afresh: " + live.LastRebuildReason)}");

            var fresh = AtspiSnapshot.Build(host, "t", IdOf);
            Assert.True(Dump(fresh) == Dump(current), name + ": the patched picture differs from a fresh one" + Environment.NewLine + FirstDifference(Dump(fresh), Dump(current)));
            var expected = Events(AtspiChangeLog.Between(previous, null, fresh), fresh);
            Assert.True(expected == Events(log, current), name + ": the events differ" + Environment.NewLine + "fresh:" + Environment.NewLine + expected + Environment.NewLine + "patched:" + Environment.NewLine + Events(log, current));
            previous = fresh;
        }

        Assert.True(patched >= edits.Count / 2, patched + " of " + edits.Count + " looks patched the picture (last reason for building it afresh: " + live.LastRebuildReason + ")");
    }

    private static string FirstDifference(string a, string b)
    {
        var x = a.Split('\n');
        var y = b.Split('\n');
        for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            var l = i < x.Length ? x[i] : "<none>";
            var r = i < y.Length ? y[i] : "<none>";
            if (l != r)
            {
                return "fresh:   " + l + Environment.NewLine + "patched: " + r;
            }
        }

        return "";
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(20000)]
    [InlineData(100000)]
    public void ATypedCharacterBuildsTheSameFewObjectsOnAPageOfAnySize(int rowCount)
    {
        var rows = string.Concat(Enumerable.Range(0, rowCount).Select(i => $"<p style=\"margin:0\">row {i}</p>"));
        var host = Start($"<!DOCTYPE html><body style=\"margin:0;font:14px/20px sans-serif\"><label for=f>Name</label><input id=f style=\"width:300px\"><div>{rows}</div></body>");
        var live = new AtspiLive(host, "t", IdOf);
        live.Refresh();
        live.TakeChanges();
        var b = host.BoundsOf("f")!.Value;
        var input = host.Platform.Injector;
        var id = host.Window.Id;
        input.PointerMove(id, b.X + 5, b.Y + 5);
        input.PointerButton(id, MouseButton.Left, true);
        input.PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        host.Step(0);
        live.Refresh();
        live.TakeChanges();

        var (patches, rebuilds, built) = (live.Patches, live.Rebuilds, live.ObjectsBuilt);
        var told = new List<string>();
        for (var i = 0; i < 6; i++)
        {
            input.Text(id, "k");
            host.Step(0);
            host.Step(0);
            var current = live.Refresh();
            told.AddRange(AccessibilityDiff.Compare(live.TakeChanges(), current).Select(c => c.Kind.ToString()));
        }

        Assert.Equal(rebuilds, live.Rebuilds);
        Assert.Equal(patches + 6, live.Patches);
        // The field itself is built again each time, and nothing else: the cost does not depend on how many rows the page has.
        Assert.Equal(6, live.ObjectsBuilt - built);
        Assert.Equal(6, told.Count(k => k == nameof(OnePlatform.Accessibility.AccessibilityNotificationKind.ValueChanged)));
    }
}
