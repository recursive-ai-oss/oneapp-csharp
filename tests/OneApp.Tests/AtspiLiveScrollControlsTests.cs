using OneApp.Accessibility;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneApp.Tests;

// The scroll buttons, scroll markers and marker group of a scroll container are in the accessibility picture, where a browser's tree has them, and
// follow the container as it scrolls. The expected lines are what Chrome prints for the same pages (one "role name {states}" per object, markers
// nested in their group) at scroll positions 0, 87, 174 and the end.
public sealed partial class AtspiLiveTests
{
    private const string ScrollStyle = """
        body{margin:0;font:14px/20px sans-serif}
        #s{position:absolute;left:20px;top:44px;width:200px;height:100px;overflow:auto;border:1px solid #000;scroll-marker-group:MODE}
        #s::scroll-marker-group{position:absolute;left:20px;top:10px;display:flex;gap:4px;height:24px}
        #s::scroll-button(block-start){content:"Up";position:absolute;left:240px;top:44px;width:40px;height:24px;box-sizing:border-box}
        #s::scroll-button(block-end){content:"Down";position:absolute;left:240px;top:120px;width:40px;height:24px;box-sizing:border-box}
        #s div{height:80px;background:#cde}#s div:nth-child(even){background:#edc}
        #s div::scroll-marker{display:block;min-width:20px;height:20px;background:#888}
        #s div:nth-child(1)::scroll-marker{content:"One"}#s div:nth-child(2)::scroll-marker{content:"Two"}
        #s div:nth-child(3)::scroll-marker{content:"Three"}#s div:nth-child(4)::scroll-marker{content:"Four"}
        #s div::scroll-marker:target-current{background:#e00}
        """;

    private static string ScrollPage(string mode) =>
        "<!doctype html><html><head><title>Scroll</title><style>" + ScrollStyle.Replace("MODE", mode, StringComparison.Ordinal) + "</style></head><body><div id=\"s\"><div>a</div><div>b</div><div>c</div><div>d</div></div></body></html>";

    private static readonly string[] ScrollPositionNames = ["0", "87", "174", "1000"];
    private static readonly double[] ScrollPositions = [0, 87, 174, 1000];

    private static readonly string[] MarkerNames = ["One", "Two", "Three", "Four"];

    private static string[] Group(bool tabs, int selected) =>
    [
        tabs ? "tablist \"\"" : "navigation \"\"",
        .. MarkerNames.Select((n, i) => tabs
            ? "  tab \"" + n + "\" {focusable=true" + (i == selected ? " selected=true" : "") + "}"
            : "  link \"" + n + "\" {focusable=true}"),
    ];

    private static string[] Buttons(int at) =>
    [
        at == 0 ? "button \"Up\" {disabled=true}" : "button \"Up\" {focusable=true}",
        at == 3 ? "button \"Down\" {disabled=true}" : "button \"Down\" {focusable=true}",
    ];

    // What Chrome prints for the parts of the container (its own lines for the document and the container left out), by mode and scroll position.
    private static string[] ChromeParts(string mode, int at)
    {
        var tabs = mode.EndsWith("tabs", StringComparison.Ordinal);
        return mode.StartsWith("before", StringComparison.Ordinal) ? [.. Group(tabs, at), .. Buttons(at)] : [.. Buttons(at), .. Group(tabs, at)];
    }

    // The picture's scroll parts in the same form, in tree order.
    private static List<string> PartLines(AtspiSnapshot s)
    {
        var lines = new List<string>();
        void Walk(AtspiNode n, int depth)
        {
            var part = n.Key.Contains("/scroll/", StringComparison.Ordinal);
            if (part)
            {
                var states = new List<string>();
                if (n.Has(Atspi.Focusable))
                {
                    states.Add("focusable=true");
                }

                if (n.AriaRole == "button" && !n.Has(Atspi.Enabled))
                {
                    states.Add("disabled=true");
                }

                if (n.Has(Atspi.Selected))
                {
                    states.Add("selected=true");
                }

                lines.Add(new string(' ', depth * 2) + n.AriaRole + " \"" + n.Name + "\"" + (states.Count > 0 ? " {" + string.Join(' ', states) + "}" : ""));
            }

            foreach (var c in n.Children)
            {
                Walk(c, part ? depth + 1 : 0);
            }
        }

        Walk(s.Root, 0);
        return lines;
    }

    // The container's own content as the picture lists it (the parts are its siblings): Chrome shows the current origin alone, as a tabpanel, in tabs mode, and every origin in links mode.
    private static void AssertContent(AtspiSnapshot s, string mode, int at)
    {
        // The parts stand beside the container, as its siblings; the container holds only its own content.
        var container = s.ById.Values.First(n => n.Dom.Id == "s");
        Assert.All(s.ById.Values.Where(n => n.Key.Contains("/scroll/", StringComparison.Ordinal) && n.AriaRole is "button" or "navigation" or "tablist"), n => Assert.Same(container.Parent, n.Parent));
        Assert.DoesNotContain(container.Children, n => n.Key.Contains("/scroll/", StringComparison.Ordinal));
        var content = container.Children.ToList();
        if (mode.EndsWith("tabs", StringComparison.Ordinal))
        {
            var panel = Assert.Single(content);
            Assert.Equal("tabpanel", panel.AriaRole);
            Assert.Equal(Atspi.Panel, panel.Role);
            Assert.Equal("abcd"[at].ToString(), panel.Dom.TextContent);
        }
        else
        {
            Assert.Equal(4, content.Count);
            Assert.DoesNotContain(content, n => n.AriaRole == "tabpanel");
        }
    }

    private static void ScrollTo(AppHost host, double y)
    {
        var page = host.DefaultWindow.Page!;
        page.ScrollElementTo(page.Page.Document.GetElementById("s"), 0, y);
        host.DefaultWindow.Screen.NoteScrolled();
        host.Step(0);
        host.Step(0);
    }

    [Theory]
    [InlineData("before tabs")]
    [InlineData("before")]
    [InlineData("after tabs")]
    [InlineData("after")]
    public void ScrollPartsStandWhereAndAsChromePrintsThemAndFollowTheScroll(string mode)
    {
        var host = Start(ScrollPage(mode));
        var live = new AtspiLive(host, "t", IdOf);
        var shown = live.Refresh();
        live.TakeChanges();
        var previous = AtspiSnapshot.Build(host, "t", IdOf);
        Assert.Equal(ChromeParts(mode, 0), PartLines(shown));
        AssertContent(shown, mode, 0);

        // Ahead of the content (the group, then the buttons) for "before", the buttons ahead and the group after it for "after".
        var holder = shown.ById.Values.First(n => n.Key.Contains("/scroll/", StringComparison.Ordinal)).Parent!;
        var tops = holder.Children.Where(n => n.Key.Contains("/scroll/", StringComparison.Ordinal)).ToList();
        if (mode.StartsWith("before", StringComparison.Ordinal))
        {
            Assert.Equal(tops, holder.Children.Take(tops.Count));
        }
        else
        {
            Assert.Equal(tops.Select(t => t.AriaRole), [.. holder.Children.Take(2).Select(t => t.AriaRole), holder.Children[^1].AriaRole]);
            Assert.Equal(holder.Children[^1].AriaRole, mode.EndsWith("tabs", StringComparison.Ordinal) ? "tablist" : "navigation");
        }

        var patches = live.Patches;
        for (var i = 1; i < ScrollPositions.Length; i++)
        {
            ScrollTo(host, ScrollPositions[i]);
            var current = live.Refresh();
            var log = live.TakeChanges();
            Assert.Equal(ChromeParts(mode, i), PartLines(current));
            AssertContent(current, mode, i);

            var fresh = AtspiSnapshot.Build(host, "t", IdOf);
            Assert.True(Dump(fresh) == Dump(current), "scrolled to " + ScrollPositionNames[i] + ": the patched picture differs from a fresh one" + Environment.NewLine + FirstDifference(Dump(fresh), Dump(current)));
            var expected = Events(AtspiChangeLog.Between(previous, null, fresh), fresh);
            Assert.True(expected == Events(log, current), "scrolled to " + ScrollPositionNames[i] + ": the events differ" + Environment.NewLine + expected + Environment.NewLine + "--" + Environment.NewLine + Events(log, current));
            if (mode.EndsWith("tabs", StringComparison.Ordinal))
            {
                var group = current.ById.Values.First(n => n.AriaRole == "tablist");
                // The AT-SPI bridge says SelectionChanged for a container whose selected items differ from what the log kept of it.
                Assert.True(log.Before.TryGetValue(group.Id, out var was) && AtspiSnapshot.SelectedIds(group) != was.FrozenSelection, "the tab list's selection changed");
            }

            previous = fresh;
        }

        Assert.Equal(patches + ScrollPositions.Length - 1, live.Patches);
    }

    [Fact]
    public void AScrollButtonAndAMarkerActLikeAPersonUsingThem()
    {
        var host = Start(ScrollPage("before tabs"));
        var live = new AtspiLive(host, "t", IdOf);
        var shown = live.Refresh();
        var page = host.DefaultWindow.Page!;
        double Top() => page.Layout.ScrollTop(page.Page.Document.GetElementById("s"));
        Assert.Equal(0, Top());

        void Press(string name)
        {
            var node = live.Current!.ById.Values.First(n => n.Key.Contains("/scroll/", StringComparison.Ordinal) && n.Name == name);
            Assert.True(PageActions.Press(node, () => { }));
            host.Step(0);
            host.Step(0);
            live.Refresh();
        }

        Press("Down");
        Assert.True(Top() > 60, "the Down button scrolls one page; at " + Top());
        Assert.Contains("  tab \"Two\" {focusable=true selected=true}", PartLines(live.Current!));

        Press("Four");
        Assert.True(Top() > 200, "the marker brings its section into view; at " + Top());
        Assert.Contains("  tab \"Four\" {focusable=true selected=true}", PartLines(live.Current!));
        Assert.Contains("button \"Down\" {disabled=true}", PartLines(live.Current!));
        Assert.NotNull(shown);
    }

    [Fact(Skip = "Known: OneRender 1.10.0 keeps the marker group, as a links one, when a style change turns scroll-marker-group to none.")]
    public void TheMarkerGroupGoesWhenAStyleTurnsItOff()
    {
        var host = Start(ScrollPage("before tabs"));
        var live = new AtspiLive(host, "t", IdOf);
        live.Refresh();
        host.DefaultWindow.Page!.MutableDocument!.Root.QuerySelector("#s").SetAttribute("style", "scroll-marker-group:none");
        host.Step(0);
        host.Step(0);
        Assert.Equal(Buttons(0), PartLines(live.Refresh()));
    }

    [Fact]
    public void ScrollPartsAppearAndGoWithTheStyleThatGivesThem()
    {
        var host = Start(ScrollPage("before tabs"));
        var live = new AtspiLive(host, "t", IdOf);
        live.Refresh();
        live.TakeChanges();
        var md = host.DefaultWindow.Page!.MutableDocument!;
        var s = md.Root.QuerySelector("#s");

        s.SetAttribute("style", "scroll-marker-group:none");
        host.Step(0);
        host.Step(0);
        var gone = live.Refresh();
        live.TakeChanges();
        var fresh = AtspiSnapshot.Build(host, "t", IdOf);
        Assert.Equal(Dump(fresh), Dump(gone));
        Assert.DoesNotContain(PartLines(gone), l => l.StartsWith("tablist", StringComparison.Ordinal));

        s.RemoveAttribute("style");
        host.Step(0);
        host.Step(0);
        var back = live.Refresh();
        fresh = AtspiSnapshot.Build(host, "t", IdOf);
        Assert.Equal(Dump(fresh), Dump(back));
        Assert.Equal(ChromeParts("before tabs", 0), PartLines(back));
    }
}
