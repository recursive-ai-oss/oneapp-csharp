using OnePlatform;

namespace OneApp.Tests;

/// <summary>
/// A <see cref="AppWindow.BeforeFrame"/> handler may close its window or dispose the host: the frame it was called for ends there. A posted action may
/// dispose the host too: the loop's turn ends there.
/// </summary>
public sealed class BeforeFrameCloseTests
{
    // A sign-in form, so that a frame also has something to tell the system's autofill about.
    private const string Page = "<form><input id=u autocomplete=username autofocus><input id=p type=password autocomplete=current-password></form>";

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ClosingFromTheFrameHookEndsTheFrame(bool disposeTheHost, bool twoWindows)
    {
        var host = AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 300, Height = 200 });
        Run(host, disposeTheHost, twoWindows);
    }

    // The presenters only draw into a real window: the CPU one with the rasterizer, the GPU one into a swapchain.
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void ClosingFromTheFrameHookEndsTheFrameOfARealWindow(bool gpu, bool disposeTheHost, bool twoWindows)
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("ONEAPP_REAL_WINDOW") == "1" && OperatingSystem.IsLinux(), "set ONEAPP_REAL_WINDOW=1 on a display the run owns to open a real window");
        var host = AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.X11, UseGpu = gpu, Width = 300, Height = 200, Accessibility = AccessibilityMode.Off });
        var kind = gpu ? PresenterKind.Gpu : PresenterKind.Cpu;
        if (host.Presenter.Kind != kind)
        {
            var why = host.Presenter.ToString();
            host.Dispose();
            Assert.Skip("no " + kind + " presenter here: " + why);
        }

        Run(host, disposeTheHost, twoWindows);
    }

    [Fact]
    public void NothingPostedBeforeRunsAfterAPostedActionDisposesTheHost()
    {
        using var host = AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 300, Height = 200 });
        host.Step(0);
        var ran = "";
        host.Post(() => ran += "a");
        host.Post(() =>
        {
            ran += "b";
            host.Dispose();
        });
        host.Post(() => ran += "c");

        Assert.False(host.Step(10));
        Assert.Equal("ab", ran);
        Assert.False(host.Step(0));
    }

    private static void Run(AppHost host, bool disposeTheHost, bool twoWindows)
    {
        using (host)
        {
            var window = host.MainWindow;
            var other = twoWindows ? host.OpenWindow(new AppWindowOptions(Page)) : null;
            var others = 0;
            if (other is not null)
            {
                other.BeforeFrame += () => others++;
            }

            for (var i = 0; i < 5; i++)
            {
                host.Step(10);
            }

            var calls = 0;
            window.BeforeFrame += () =>
            {
                calls++;
                if (disposeTheHost)
                {
                    host.Dispose();
                }
                else
                {
                    window.Close();
                }
            };
            window.Invalidate();
            var presented = window.PresentedFrames;
            for (var i = 0; i < 5 && !host.IsClosed; i++)
            {
                host.Step(10);
            }

            Assert.Equal(1, calls);
            Assert.True(window.IsClosed);
            Assert.Equal(presented, window.PresentedFrames);

            // The other window goes on drawing after its neighbour closed.
            if (other is not null && !disposeTheHost)
            {
                var before = others;
                other.Invalidate();
                for (var i = 0; i < 5; i++)
                {
                    host.Step(10);
                }

                Assert.True(others > before);
            }
        }
    }
}
