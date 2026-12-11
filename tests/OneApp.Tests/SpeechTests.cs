using OnePlatform;

namespace OneApp.Tests;

/// <summary>
/// <see cref="SpeechSynthesis"/> against a stand-in Speech Dispatcher: the events a page sees, in the Web Speech API's order and spelling.
/// The address is a process-wide environment variable, so these run one at a time.
/// </summary>
[Collection("Harness listeners")]
public sealed class SpeechTests
{
    private static AppHost NewHost() =>
        AppHost.Create(new AppOptions("<p>hi</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 300, Height = 200 });

    private static void RunUntil(AppHost host, Func<bool> done)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!done() && clock.ElapsedMilliseconds < 5000)
        {
            host.Step(5);
        }

        Assert.True(done(), "the condition never held");
    }

    private static T WithDaemon<T>(FakeSpeechd daemon, Func<T> body)
    {
        var old = Environment.GetEnvironmentVariable("SPEECHD_ADDRESS");
        Environment.SetEnvironmentVariable("SPEECHD_ADDRESS", daemon.Address);
        try
        {
            return body();
        }
        finally
        {
            Environment.SetEnvironmentVariable("SPEECHD_ADDRESS", old);
        }
    }

    [Fact]
    public void AnUtteranceStartsMarksEachWordAndEndsInOrder()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "the stand-in speaks Speech Dispatcher's protocol");
        using var daemon = new FakeSpeechd();
        WithDaemon(daemon, () =>
        {
            using var host = NewHost();
            var speech = host.SpeechSynthesis;
            Assert.Equal(["en-GB", "de"], speech.GetVoices().Select(v => v.Lang));
            var seen = new List<string>();
            var words = new List<(int, int)>();
            var u = new SpeechSynthesisUtterance("Hello brave world") { Lang = "en-GB" };
            u.Start += e => seen.Add(e.Type);
            u.Boundary += e =>
            {
                seen.Add(e.Type + ":" + e.Name);
                words.Add((e.CharIndex, e.CharLength));
            };
            u.End += e => seen.Add(e.Type);
            u.Error += e => seen.Add("error " + e.Error);
            speech.Speak(u);
            RunUntil(host, () => seen.Contains("end"));
            Assert.Equal(["start", "boundary:word", "boundary:word", "boundary:word", "end"], seen);
            Assert.Equal([(0, 5), (6, 5), (12, 5)], words);
            Assert.False(speech.Speaking);
            Assert.False(speech.Pending);
            return 0;
        });
    }

    [Fact]
    public void CancelMidUtteranceEndsItAndTheQueuedOneWithTheCanceledError()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "the stand-in speaks Speech Dispatcher's protocol");
        using var daemon = new FakeSpeechd { Hold = true };
        WithDaemon(daemon, () =>
        {
            using var host = NewHost();
            var speech = host.SpeechSynthesis;
            var seen = new List<string>();
            SpeechSynthesisUtterance Make(string text, string tag)
            {
                var u = new SpeechSynthesisUtterance(text);
                u.Start += _ => seen.Add(tag + " start");
                u.End += _ => seen.Add(tag + " end");
                u.Error += e => seen.Add(tag + " error " + SpeechSynthesisCodes.Name(e.Error!.Value));
                return u;
            }

            speech.Speak(Make("first one", "a"));
            speech.Speak(Make("second one", "b"));
            RunUntil(host, () => seen.Contains("a start"));
            Assert.True(speech.Speaking);
            speech.Cancel();
            RunUntil(host, () => seen.Contains("a error canceled") && seen.Contains("b error canceled"));
            Assert.DoesNotContain(seen, s => s.EndsWith(" end", StringComparison.Ordinal));
            Assert.False(speech.Speaking);
            Assert.False(speech.Pending);
            return 0;
        });
    }

    [Fact]
    public void WithoutAServiceAnUtteranceEndsWithSynthesisUnavailable()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "the address of the daemon is read on Linux");
        var old = Environment.GetEnvironmentVariable("SPEECHD_ADDRESS");
        Environment.SetEnvironmentVariable("SPEECHD_ADDRESS", "unix_socket:" + Path.Combine(Path.GetTempPath(), "no-such-speechd-" + Guid.NewGuid().ToString("N")));
        try
        {
            using var host = NewHost();
            var speech = host.SpeechSynthesis;
            Assert.Empty(speech.GetVoices());
            Assert.False(speech.IsAvailable);
            Assert.NotNull(speech.UnavailableReason);
            string? code = null;
            var u = new SpeechSynthesisUtterance("anyone there");
            u.Error += e => code = SpeechSynthesisCodes.Name(e.Error!.Value);
            speech.Speak(u);
            Assert.Null(code); // events never run inside the call that caused them
            RunUntil(host, () => code is not null);
            Assert.Equal("synthesis-unavailable", code);
        }
        finally
        {
            Environment.SetEnvironmentVariable("SPEECHD_ADDRESS", old);
        }
    }

    [Fact]
    public void SettingsAreClampedAsTheSpecificationSays()
    {
        var u = new SpeechSynthesisUtterance("x") { Rate = 50, Pitch = -3, Volume = 2 };
        Assert.Equal(10, u.Rate);
        Assert.Equal(0, u.Pitch);
        Assert.Equal(1, u.Volume);
        u.Rate = double.NaN;
        Assert.Equal(1, u.Rate);
        Assert.Equal("audio-busy", SpeechSynthesisCodes.Name(SpeechSynthesisErrorCode.AudioBusy));
    }

    [Fact]
    public void AnEmptyUtteranceStartsAndEndsAtOnce()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "the stand-in speaks Speech Dispatcher's protocol");
        using var daemon = new FakeSpeechd();
        WithDaemon(daemon, () =>
        {
            using var host = NewHost();
            var seen = new List<string>();
            var u = new SpeechSynthesisUtterance("");
            u.Start += e => seen.Add(e.Type);
            u.End += e => seen.Add(e.Type);
            host.SpeechSynthesis.Speak(u);
            RunUntil(host, () => seen.Count == 2);
            Assert.Equal(["start", "end"], seen);
            return 0;
        });
    }
}
