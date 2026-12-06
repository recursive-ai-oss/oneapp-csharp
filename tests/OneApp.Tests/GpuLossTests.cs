#if ONEAPP_HARNESS
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The <c>gpu_simulate_loss</c> verb: a window on the CPU presenter has no device to lose, and a GPU window falls back to the CPU presenter and keeps drawing.</summary>
[Collection("Harness listeners")]
public sealed class GpuLossTests : IDisposable
{
    private const string Page = "<body style='margin:0'><style>#go{display:block;width:320px;height:200px;border:0;background:#eee}#go:focus{background:#0a0}</style><button id=go>Go</button></body>";
    private readonly string _dir = Path.Combine(OneApp.Harness.HarnessDirectory.Resolve(), "g" + Guid.NewGuid().ToString("N")[..8]);

    public GpuLossTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private AppHost Start(PlatformBackendKind backend, bool useGpu) =>
        AppHost.Create(new AppOptions(Page) { Backend = backend, UseGpu = useGpu, Width = 320, Height = 200, Harness = "unix:" + Path.Combine(_dir, "app.sock") });

    private static void Save(CapturedFrame frame, string name)
    {
        if (Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            frame.SavePng(Path.Combine(dir, name));
        }
    }

    [Fact]
    public void AWindowOnTheCpuPresenterSaysThereIsNoDeviceToLose()
    {
        using var host = Start(PlatformBackendKind.Headless, useGpu: false);
        HarnessTests.Drive(host, null, async s =>
        {
            var lost = await s.Call("gpu_simulate_loss");
            Assert.True(lost.IsError);
            var text = lost.Json.ToString();
            Assert.Contains("unavailable", text);
            Assert.Contains("no GPU device to lose", text);
            Assert.Contains("Requested", text);
            return 0;
        });
        Assert.Null(host.MainWindow.GpuDevice);
    }

    [Fact]
    public void AGpuWindowFallsBackToTheCpuPresenterAndKeepsDrawing()
    {
        using var host = Start(PlatformBackendKind.Auto, useGpu: true);
        host.Step(0);
        var window = host.MainWindow;
        Assert.SkipWhen(window.Presenter.Kind != PresenterKind.Gpu || window.Window.NativeHandle.Kind == NativeWindowKind.None || !window.Window.CanPresentPixels,
            "needs a real window drawn on a GPU, on a backend that can also show CPU pixels (Wayland)");
        Assert.NotNull(window.GpuDevice);
        Save(window.CaptureWindow(), "gpu-loss-before.png");
        var frames = window.PresentedFrames;
        HarnessTests.Drive(host, null, async s =>
        {
            var lost = await s.Call("gpu_simulate_loss");
            Assert.False(lost.IsError, lost.Json.ToString());
            Assert.Equal("gpu", lost.Json.GetProperty("before").GetProperty("presenter").GetString());
            Assert.Equal("cpu", lost.Json.GetProperty("after").GetProperty("presenter").GetString());
            Assert.Equal("GpuFailed", lost.Json.GetProperty("after").GetProperty("reason").GetString());

            var click = await s.Call("focus", """{"selector":"#go"}""");
            Assert.False(click.IsError, click.Json.ToString());
            var status = (await s.Call("status")).Json;
            Assert.Equal("cpu", status.GetProperty("presenter").GetString());
            Assert.Equal("GpuFailed", status.GetProperty("presenterReason").GetString());
            return 0;
        });
        Assert.True(window.PresentedFrames > frames, "the window drew after the loss");
        Assert.Null(window.GpuDevice);
        var after = window.CaptureWindow();
        Save(after, "gpu-loss-after.png");
        // Focusing the button turned the page green: the CPU presenter drew the change.
        var i = (150 * after.Width + 200) * 4;
        Assert.True(after.Rgba[i + 1] > after.Rgba[i] + 50, "the page is green after the focus");
    }

    [Fact]
    public void AResizeOfAnotherWindowRightAfterTheLossFallsBackWithoutAnError()
    {
        using var host = Start(PlatformBackendKind.Auto, useGpu: true);
        host.Step(0);
        var first = host.MainWindow;
        Assert.SkipWhen(first.Presenter.Kind != PresenterKind.Gpu || first.Window.NativeHandle.Kind == NativeWindowKind.None || !first.Window.CanPresentPixels,
            "needs a real window drawn on a GPU, on a backend that can also show CPU pixels (Wayland)");
        var second = host.OpenWindow(new AppWindowOptions(Page) { Width = 320, Height = 200 });
        host.Step(0);
        host.Step(50);
        Assert.Equal(PresenterKind.Gpu, second.Presenter.Kind);
        HarnessTests.Drive(host, null, async s =>
        {
            var lost = await s.Call("gpu_simulate_loss");
            Assert.False(lost.IsError, lost.Json.ToString());

            // The second window has not drawn since the loss, so its swapchain still belongs to the lost device when the resize reaches it.
            var resized = await s.Call("resize", "{\"id\":" + second.Window.Id + ",\"width\":400,\"height\":260}");
            Assert.False(resized.IsError, resized.Json.ToString());
            return 0;
        });
        host.Step(50);
        Assert.Equal(PresenterKind.Cpu, second.Presenter.Kind);
        Assert.Equal(PresenterReason.GpuFailed, second.Presenter.Reason);
        Assert.Equal(400, second.Window.Width);
    }
}
#endif
