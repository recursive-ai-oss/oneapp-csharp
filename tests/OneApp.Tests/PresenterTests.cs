using OnePlatform;

namespace OneApp.Tests;

/// <summary>Which presenter a window gets, and how it says why it is not the GPU.</summary>
public sealed class PresenterTests
{
    [Theory]
    [InlineData(true, null, null)]
    [InlineData(true, "", null)]
    [InlineData(true, "gpu", null)]
    [InlineData(false, null, PresenterReason.Requested)]
    [InlineData(true, "cpu", PresenterReason.Environment)]
    [InlineData(true, " CPU ", PresenterReason.Environment)]
    [InlineData(false, "cpu", PresenterReason.Environment)]
    public void TheCpuIsForcedByTheOptionOrTheEnvironment(bool useGpu, string? environment, PresenterReason? expected) =>
        Assert.Equal(expected, PresenterStatus.ForcedReason(useGpu, environment));

    [Fact]
    public void AGpuDeviceMeansTheGpuUnlessThisWindowFailed()
    {
        Assert.Equal(new PresenterStatus(PresenterKind.Gpu, PresenterReason.None), PresenterStatus.For(true, PresenterReason.None, null, false, null));

        var failed = new PresenterStatus(PresenterKind.Cpu, PresenterReason.GpuFailed, "device lost");
        Assert.Equal(failed, PresenterStatus.For(true, PresenterReason.None, null, true, failed));
    }

    [Fact]
    public void WithoutADeviceTheKindFollowsWhatTheWindowCanShow()
    {
        Assert.Equal(new PresenterStatus(PresenterKind.Cpu, PresenterReason.Requested), PresenterStatus.For(false, PresenterReason.Requested, null, true, null));
        Assert.Equal(new PresenterStatus(PresenterKind.None, PresenterReason.Environment), PresenterStatus.For(false, PresenterReason.Environment, null, false, null));

        // No stated reason but no device: the device could not be made.
        Assert.Equal(PresenterReason.NoGpuDevice, PresenterStatus.For(false, PresenterReason.None, null, true, null).Reason);
        Assert.Equal("no driver", PresenterStatus.For(false, PresenterReason.NoGpuDevice, "no driver", true, null).Detail);
    }

    [Fact]
    public void AHeadlessHostReportsWhyItHasNoGpu()
    {
        using var host = AppHost.Create(new AppOptions("<p>x</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false });
        Assert.Equal(new PresenterStatus(PresenterKind.None, PresenterReason.Requested), host.Presenter);
        Assert.Equal(host.Presenter, host.MainWindow.Presenter);
    }

    [Fact]
    public void TheTypedErrorCarriesTheStatus()
    {
        var status = new PresenterStatus(PresenterKind.None, PresenterReason.GpuFailed, "x");
        var ex = new PresenterUnavailableException(status, "expected a presenter");
        Assert.Equal(status, ex.Status);
        Assert.IsAssignableFrom<InvalidOperationException>(ex);
    }

    // X11 shows CPU pixels with PutImage, so the CPU presenter works there and nothing is refused. Needs an X display the run owns.
    [Fact]
    public void AnX11WindowOnTheCpuPresenterDrawsInsteadOfRefusing()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("ONEAPP_REAL_WINDOW") == "1" && OperatingSystem.IsLinux(), "set ONEAPP_REAL_WINDOW=1 on a display the run owns to open a real window");
        using var host = AppHost.Create(new AppOptions("<p>cpu</p>")
        {
            Width = 320,
            Height = 200,
            Backend = PlatformBackendKind.X11,
            UseGpu = false,
            Accessibility = AccessibilityMode.Off,
        });
        var window = host.MainWindow;
        Assert.True(window.Window.CanPresentPixels);
        Assert.Equal(PresenterKind.Cpu, window.Presenter.Kind);
        for (var i = 0; i < 100 && window.PresentedFrames < 1; i++)
        {
            host.Step(20);
        }

        Assert.True(window.PresentedFrames >= 1, "the window drew nothing");
    }
}
