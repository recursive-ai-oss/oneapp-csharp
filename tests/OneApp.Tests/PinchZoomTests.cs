#if ONEAPP_HARNESS
using OnePlatform;
using OneApp.Mobile;
using Xunit;

namespace OneApp.Tests;

/// <summary>Two fingers on a touch screen zoom the page, as a pinch does in a browser.</summary>
[Collection("Harness listeners")]
public sealed class PinchZoomTests : IDisposable
{
    private const string Html = "<title>Pinch</title><style>body{margin:0;font:16px sans-serif}#box{width:200px;height:100px;background:#3b82f6}</style><div id=box>Pinch me</div>";

    private readonly HarnessTests _h = new();

    public void Dispose() => _h.Dispose();

    private AppHost Start(bool shortcuts = true) =>
        AppHost.Create(new AppOptions(Html)
        {
            Title = "Pinch",
            Width = 800,
            Height = 560,
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            ZoomShortcuts = shortcuts,
            Harness = "unix:" + _h.SocketPath("pz"),
        });

    [Fact]
    public void SpreadingTwoFingersZoomsInAndClosingThemZoomsBackOut()
    {
        if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
        {
            return;
        }

        using var host = Start();
        HarnessTests.Drive(host, null, async s =>
        {
            var spread = (await s.Call("pinch", "{\"x\":300,\"y\":200,\"startDistance\":100,\"endDistance\":200}")).Json;
            Assert.Equal(1.0, spread.GetProperty("zoomBefore").GetDouble());
            Assert.Equal(2.0, spread.GetProperty("zoomAfter").GetDouble(), 2);
            Assert.Equal(2.0, host.MainWindow.Zoom, 2);

            // The page lays out in fewer CSS pixels of the same window.
            var z = (await s.Call("zoom", "{}")).Json;
            Assert.Equal(400, z.GetProperty("viewport").GetProperty("width").GetDouble(), 1);

            var close = (await s.Call("pinch", "{\"x\":300,\"y\":200,\"startDistance\":200,\"endDistance\":100}")).Json;
            Assert.Equal(1.0, close.GetProperty("zoomAfter").GetDouble(), 2);

            // The zoom stays inside the same bounds as the shortcuts.
            await s.Call("pinch", "{\"x\":300,\"y\":200,\"startDistance\":20,\"endDistance\":600}");
            Assert.Equal(5.0, host.MainWindow.Zoom, 3);
            return 0;
        });
    }

    [Fact]
    public void AWindowThatKeepsItsOwnZoomIsNotPinched()
    {
        using var host = Start(shortcuts: false);
        HarnessTests.Drive(host, null, async s =>
        {
            await s.Call("pinch", "{\"x\":300,\"y\":200,\"startDistance\":100,\"endDistance\":200}");
            Assert.Equal(1.0, host.MainWindow.Zoom);
            return 0;
        });
    }

    [Fact]
    public void OneFingerNeverZoomsAndAScrollThatGainsAFingerDoesNotStartAPinch()
    {
        var t = new PinchTracker();
        t.Down(1, 100, 100);
        Assert.Null(t.Move(1, 120, 100));

        // A second finger begins the pair; the ratio is relative to where it landed.
        t.Down(2, 220, 100);
        Assert.True(t.Active);
        Assert.Equal(1.0, t.Move(2, 220, 100));
        Assert.Equal(2.0, t.Move(2, 320, 100));
        Assert.Equal(0.5, t.Move(2, 170, 100));

        // Lifting one finger ends it; the one left and a new one cannot start another until every finger is up.
        t.Up(2);
        Assert.False(t.Active);
        t.Down(3, 400, 100);
        Assert.False(t.Active);
        Assert.Null(t.Move(3, 500, 100));
        t.Up(1);
        t.Up(3);
        t.Down(4, 0, 0);
        t.Down(5, 100, 0);
        Assert.True(t.Active);
    }

    [Fact]
    public void ATouchpadPinchZoomsFromTheZoomItBeganAndACancelledOneGivesItBack()
    {
        using var host = Start();
        HarnessTests.Drive(host, null, async s =>
        {
            var res = await s.Call("touchpad", "{\"x\":300,\"y\":200,\"gesture\":\"pinch\",\"scale\":2}");
            Assert.False(res.IsError, res.Json.ToString());
            Assert.True(res.Json.TryGetProperty("zoomBefore", out _), res.Json.ToString());
            var spread = res.Json;
            Assert.Equal(1.0, spread.GetProperty("zoomBefore").GetDouble());
            Assert.Equal(2.0, spread.GetProperty("zoomAfter").GetDouble(), 2);

            // The next pinch starts from 200%: closing to half goes back to 100%.
            var close = (await s.Call("touchpad", "{\"x\":300,\"y\":200,\"scale\":0.5}")).Json;
            Assert.Equal(1.0, close.GetProperty("zoomAfter").GetDouble(), 2);

            // The same bounds as the shortcuts.
            await s.Call("touchpad", "{\"x\":300,\"y\":200,\"scale\":50}");
            Assert.Equal(5.0, host.MainWindow.Zoom, 3);
            await s.Call("touchpad", "{\"x\":300,\"y\":200,\"scale\":0.01}");
            Assert.Equal(0.25, host.MainWindow.Zoom, 3);

            host.MainWindow.ResetZoom();
            var cancelled = (await s.Call("touchpad", "{\"x\":300,\"y\":200,\"scale\":3,\"cancel\":true}")).Json;
            Assert.Equal(1.0, cancelled.GetProperty("zoomAfter").GetDouble(), 3);
            return 0;
        });
    }

    [Fact]
    public void SmartMagnifyZoomsInAndTheNextOneGoesBack()
    {
        using var host = Start();
        HarnessTests.Drive(host, null, async s =>
        {
            host.MainWindow.Zoom = 1.25;
            var first = (await s.Call("touchpad", "{\"x\":300,\"y\":200,\"gesture\":\"smartMagnify\"}")).Json;
            Assert.Equal(2.5, first.GetProperty("zoomAfter").GetDouble(), 3);
            var second = (await s.Call("touchpad", "{\"x\":300,\"y\":200,\"gesture\":\"smartMagnify\"}")).Json;
            Assert.Equal(1.25, second.GetProperty("zoomAfter").GetDouble(), 3);
            return 0;
        });
    }

    [Fact]
    public void AWindowThatKeepsItsOwnZoomIgnoresTouchpadGestures()
    {
        using var host = Start(shortcuts: false);
        HarnessTests.Drive(host, null, async s =>
        {
            await s.Call("touchpad", "{\"x\":300,\"y\":200,\"scale\":2}");
            await s.Call("touchpad", "{\"x\":300,\"y\":200,\"gesture\":\"smartMagnify\"}");
            Assert.Equal(1.0, host.MainWindow.Zoom);
            return 0;
        });
    }

    [Fact]
    public void TheTrackerPassesATouchpadPinchThroughAndIgnoresNonsense()
    {
        var t = new PinchTracker();
        Assert.Null(t.GestureUpdate(2));
        t.GestureBegin();
        Assert.True(t.Active);
        Assert.Equal(1.5, t.GestureUpdate(1.5));
        Assert.Null(t.GestureUpdate(double.NaN));
        Assert.Null(t.GestureUpdate(-1));
        t.GestureEnd();
        Assert.False(t.Active);
    }

    [Fact]
    public void FingersTooCloseToMeasureDoNotPinch()
    {
        var t = new PinchTracker();
        t.Down(1, 100, 100);
        t.Down(2, 102, 100);
        Assert.False(t.Active);
        Assert.Null(t.Move(2, 300, 100));
    }
}
#endif
