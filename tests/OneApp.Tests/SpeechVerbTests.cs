#if ONEAPP_HARNESS
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The harness's speech verb: voices and the events of an utterance, read back as a client sees them.</summary>
[Collection("Harness listeners")]
public sealed class SpeechVerbTests
{
    [Fact]
    public void TheSpeechVerbSpeaksAndListsTheEventsInOrder()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "the stand-in speaks Speech Dispatcher's protocol");
        using var daemon = new FakeSpeechd();
        var old = Environment.GetEnvironmentVariable("SPEECHD_ADDRESS");
        Environment.SetEnvironmentVariable("SPEECHD_ADDRESS", daemon.Address);
        try
        {
            using var host = AppHost.Create(new AppOptions("<p>hi</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 300, Height = 200, Harness = "unix:auto" });
            HarnessTests.Drive(host, null, async s =>
            {
                var r = (await s.Call("speech", """{"speak":"one two","silent":true,"waitMs":3000,"voiceLimit":5}""")).Json;
                Assert.True(r.GetProperty("available").GetBoolean());
                Assert.Equal(2, r.GetProperty("voiceCount").GetInt32());
                var types = r.GetProperty("trace").EnumerateArray().Select(e => e.GetProperty("type").GetString()).ToArray();
                Assert.Equal(["start", "boundary", "boundary", "end"], types);
                return 0;
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable("SPEECHD_ADDRESS", old);
        }
    }
}
#endif
