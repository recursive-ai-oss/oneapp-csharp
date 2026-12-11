using OnePlatform;
using Xunit;

namespace OneApp.Tests;

/// <summary>Power and presence events reaching the app, driven by the headless backend's simulation.</summary>
public sealed class PowerTests
{
    private static AppHost Open() => AppHost.Create(new AppOptions("<body>power</body>") { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 200, Height = 100 });

    [Fact]
    public void SleepLockIdleAndSourceChangesAreRaisedOnceEachInOrder()
    {
        using var host = Open();
        var seen = new List<PowerChange>();
        host.PowerChanged += seen.Add;
        host.Step(0);
        var power = host.Platform.Power;
        power.SetIdleThreshold(TimeSpan.FromSeconds(30));
        power.Simulate(PowerEventKind.Suspending);
        power.Simulate(PowerEventKind.Resumed);
        power.Simulate(PowerEventKind.ScreenLocked);
        power.Simulate(PowerEventKind.ScreenLocked); // a repeat is not a change
        power.Simulate(PowerEventKind.UserIdle);
        power.Simulate(PowerEventKind.PowerSourceChanged, PowerSource.Battery);
        host.Step(0);
        Assert.Equal(
            [PowerEventKind.Suspending, PowerEventKind.Resumed, PowerEventKind.ScreenLocked, PowerEventKind.UserIdle, PowerEventKind.PowerSourceChanged],
            seen.Select(c => c.Kind).ToArray());
        Assert.Equal(PowerSource.Battery, seen[^1].Source);
        Assert.True((host.PowerCapabilities & PowerCapabilities.SuspendResume) != 0);
    }

    [Fact]
    public void AHoldIsTakenAndReleasedThroughTheHost()
    {
        using var host = Open();
        var caps = host.PowerCapabilities;
        if ((caps & PowerCapabilities.PreventSleep) == 0)
        {
            Assert.Throws<OnePlatform.Shell.ShellUnavailableException>(() => host.PreventSleep(PowerInhibit.Sleep, "Recording"));
            return;
        }

        var hold = host.PreventSleep(PowerInhibit.Sleep, "Recording");
        hold.Dispose();
        hold.Dispose();
    }
}
