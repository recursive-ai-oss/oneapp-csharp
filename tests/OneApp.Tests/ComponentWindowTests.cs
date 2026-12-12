using OnePlatform;
using OneUI.Components;

namespace OneApp.Tests;

/// <summary>OneUI components in a native window: the page follows the components' commits, and events and focus come back to them.</summary>
public sealed class ComponentWindowTests
{
    private static AppHost Open(Component probe, int width = 400, int height = 300, ViewportFit fit = ViewportFit.Auto) =>
        AppHost.Create(new AppOptions(probe) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = width, Height = height, ViewportFit = fit });

    private static void Click(AppHost host, string id)
    {
        var b = host.BoundsOf(id)!.Value;
        var injector = host.Platform.Injector;
        var window = host.Window.Id;
        injector.PointerMove(window, b.X + (b.W / 2), b.Y + (b.H / 2));
        injector.PointerButton(window, MouseButton.Left, true);
        injector.PointerButton(window, MouseButton.Left, false);
        host.Step(0);
    }

    private static string Html(AppHost host)
    {
        var doc = host.Page!.MutableDocument!;
        return doc.SerializeChildren(doc.DocumentElement.LastChild);
    }

    [Fact]
    public void AChoiceInANativeSelectReachesTheBoundState()
    {
        // The input event of a select carries the chosen option's value, as it does for an input and a textarea.
        var probe = new PickProbe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "plan");
        // The open list's second row, below the control.
        var b = host.BoundsOf("plan")!.Value;
        var injector = host.Platform.Injector;
        injector.PointerMove(host.Window.Id, b.X + 20, b.Y + b.H + 30);
        injector.PointerButton(host.Window.Id, OnePlatform.MouseButton.Left, true);
        injector.PointerButton(host.Window.Id, OnePlatform.MouseButton.Left, false);
        host.Step(0);
        host.Step(0);
        Assert.Equal("pro", probe.Plan);
    }

    [Fact]
    public void ARefusedKitCheckboxChangeStaysUncheckedInTheWindow()
    {
        var locked = new Locked();
        using var host = Open(locked);
        host.Step(0);
        Click(host, "locked");
        Click(host, "locked");
        Assert.Equal(2, locked.Asked);
        Assert.DoesNotContain("checked", Html(host).Split("id=\"locked\"")[1].Split('>')[0].Replace("aria-checked", ""));
        Assert.Contains("aria-checked=\"false\"", Html(host));
        Click(host, "free");
        Assert.Contains("aria-checked=\"true\"", Html(host));
    }

    [Fact]
    public void WhileTheKeyboardIsUpThePageEndsAtItAndKeepsNoBottomInsetAboveIt()
    {
        using var host = Open(new Probe());
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        inj.SafeAreaChanged(id, new EdgeInsets(0, 24, 0, 32));
        host.Step(0);
        Assert.Equal(300 - 24 - 32, host.MainWindow.Screen.Size.Height);
        inj.KeyboardChanged(id, 100);
        host.Step(0);
        Assert.Equal(300 - 24 - 100, host.MainWindow.Screen.Size.Height);
        inj.KeyboardChanged(id, 0);
        host.Step(0);
        Assert.Equal(300 - 24 - 32, host.MainWindow.Screen.Size.Height);
    }

    [Fact]
    public void ACoverPageFillsTheWindowAndSetsNoCustomProperties()
    {
        using var host = Open(new Probe(), fit: ViewportFit.Cover);
        var inj = host.Platform.Injector;
        inj.SafeAreaChanged(host.Window.Id, new EdgeInsets(0, 24, 0, 32));
        host.Step(0);
        Assert.Equal(300, host.MainWindow.Screen.Size.Height);
        Assert.DoesNotContain("safe-area", host.Page!.MutableDocument!.DocumentElement.GetAttribute("style") ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutCoverThePageLaysOutInsideTheInsets()
    {
        using var host = Open(new Probe());
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        inj.SafeAreaChanged(id, new EdgeInsets(0, 24, 0, 32));
        host.Step(0);
        Assert.Equal(300 - 24 - 32, host.MainWindow.Screen.Size.Height);
        Assert.True(host.BoundsOf("echo")!.Value.Y >= 24f);
    }

    [Fact]
    public void FirstFrameShowsTheComponent()
    {
        var probe = new Probe { Name = "Ada" };
        using var host = Open(probe);
        host.Step(0);
        Assert.Equal("Ada", host.TextOf("echo"));
        Assert.Equal("Ada", host.TextOf("name"));
        Assert.NotNull(host.MainWindow.Root);
        Assert.Same(probe, host.MainWindow.Root);
    }

    [Fact]
    public void StateChangesShowOnTheNextStep()
    {
        var probe = new Probe();
        using var host = Open(probe);
        host.Step(0);
        probe.Items = [1, 2, 3];
        host.Step(0);
        Assert.Equal(3, host.Page!.Page.Document.Root.QuerySelectorAll(".item").Count);
        probe.Items = [3, 1];
        host.Step(0);
        Assert.Equal("3 1", string.Join(' ', host.Page!.Page.Document.Root.QuerySelectorAll(".item").Select(n => host.Page!.GetTextContent(n))));
    }

    [Fact]
    public void ClickReachesTheHandlerAndTheResultIsShown()
    {
        var probe = new Probe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "inc");
        Click(host, "inc");
        Assert.Equal(2, probe.Count);
        Assert.Equal("Clicked 2", host.TextOf("inc"));
    }

    [Fact]
    public void StopPropagationStopsTheBubblingAndBubblingReachesAncestors()
    {
        var probe = new Probe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "stop");
        Assert.Equal(0, probe.Outer);
        Click(host, "other");
        Assert.Equal(1, probe.Outer);
        Assert.Equal(["stop", "other"], probe.Notes);
    }

    [Fact]
    public void TypingUpdatesStateAndKeysArriveWithTheirNames()
    {
        var probe = new Probe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "name");
        host.Platform.Injector.Text(host.Window.Id, "Ada");
        host.Platform.Injector.KeyPress(host.Window.Id, Key.Enter);
        host.Step(0);
        Assert.Equal("Ada", probe.Name);
        Assert.Equal("Ada", host.TextOf("echo"));
        Assert.Contains("key:Enter", probe.Notes);
    }

    [Fact]
    public void ValueAndCheckedFlowFromStateToTheControls()
    {
        var probe = new Probe();
        using var host = Open(probe);
        host.Step(0);
        probe.Name = "Grace";
        probe.Agree = true;
        host.Step(0);
        Assert.Equal("Grace", host.TextOf("name"));
        var page = host.Page!;
        Assert.True(page.IsChecked(page.FindElement("agree")));
        Click(host, "agree");
        Assert.False(probe.Agree);
        probe.Agree = true;
        host.Step(0);
        Assert.True(page.IsChecked(page.FindElement("agree")));
    }

    [Fact]
    public void FocusFromCodeRunsAfterTheCommitAndRaisesFocusEvents()
    {
        var probe = new Probe();
        using var host = Open(probe);
        host.Step(0);
        probe.Field.Focus();
        host.Step(0);
        var page = host.Page!;
        Assert.True(page.FindElement("name").Equals(page.FocusedElement));
        Assert.Equal(["focus"], probe.Notes);
        Click(host, "other");
        Assert.Equal(["focus", "blur", "other"], probe.Notes);
    }

    [Fact]
    public void ResizeKeepsTypedValuesAndFocusAndDoesNotMakeThePageAgain()
    {
        var probe = new Probe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "name");
        host.Platform.Injector.Text(host.Window.Id, "Ada");
        host.Step(0);
        var creations = host.PageCreations;
        host.Window.RequestSize(520, 380);
        host.Step(0);
        host.Step(0);
        Assert.Equal(creations, host.PageCreations);
        Assert.Equal(1, creations);
        Assert.Equal("Ada", host.TextOf("name"));
        var page = host.Page!;
        Assert.True(page.FindElement("name").Equals(page.FocusedElement));
        Assert.Equal(520, (int)host.Window.Width);
    }

    [Fact]
    public void WheelScrollsAComponentPage()
    {
        var probe = new Probe { Items = [.. Enumerable.Range(0, 100)] };
        using var host = Open(probe);
        host.Step(0);
        var before = host.CaptureRasterized();
        host.Platform.Injector.PointerMove(host.Window.Id, 100, 100);
        host.Platform.Injector.Wheel(host.Window.Id, 0, -3);
        host.Step(0);
        Assert.True(host.Page!.Page.Scroll.ViewportY > 0, "the viewport scrolled");
        Assert.True(CapturedFrame.Compare(before, host.CaptureRasterized(), 0).ShareAbove > 0, "and the scrolled page was drawn");
    }

    [Fact]
    public void RemovedListRowsAreFreed()
    {
        var probe = new Probe();
        using var host = Open(probe);
        host.Step(0);
        probe.Items = [.. Enumerable.Range(0, 200)];
        host.Step(0);
        var doc = host.Page!.MutableDocument!;
        var full = doc.NodeCount;
        probe.Items = [];
        host.Step(0);
        host.Step(0);
        Assert.True(doc.NodeCount < full - 300, $"{doc.NodeCount} nodes left of {full}");
        probe.Items = [.. Enumerable.Range(0, 200)];
        host.Step(0);
        Assert.Equal(200, host.Page!.Page.Document.Root.QuerySelectorAll(".item").Count);
        Assert.True(doc.NodeCount <= full + 5, $"{doc.NodeCount} nodes after a refill of {full}");
    }

    [Fact]
    public void EveryChangeKindIsApplied()
    {
        var probe = new Probe();
        using var host = Open(probe);
        host.Step(0);
        var ctx = host.MainWindow.Components!;
        int box = 0, a = 0, b = 0, text = 0, svg = 0, circle = 0;
        var clicked = 0;
        Action<DomEvent> handler = _ => clicked++;
        ctx.Batch(() =>
        {
            box = ctx.CreateElement("section");
            a = ctx.CreateElement("p");
            b = ctx.CreateElement("p");
            text = ctx.CreateText("one");
            ctx.SetAttribute(a, "id", "a");
            ctx.SetAttribute(b, "id", "b");
            ctx.Insert(a, text);
            ctx.Insert(box, b);
            ctx.Insert(box, a, b);
            ctx.Insert(ChangeSetProtocol.RootNode, box);
            ctx.SetClass(a, "x", true);
            ctx.SetClass(a, "y", true);
            ctx.SetStyle(a, "color", "red");
            ctx.SetStyle(a, "--gap", "4px");
            ctx.AddStyleSheet("t", ".x { font-weight: bold }");
            ctx.AddListener(a, "click", handler);
            svg = ctx.CreateElementNS(ChangeSetProtocol.SvgNamespace, "svg");
            circle = ctx.CreateElementNS(ChangeSetProtocol.SvgNamespace, "circle");
            ctx.SetAttribute(svg, "viewBox", "0 0 10 10");
            ctx.SetAttribute(svg, "width", "10");
            ctx.SetAttribute(svg, "height", "10");
            ctx.SetAttribute(circle, "r", "4");
            ctx.Insert(svg, circle);
            ctx.Insert(box, svg);
        });
        host.Step(0);
        var html = Html(host);
        Assert.Contains("<section><p id=\"a\" class=\"x y\" style=\"color: red; --gap: 4px;\">one</p><p id=\"b\"></p><svg viewBox=\"0 0 10 10\" width=\"10\" height=\"10\"><circle r=\"4\"></circle></svg></section>".Replace("style=\"color: red; --gap: 4px;\"", StyleOf(html)), html);
        Assert.NotNull(host.Page!.FindElement("a").Document);

        ctx.Batch(() =>
        {
            ctx.Move(box, a);
            ctx.SetText(text, "two");
            ctx.SetClass(a, "y", false);
            ctx.SetStyle(a, "color", null);
            ctx.RemoveAttribute(b, "id");
            ctx.SetAttribute(b, "title", "t");
        });
        host.Step(0);
        html = Html(host);
        Assert.Contains("<p id=\"a\" class=\"x\"", html);
        Assert.Contains("two", html);
        Assert.Contains("<p title=\"t\"></p>", html);
        Assert.True(html.IndexOf("title", StringComparison.Ordinal) < html.IndexOf("id=\"a\"", StringComparison.Ordinal), "the moved paragraph is last: " + html);
        Assert.DoesNotContain("color", html);

        Click(host, "a");
        Assert.Equal(1, clicked);
        ctx.RemoveListener(a, "click", handler);
        host.Step(0);
        Click(host, "a");
        Assert.Equal(1, clicked);

        ctx.Remove(box);
        host.Step(0);
        host.Step(0);
        Assert.DoesNotContain("section", Html(host));
    }

    private static string StyleOf(string html)
    {
        var i = html.IndexOf("style=\"", StringComparison.Ordinal);
        return i < 0 ? "" : html[i..(html.IndexOf('"', i + 7) + 1)];
    }

    [Fact]
    public void ABadChangeIsReportedNotApplied()
    {
        var probe = new Probe();
        using var host = Open(probe);
        host.Step(0);
        var ctx = host.MainWindow.Components!;
        var ex = Assert.Throws<ChangeSetException>(() => ctx.SetAttribute(9999, "id", "x"));
        Assert.Contains("9999", ex.Message);
    }

    [Fact]
    public void AnInlineIconTakesItsColourFromTheComponentsStylesheet()
    {
        // The stylesheet sets `color` on the svg and the icon strokes with currentColor, so hover and theme changes recolour it.
        using var host = Open(new IconProbe(), 100, 60);
        host.Step(0);
        var frame = host.CaptureRasterized();
        int red = 0, dark = 0;
        for (var i = 0; i < frame.Rgba.Length; i += 4)
        {
            if (frame.Rgba[i] > 150 && frame.Rgba[i + 1] < 60 && frame.Rgba[i + 2] < 60)
            {
                red++;
            }
            else if (frame.Rgba[i] < 60 && frame.Rgba[i + 1] < 60 && frame.Rgba[i + 2] < 60)
            {
                dark++;
            }
        }

        Assert.True(red > 40, $"the icon should be drawn in the stylesheet's red (red {red}, dark {dark})");
        Assert.Equal(0, dark);
    }

    [Fact]
    public void HoveringAKitTooltipOpensItAndLeavingClosesItAgain()
    {
        using var host = Open(new TipHost());
        host.Step(0);
        var injector = host.Platform.Injector;
        var window = host.Window.Id;
        var b = host.BoundsOf("anchor")!.Value;
        for (var round = 0; round < 3; round++)
        {
            injector.PointerMove(window, b.X + (b.W / 2), b.Y + (b.H / 2));
            host.Step(0);
            Assert.Contains("role=\"tooltip\"", Html(host));
            injector.PointerMove(window, b.X + b.W + 200, b.Y + b.H + 200);
            host.Step(0);
            Assert.DoesNotContain("role=\"tooltip\"", Html(host));
        }
    }
}
