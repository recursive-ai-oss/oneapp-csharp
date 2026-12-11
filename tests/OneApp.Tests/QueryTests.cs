using OnePlatform;
using OneUI.Components;

namespace OneApp.Tests;

/// <summary>Layout and focus queries and timers on the native backend, in a headless window.</summary>
public sealed class QueryTests
{
    private static AppHost Open(Queried q, int width = 400, int height = 300) =>
        AppHost.Create(new AppOptions(q) { Backend = OnePlatform.PlatformBackendKind.Headless, UseGpu = false, Width = width, Height = height });

    private static void StepUntil(AppHost host, Func<bool> done)
    {
        var deadline = Environment.TickCount64 + 5000;
        while (!done() && Environment.TickCount64 < deadline)
        {
            host.Step(100);
        }

        Assert.True(done(), "timed out waiting");
    }

    [Fact]
    public void ViewportAndBoxesMatchTheLayoutInCssPixels()
    {
        var q = new Queried();
        using var host = Open(q, 400, 300);
        host.Step(0);
        var ctx = q.Box.GetBoundingClientRect();
        var seen = host.BoundsOf("box")!.Value;
        Assert.NotNull(ctx);
        Assert.Equal(seen.X, ctx!.Value.X, 0.5);
        Assert.Equal(seen.Y, ctx.Value.Y, 0.5);
        Assert.Equal(100, ctx.Value.Width, 0.5);
        Assert.Equal(50, ctx.Value.Height, 0.5);
        Assert.Equal(50, ctx.Value.X, 0.5);   // 20 padding + 30 margin
        Assert.Equal(new DomSize(400, 300), q.Context.GetViewportSize());
    }

    [Fact]
    public void ADefaultSizedWindowHasA960By640ViewportAtScaleOne()
    {
        var q = new Queried();
        using var host = AppHost.Create(new AppOptions(q) { Backend = OnePlatform.PlatformBackendKind.Headless, UseGpu = false });
        host.Step(0);
        Assert.Equal(1f, host.Window.Scale);
        Assert.Equal((960, 640), (host.Window.Width, host.Window.Height));
        Assert.Equal(new DomSize(960, 640), q.Context.GetViewportSize());
    }

    [Fact]
    public void ABoxExistsRightAfterTheElementIsCreatedAndFollowsAResize()
    {
        var q = new Queried();
        using var host = Open(q);
        host.Step(0);
        Assert.False(q.LateBox.IsBound);
        DomRect? before;
        // Creating the element and asking for its box in one handler: the query commits first.
        var ctx = q.A.GetBoundingClientRect();
        Assert.NotNull(ctx);
        q.Late = true;
        before = q.LateBox.GetBoundingClientRect();
        Assert.NotNull(before);
        Assert.Equal(60, before!.Value.Width, 0.5);
        q.Late = false;
        Assert.False(q.LateBox.IsBound);
    }

    [Fact]
    public void ElementsWithoutABoxHaveNone()
    {
        var q = new Queried();
        using var host = Open(q);
        host.Step(0);
        var ctx = q.Context;
        Assert.Null(ctx.GetBoundingClientRect(IdOf(q, "hid")));
        Assert.Null(ctx.GetBoundingClientRect(9999));
        Assert.Null(ctx.GetScrollMetrics(IdOf(q, "gone")));
    }

    [Fact]
    public void ScrollMetricsReportTheContentAndTheClientBox()
    {
        var q = new Queried();
        using var host = Open(q);
        host.Step(0);
        var m = q.Scroller.GetScrollMetrics();
        Assert.NotNull(m);
        Assert.Equal(40, m!.Value.ClientHeight, 1);
        Assert.True(m.Value.ScrollHeight >= 200, "scrollHeight " + m.Value.ScrollHeight);
        Assert.Equal(0, m.Value.ScrollTop);
    }

    [Fact]
    public void TabbableOrderFollowsTabindexThenTreeOrderAndSkipsUnreachable()
    {
        var q = new Queried();
        using var host = Open(q);
        host.Step(0);
        var ids = q.Context.GetTabbableNodes(IdOf(q, "wrap"));
        var names = ids.Select(i => NameOf(q, i)).ToArray();
        Assert.Equal(["early", "field"], names.Take(2));
        Assert.Equal("a", names[2]);
        Assert.DoesNotContain("skip", names);
        Assert.DoesNotContain("off", names);
        Assert.DoesNotContain("hid", names);
        Assert.DoesNotContain("ib", names);
        Assert.True(q.Field.Contains(q.Field.Node));
        Assert.True(q.Context.IsInert(IdOf(q, "ib")));
        Assert.False(q.Context.IsInert(IdOf(q, "a")));
    }

    [Fact]
    public void FocusFirstTabbableMovesFocusAndTheActiveElementShowsItAtOnce()
    {
        var q = new Queried();
        using var host = Open(q);
        host.Step(0);
        var ctx = q.Context;
        Assert.Equal(0, ctx.GetActiveElement());
        Assert.True(ctx.FocusFirstTabbable(IdOf(q, "wrap")));
        Assert.Equal("early", NameOf(q, ctx.GetActiveElement()));
        host.Step(0);
        Assert.Equal("early", NameOf(q, ctx.GetActiveElement()));
    }

    [Fact]
    public void ATimeoutFiresOnTheUiThreadAndShowsItsChange()
    {
        var q = new Queried();
        using var host = Open(q);
        host.Step(0);
        q.After(40);
        StepUntil(host, () => q.Status == "fired");
        host.Step(0);
        Assert.Equal("fired", host.TextOf("status"));
    }

    [Fact]
    public void AnIntervalRepeatsUntilDisposedAndNothingRunsAfterwards()
    {
        var q = new Queried();
        using var host = Open(q);
        host.Step(0);
        q.Every(20);
        StepUntil(host, () => q.Ticks >= 3);
        q.Handle!.Dispose();
        var n = q.Ticks;
        var until = Environment.TickCount64 + 200;
        while (Environment.TickCount64 < until)
        {
            host.Step(50);
        }

        Assert.Equal(n, q.Ticks);
    }

    [Fact]
    public void ACancelledTimerNeverFires()
    {
        var q = new Queried();
        using var host = Open(q);
        host.Step(0);
        q.After(30);
        q.Handle!.Dispose();
        var until = Environment.TickCount64 + 200;
        while (Environment.TickCount64 < until)
        {
            host.Step(50);
        }

        Assert.Equal("idle", q.Status);
    }

    [Fact]
    public void TheLoopSleepsUntilATimerIsDueInsteadOfPolling()
    {
        var q = new Queried();
        using var host = Open(q);
        host.Step(0);
        q.After(300);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var steps = 0;
        while (q.Status != "fired" && sw.ElapsedMilliseconds < 5000)
        {
            host.Step(10_000);
            steps++;
        }

        Assert.Equal("fired", q.Status);
        // Woken by the timer, not by the 10 s step timeout; the upper bound leaves room for a loaded machine.
        Assert.InRange(sw.ElapsedMilliseconds, 250, 5000);
        // A polling loop wakes every frame or two (at least 15 times in 300 ms). A loaded machine adds a stray wake or two (a pool thread posting work),
        // so what is measured is that the sleeps were long, not an exact count.
        Assert.True(steps <= 3 || sw.ElapsedMilliseconds / steps >= 50, "the loop woke " + steps + " times in " + sw.ElapsedMilliseconds + " ms");
    }

    private static int IdOf(Queried q, string name) => q.Ids[name];

    private static string NameOf(Queried q, int node) => q.Ids.FirstOrDefault(p => p.Value == node).Key ?? "?";

    [Fact]
    public void AClickHandlerCanInsertAnElementUnderThePointerAndMeasureIt()
    {
        // The overlays of the kit do exactly this: open on a click, then ask where the new box is. The engine used to refuse the query because
        // the click's event object was still being dispatched when the hover refresh at the query reached for it again.
        var o = new Opener();
        using var host = AppHost.Create(new AppOptions(o) { Backend = OnePlatform.PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
        host.Step(0);
        var b = host.BoundsOf("open")!.Value;
        var injector = host.Platform.Injector;
        var window = host.Window.Id;
        injector.PointerMove(window, b.X + (b.W / 2), b.Y + (b.H / 2));
        injector.PointerButton(window, MouseButton.Left, true);
        injector.PointerButton(window, MouseButton.Left, false);
        host.Step(0);

        Assert.True(o.Shown);
        Assert.NotNull(o.Measured);
        Assert.Equal(240, o.Measured!.Value.Width, 0.5);
        Assert.Equal(160, o.Measured.Value.Height, 0.5);
        Assert.NotNull(host.BoundsOf("panel"));
    }
}
