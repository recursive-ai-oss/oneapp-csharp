#if ONEAPP_HARNESS
using OnePlatform;

namespace OneApp.Tests;

/// <summary>A finger on an element whose <c>touch-action</c> forbids panning and zooming stays the page's until it lifts.</summary>
[Collection("Harness listeners")]
public sealed class TouchActionTests
{
    [Theory]
    [InlineData("swipe", """{"selector":"#pad","dx":100,"dy":0}""")]
    [InlineData("pinch", """{"selector":"#pad","startDistance":50,"endDistance":150}""")]
    public void ADragOrPinchIsNotCanceledAndDoesNotClick(string verb, string arguments)
    {
        var pad = new TouchPad();
        using var host = AppHost.Create(new AppOptions(pad) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, Harness = "unix:auto" });
        host.Step(0);
        HarnessTests.Drive(host, null, async s =>
        {
            Assert.False((await s.Call(verb, arguments)).IsError);
            return 0;
        });
        var seen = pad.Log.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains("touchmove", seen);
        Assert.Equal("touchend", seen[^1]);
        Assert.DoesNotContain("touchcancel", seen);
        Assert.DoesNotContain("click", seen);
    }

    [Fact]
    public void AFingerThatDragsAndComesBackDoesNotClick()
    {
        var pad = new TouchPad();
        using var host = AppHost.Create(new AppOptions(pad) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
        host.Step(0);
        var (finger, window) = (host.Platform.Injector, host.MainWindow.Window.Id);
        finger.TouchDown(window, 1, 50, 50);
        host.Step(0);
        foreach (var x in (float[])[150, 50])
        {
            finger.TouchMove(window, 1, x, 50);
            host.Step(0);
        }

        finger.TouchUp(window, 1, 50, 50);
        host.Step(0);
        var seen = pad.Log.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("touchend", seen[^1]);
        Assert.DoesNotContain("click", seen);
    }
}
#endif
