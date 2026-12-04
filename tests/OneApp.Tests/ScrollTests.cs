using OneUI.Components;

namespace OneApp.Tests;

/// <summary>Programmatic scrolling (change-set protocol 3) on the native backend, in a headless window with nested scroll containers.</summary>
public sealed class ScrollTests
{
    private static AppHost Open(Scrolly s)
    {
        var host = AppHost.Create(new AppOptions(s) { Backend = OnePlatform.PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 400 });
        host.Step(0);
        return host;
    }

    private static ScrollMetrics Metrics(ElementRef e) => e.GetScrollMetrics()!.Value;

    [Fact]
    public void StartAlignsTheRowWithEveryContainerAboveItInnermostFirst()
    {
        var s = new Scrolly();
        using var host = Open(s);
        s.Row10.ScrollIntoView(ScrollAlignment.Start);
        Assert.Equal(250, Metrics(s.Inner).ScrollTop, 1);
        // The outer container then brings the inner box (which now shows the row at its top) to its own top.
        Assert.Equal(100, Metrics(s.Outer).ScrollTop, 1);
        Assert.Equal(s.Outer.GetBoundingClientRect()!.Value.Y, s.Row10.GetBoundingClientRect()!.Value.Y, 1);
        host.Step(0);
        Assert.Equal(250, Metrics(s.Inner).ScrollTop, 1);
    }

    [Fact]
    public void EndCenterAndNearestFollowTheirEdges()
    {
        var s = new Scrolly();
        using var host = Open(s);
        s.Inner.ScrollTo(null, 0);
        s.Outer.ScrollTo(null, 100);
        var inner = Metrics(s.Inner);

        s.Row19.ScrollIntoView(ScrollAlignment.End);
        var box = s.Inner.GetBoundingClientRect()!.Value;
        var row = s.Row19.GetBoundingClientRect()!.Value;
        Assert.Equal(box.Y + 0 + inner.ClientHeight, row.Bottom, 1.5);

        s.Inner.ScrollTo(null, 0);
        s.Row10.ScrollIntoView(ScrollAlignment.Center);
        box = s.Inner.GetBoundingClientRect()!.Value;
        row = s.Row10.GetBoundingClientRect()!.Value;
        Assert.Equal(box.Y + inner.ClientHeight / 2.0, row.Y + row.Height / 2, 1.5);

        // Row 5 is fully visible in the inner box now (rows 7.. are around the middle): nearest changes nothing.
        s.Inner.ScrollTo(null, 100);
        var before = Metrics(s.Inner).ScrollTop;
        s.Row5.ScrollIntoView(ScrollAlignment.Nearest);
        Assert.Equal(before, Metrics(s.Inner).ScrollTop);
        // Row 19 is below: nearest brings its end edge to the bottom edge, not its start to the top.
        s.Row19.ScrollIntoView(ScrollAlignment.Nearest);
        // (The row ends 15 px above the box's bottom edge: the horizontal scrollbar is drawn there.)
        Assert.Equal(500 - (inner.ClientHeight - 15), Metrics(s.Inner).ScrollTop, 1.5);
        Assert.True(s.Row19.GetBoundingClientRect()!.Value.Bottom <= s.Inner.GetBoundingClientRect()!.Value.Bottom);
    }

    [Fact]
    public void InlineAlignmentScrollsTheHorizontalAxisAndClamps()
    {
        var s = new Scrolly();
        using var host = Open(s);
        s.Wide.ScrollIntoView(ScrollAlignment.Nearest, ScrollAlignment.End);
        var m = Metrics(s.Inner);
        Assert.True(m.ScrollWidth >= 400);
        Assert.Equal(m.ScrollWidth - m.ClientWidth, m.ScrollLeft, 1.5);
        // Start puts the wide row's left edge at the container's left edge, which is scrollLeft 0 again.
        s.Wide.ScrollIntoView(ScrollAlignment.Nearest, ScrollAlignment.Start);
        Assert.Equal(0, Metrics(s.Inner).ScrollLeft, 1.5);
        // Pushing past the range clamps (the page counts the vertical bar's 15 px, which clientWidth does not subtract).
        s.Inner.ScrollBy(5000, 0);
        Assert.InRange(Metrics(s.Inner).ScrollLeft, m.ScrollWidth - m.ClientWidth, m.ScrollWidth - m.ClientWidth + 15);
    }

    [Fact]
    public void ScrollToLeavesANullAxisAndClampsToTheRange()
    {
        var s = new Scrolly();
        using var host = Open(s);
        s.Inner.ScrollTo(null, 40);
        s.Inner.ScrollTo(30, null);
        var m = Metrics(s.Inner);
        Assert.Equal(30, m.ScrollLeft, 0.5);
        Assert.Equal(40, m.ScrollTop, 0.5);
        s.Inner.ScrollTo(99999, -5);
        m = Metrics(s.Inner);
        Assert.InRange(m.ScrollLeft, m.ScrollWidth - m.ClientWidth, m.ScrollWidth - m.ClientWidth + 15);
        Assert.Equal(0, m.ScrollTop);
        s.Inner.ScrollTop = 99999;
        m = Metrics(s.Inner);
        Assert.InRange(m.ScrollTop, m.ScrollHeight - m.ClientHeight, m.ScrollHeight - m.ClientHeight + 15);
        Assert.Equal(m.ScrollTop, s.Inner.ScrollTop, 0.5);
    }

    [Fact]
    public void ScrollByAddsToThePositionAndSmoothJumps()
    {
        var s = new Scrolly();
        using var host = Open(s);
        s.Inner.ScrollBy(0, 60);
        s.Inner.ScrollBy(10, -20, ScrollBehavior.Smooth);
        var m = Metrics(s.Inner);
        Assert.Equal(40, m.ScrollTop, 0.5);
        Assert.Equal(10, m.ScrollLeft, 0.5);
        // A box that does not scroll is left alone.
        s.Row0.ScrollBy(0, 50);
        Assert.Equal(0, Metrics(s.Row0).ScrollTop);
    }

    [Fact]
    public void TheNewPositionIsDrawnAndSeenByLayoutQueries()
    {
        var s = new Scrolly();
        using var host = Open(s);
        var before = s.Row10.GetBoundingClientRect()!.Value.Y;
        s.Inner.ScrollTo(null, 100);
        host.Step(0);
        Assert.Equal(before - 100, s.Row10.GetBoundingClientRect()!.Value.Y, 1);
    }
}
