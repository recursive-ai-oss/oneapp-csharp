using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Kit.Tests;

/// <summary>The kit on a host that answers layout, focus and timer questions: placement, focus and timed behaviour.</summary>
public class QueryTests
{
    private static Page<QueryHost> Open(OverlaySide side = OverlaySide.Bottom, OverlayAlign align = OverlayAlign.Start, double vw = 800, double vh = 600)
    {
        var page = new Page<QueryHost>(new QueryHost { Side = side, Align = align });
        page.Dom.Viewport = new DomSize(vw, vh);
        return page;
    }

    // The anchor (the popover wrapper) is at (ax, ay) 60x30; CSS puts a 200x120 layer where its side and the 4 px gap say.
    private static void Boxes(Page<QueryHost> p, double ax, double ay, double lx, double ly)
    {
        p.Dom.BoxResolver = n =>
        {
            if (n.Classes.Contains("popover"))
            {
                return new DomRect(ax, ay, 60, 30);
            }

            return n.Classes.Contains("layer") ? new DomRect(lx, ly, 200, 120) : null;
        };
    }

    [Fact]
    public void ALayerThatFitsStaysWhereCssPutIt()
    {
        var p = Open();
        Boxes(p, 100, 100, 100, 134);
        p.Dom.Click(".popover .trigger button");
        DomNode layer = p.Q(".popover .layer");
        Assert.False(layer.Style.ContainsKey("top"));
        Assert.Equal("bottom", layer.GetAttribute("data-side"));
        Assert.Contains("side-bottom", layer.Classes);
    }

    [Fact]
    public void ALayerBelowTheEdgeFlipsAboveAndSitsOnTheAnchor()
    {
        var p = Open();
        Boxes(p, 100, 500, 100, 534);   // would end at 654 in a 600 px window; above has 500 px
        p.Dom.Click(".popover .trigger button");
        DomNode layer = p.Q(".popover .layer");
        Assert.Equal("top", layer.GetAttribute("data-side"));
        Assert.Contains("placed", layer.Classes);
        Assert.Equal("-124px", layer.Style["top"]);   // 500 - 4 gap - 120 height, measured from the anchor's top
        Assert.Equal("0px", layer.Style["left"]);
    }

    [Fact]
    public void ALayerPastTheRightEdgeShiftsLeftToStayInside()
    {
        var p = Open();
        Boxes(p, 700, 100, 700, 134);   // 200 wide from 700 ends at 900 in an 800 px window
        p.Dom.Click(".popover .trigger button");
        DomNode layer = p.Q(".popover .layer");
        Assert.Equal("bottom", layer.GetAttribute("data-side"));
        Assert.Equal("-105px", layer.Style["left"]);   // 595 (800 - 5 padding - 200 wide) - 700
    }

    [Fact]
    public void ALayerKeepsItsSideAndIsCappedWhenNeitherSideHasRoom()
    {
        var p = Open(vh: 250);
        Boxes(p, 100, 100, 100, 134);   // overflows below (254 > 250) with 111 px of room after the padding, and only 100 px above
        p.Dom.Click(".popover .trigger button");
        // Neither side fits, so it stays on the requested side and is capped to the room there (a menu scrolls inside it).
        DomNode layer = p.Q(".popover .layer");
        Assert.Equal("bottom", layer.GetAttribute("data-side"));
        Assert.Equal("111px", layer.Style["--kit-available-height"]);
    }

    [Fact]
    public void OpeningThePopoverFocusesItsFirstControl()
    {
        var p = Open();
        p.Dom.Click(".popover .trigger button");
        Assert.True(p.Dom.IsFocused("#pop-input"));
    }

    [Fact]
    public void TheDialogOpensOnItsFirstEnabledControlAndTabWrapsPastTheInertOne()
    {
        var p = Open();
        p.Dom.Click("#dlg-trigger");
        Assert.True(p.Dom.IsFocused("#d-first"));
        p.Dom.Press("Tab");
        Assert.True(p.Dom.IsFocused("#d-last"));      // the disabled input and the inert button are skipped
        p.Dom.Press("Tab");
        Assert.True(p.Dom.IsFocused("#d-first"));     // wrapped
        p.Dom.Press("Tab", EventModifiers.Shift);
        Assert.True(p.Dom.IsFocused("#d-last"));      // wrapped backwards
        p.Dom.Press("Escape");
        Assert.True(p.Dom.IsFocused("#dlg-trigger"));  // focus returned to the opener
    }

    [Fact]
    public void TheTooltipAppearsAfterItsDelayOnTheContextsClock()
    {
        var p = Open();
        var clock = new ManualScheduler();
        p.Context.Scheduler = clock;
        p.Dom.Dispatch(".tooltip", id => new MouseEvent("mouseenter") { Target = id });
        Assert.Null(p.Dom.Query("[data-slot=tooltip-content]"));
        clock.Advance(TimeSpan.FromMilliseconds(499));
        Assert.Null(p.Dom.Query("[data-slot=tooltip-content]"));
        clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.NotNull(p.Dom.Query("[data-slot=tooltip-content]"));
        p.Dom.Dispatch(".tooltip", id => new MouseEvent("mouseleave") { Target = id });
        Assert.Null(p.Dom.Query("[data-slot=tooltip-content]"));
    }

    [Fact]
    public void LeavingBeforeTheDelayCancelsTheTooltipAndUnmountingCancelsItsTimer()
    {
        var p = Open();
        var clock = new ManualScheduler();
        p.Context.Scheduler = clock;
        p.Dom.Dispatch(".tooltip", id => new MouseEvent("mouseenter") { Target = id });
        Assert.Equal(1, clock.PendingCount);
        p.Dom.Dispatch(".tooltip", id => new MouseEvent("mouseleave") { Target = id });
        Assert.Equal(0, clock.PendingCount);
        p.Dom.Dispatch(".tooltip", id => new MouseEvent("mouseenter") { Target = id });
        p.Context.Unmount(p.Component);
        Assert.Equal(0, clock.PendingCount);
    }

    [Fact]
    public void AToastLeavesAfterItsDurationOnTheContextsClock()
    {
        var clock = new ManualScheduler();
        // A Toaster tells its model the host's clock when it mounts, so the context has its clock before the page is mounted.
        var host = new QueryHost();
        var dom = new ReferenceDocument();
        var ctx = new UiContext(dom) { Scheduler = clock };
        dom.Context = ctx;
        ctx.Mount(host);
        host.Messages.Show("Saved", duration: TimeSpan.FromSeconds(2));
        Assert.Single(dom.QueryAll("[data-slot=toast]"));
        clock.Advance(TimeSpan.FromSeconds(1.9));
        Assert.Single(dom.QueryAll("[data-slot=toast]"));
        clock.Advance(TimeSpan.FromSeconds(0.2));
        Assert.Empty(dom.QueryAll("[data-slot=toast]"));
    }
}
