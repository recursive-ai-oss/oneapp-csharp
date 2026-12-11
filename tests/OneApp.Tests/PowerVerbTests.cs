#if ONEAPP_HARNESS
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The harness's power verb: events injected as the system would send them, and what the app's handler saw.</summary>
[Collection("Harness listeners")]
public sealed class PowerVerbTests
{
    [Fact]
    public void ThePowerVerbInjectsEventsAndReportsWhatTheAppSaw()
    {
        using var host = AppHost.Create(new AppOptions("<p>hi</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 300, Height = 200, Harness = "unix:auto" });
        HarnessTests.Drive(host, null, async s =>
        {
            Assert.Empty((await s.Call("power", "{}")).Json.GetProperty("events").EnumerateArray());
            var locked = (await s.Call("power", """{"simulate":"screen_locked"}""")).Json;
            Assert.Equal("ScreenLocked", locked.GetProperty("events")[0].GetProperty("kind").GetString());
            var battery = (await s.Call("power", """{"simulate":"power_source_changed","source":"battery"}""")).Json;
            Assert.Equal("battery", battery.GetProperty("source").GetString());
            Assert.Equal(2, battery.GetProperty("events").GetArrayLength());
            Assert.Equal(60, (await s.Call("power", """{"idleThresholdSeconds":60}""")).Json.GetProperty("idleThresholdSeconds").GetDouble());
            return 0;
        });
    }
}
#endif
