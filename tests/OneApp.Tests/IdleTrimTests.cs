using OneApp;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>A page that stays unchanged trims its memory inside the loop's own wake-up, a hidden window trims at once, and the delay can be set or switched off.</summary>
public sealed class IdleTrimTests
{
    private sealed class Clock
    {
        public double Ms = 1000;
    }

    private static AppHost Open(Clock clock, TimeSpan? idleTrim = null)
    {
        var rows = string.Concat(Enumerable.Range(0, 400).Select(i => $"<div style='display:flex;gap:4px'><b>Row {i}</b><span>detail</span></div>"));
        var html = "<body style='margin:0;background:#fff'><input id=f style='display:block'>" + rows + "</body>";
        var options = new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 320, Height = 240 };
        if (idleTrim is { } t)
        {
            options = new AppOptions(options) { IdleTrim = t };
        }

        var host = AppHost.Create(options);
        host.TimeSource = () => clock.Ms;
        host.Step(0);
        return host;
    }

    private static double TrimTime(AppHost host, Clock clock) => host.MainWindow.Screen.Interactive!.NextIdleTrimTime(clock.Ms);

    [Fact]
    public void ThePageAsksTheLoopForTheTrimAfterTheDefaultDelayAndOnlyOnce()
    {
        var clock = new Clock();
        using var host = Open(clock);
        var at = TrimTime(host, clock);
        Assert.Equal(clock.Ms + 5000, at, 1);
        Assert.True(host.MainWindow.NextWake(clock.Ms) <= at, "the window's wake-up includes the trim, so no timer of the app's own is needed");
        var before = host.CaptureRasterized();
        clock.Ms = at;
        host.Step(0);
        Assert.True(double.IsPositiveInfinity(TrimTime(host, clock)), "trimmed: the loop is not woken for it again");
        Assert.True(double.IsPositiveInfinity(host.MainWindow.NextWake(clock.Ms)), "an idle page without a focused field sleeps");
        Assert.Equal(before.Rgba, host.CaptureRasterized().Rgba);
    }

    [Fact]
    public void AChangeAfterTheTrimDrawsTheWholePageAndTheDelayStartsAgain()
    {
        var clock = new Clock();
        using var host = Open(clock, TimeSpan.FromSeconds(2));
        Assert.Equal(clock.Ms + 2000, TrimTime(host, clock), 1);
        clock.Ms += 2000;
        host.Step(0);
        Assert.True(double.IsPositiveInfinity(TrimTime(host, clock)));
        var field = host.BoundsOf("f")!.Value;
        var id = host.Window.Id;
        host.Platform.Injector.PointerMove(id, field.X + 5, field.Y + 5);
        host.Platform.Injector.PointerButton(id, MouseButton.Left, true);
        host.Platform.Injector.PointerButton(id, MouseButton.Left, false);
        host.Platform.Injector.Text(id, "ab");
        clock.Ms += 10;
        host.Step(0);
        Assert.Equal("ab", host.TextOf("f"));
        Assert.Equal(clock.Ms + 2000, TrimTime(host, clock), 1);
    }

    [Fact]
    public void ZeroSwitchesTheTrimOff()
    {
        var clock = new Clock();
        using var host = Open(clock, TimeSpan.Zero);
        Assert.True(double.IsPositiveInfinity(TrimTime(host, clock)));
        clock.Ms += 600_000;
        host.Step(0);
        Assert.True(double.IsPositiveInfinity(host.MainWindow.NextWake(clock.Ms)));
        host.MainWindow.Screen.PageHidden = true;
        Assert.True(double.IsPositiveInfinity(TrimTime(host, clock)));
    }

    [Fact]
    public void AMinimizedWindowTrimsAtOnceAndShowsTheSameFrameWhenRestored()
    {
        var clock = new Clock();
        using var host = Open(clock);
        var before = host.CaptureRasterized();
        Assert.False(double.IsPositiveInfinity(TrimTime(host, clock)));
        host.MainWindow.Minimize();
        host.Step(0);
        Assert.True(host.MainWindow.Screen.PageHidden);
        Assert.True(double.IsPositiveInfinity(TrimTime(host, clock)), "the page trimmed when it was hidden, long before the delay");
        host.MainWindow.Restore();
        host.Step(0);
        Assert.False(host.MainWindow.Screen.PageHidden);
        Assert.Equal(before.Rgba, host.CaptureRasterized().Rgba);
    }

    [Fact]
    public void AppGoingToTheBackgroundTrimsAtOnce()
    {
        var clock = new Clock();
        using var host = Open(clock);
        Assert.False(double.IsPositiveInfinity(TrimTime(host, clock)));
        host.SimulateLifecycle(AppLifecycleState.Paused);
        Assert.True(double.IsPositiveInfinity(TrimTime(host, clock)));
    }
}
