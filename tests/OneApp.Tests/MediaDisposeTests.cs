using OneRender.Interaction;

namespace OneApp.Tests;

/// <summary>A media player disposed while one of its threads is about to wait ends that thread without an exception, which would end the process.</summary>
public sealed class MediaDisposeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oneapp-media-dispose-" + Guid.NewGuid().ToString("N")[..8]);

    public MediaDisposeTests()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllBytes(Path.Combine(_dir, "tone.mp3"), [.. Enumerable.Repeat(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestMedia", "plain.mp3")), 60).SelectMany(b => b)]);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "TestMedia", "clip.mp4"), Path.Combine(_dir, "clip.mp4"));
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData("audio", "tone.mp3", "oneapp-audio-decode")]
    [InlineData("audio", "tone.mp3", "oneapp-audio-clock")]
    [InlineData("video", "clip.mp4", "oneapp-video-decode")]
    public void DisposingWhileAThreadIsAboutToWaitEndsItQuietly(string tag, string file, string threadName)
    {
        using var host = AppHost.Create(new AppOptions($"<html><body><{tag} id=m src='{file}'></{tag}></body></html>")
        {
            Backend = OnePlatform.PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 360,
            Height = 240,
            BaseUrl = new Uri(_dir + Path.DirectorySeparatorChar).AbsoluteUri,
        });
        host.Step(0);
        var page = host.Page!;
        var media = page.GetMedia(page.NodeOf(page.MutableDocument!.GetElementById("m")))!;
        Until(host, () => media.ReadyState >= MediaReadyState.EnoughData || media.Error != MediaErrorCode.None, "the file to load");
        Assert.SkipWhen(tag == "video" && media.Error == MediaErrorCode.SrcNotSupported, "no H.264 decoder on this machine: " + media.ErrorMessage);
        Assert.True(media.Error == MediaErrorCode.None, media.Error + ": " + media.ErrorMessage);
        var player = host.Media.Players.Single();
        player.SilentClockOnly = true;

        // The named thread stops just before its next wait and stays there until the player is gone. Not disposed: the thread may still be leaving them.
        var reached = new ManualResetEventSlim();
        var disposed = new ManualResetEventSlim();
        Thread? thread = null;
        player.BeforeWait = () =>
        {
            if (Thread.CurrentThread.Name == threadName)
            {
                thread = Thread.CurrentThread;
                reached.Set();
                disposed.Wait(TimeSpan.FromSeconds(30));
            }
        };

        // Playing and pausing starts the silent clock and leaves it waiting; the seek wakes the decoders, which run to their next wait.
        media.Play();
        Until(host, () => !media.Paused, "playback to start");
        media.Pause();
        media.CurrentTime = 0.1;
        Until(host, () => reached.IsSet, threadName + " to reach its wait");

        player.Dispose();
        disposed.Set();
        Assert.True(thread!.Join(TimeSpan.FromSeconds(10)), threadName + " did not end");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ClosingAWindowOrTheAppEndsItsPlayers(bool closeTheWindow)
    {
        var host = Playing(out var player);
        using (host)
        {
            if (closeTheWindow)
            {
                host.MainWindow.Close();
                Assert.Empty(host.Media.Players);
            }
        }

        Assert.Empty(host.Media.Players);
        Assert.False(player.HoldsDevice);
    }

    [Fact]
    public void ADecoderThatNeverReturnsDoesNotHoldUpClosing()
    {
        var host = Playing(out var player);

        // What a read stuck in the system's decoder looks like from outside: the reader's lock is never free again.
        var reader = typeof(OneApp.Media.AudioPlayer).GetField("_reader", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(player)!;
        var taken = new ManualResetEventSlim();
        var done = new ManualResetEventSlim();
        var stuck = new Thread(() =>
        {
            lock (reader)
            {
                taken.Set();
                done.Wait(TimeSpan.FromSeconds(30));
            }
        })
        { IsBackground = true };
        stuck.Start();
        Assert.True(taken.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        var clock = System.Diagnostics.Stopwatch.StartNew();
        host.Dispose();
        done.Set();
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), $"closing took {clock.Elapsed.TotalSeconds:F1} s");
        stuck.Join();
    }

    [Fact]
    public void APlayThatArrivesAsTheSilentClockGoesToSleepIsNotLost()
    {
        using var host = Playing(out var player);
        var media = host.Page!.GetMedia(host.Page.NodeOf(host.Page.MutableDocument!.GetElementById("m")))!;
        var asleep = new ManualResetEventSlim();
        var played = new ManualResetEventSlim();
        player.BeforeClockSleep = () =>
        {
            player.BeforeClockSleep = null;
            asleep.Set();
            played.Wait(TimeSpan.FromSeconds(30));
        };

        media.Pause();
        Until(host, () => asleep.IsSet, "the clock to find nothing playing");
        var held = media.CurrentTime;
        media.Play();
        played.Set();
        Until(host, () => media.CurrentTime > held + 0.1, "playback after the pause");
    }

    // An app playing a sound on the silent clock.
    private AppHost Playing(out OneApp.Media.AudioPlayer player)
    {
        var host = AppHost.Create(new AppOptions("<html><body><audio id=m src='tone.mp3'></audio></body></html>")
        {
            Backend = OnePlatform.PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 360,
            Height = 240,
            BaseUrl = new Uri(_dir + Path.DirectorySeparatorChar).AbsoluteUri,
        });
        host.Step(0);
        var page = host.Page!;
        var media = page.GetMedia(page.NodeOf(page.MutableDocument!.GetElementById("m")))!;
        Until(host, () => media.ReadyState >= MediaReadyState.EnoughData, "the file to load");
        var only = host.Media.Players.Single();
        only.SilentClockOnly = true;
        media.Play();
        Until(host, () => media.CurrentTime > 0.05, "playback");
        player = only;
        return host;
    }

    [Fact]
    public void AFileCutOffInsideAFramePlaysWhatIsThereAndEnds()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "FLAC is decoded by the managed decoder on Linux only");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "TestMedia", "cut.flac"), Path.Combine(_dir, "cut.flac"), overwrite: true);
        using var host = AppHost.Create(new AppOptions("<html><body><audio id=m src='cut.flac'></audio></body></html>")
        {
            Backend = OnePlatform.PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 360,
            Height = 240,
            BaseUrl = new Uri(_dir + Path.DirectorySeparatorChar).AbsoluteUri,
        });
        host.Step(0);
        var page = host.Page!;
        var media = page.GetMedia(page.NodeOf(page.MutableDocument!.GetElementById("m")))!;
        Until(host, () => media.ReadyState >= MediaReadyState.EnoughData || media.Error != MediaErrorCode.None, "the file to load");
        Assert.True(media.Error == MediaErrorCode.None, media.Error + ": " + media.ErrorMessage);
        host.Media.Players.Single().SilentClockOnly = true;

        media.Play();
        Until(host, () => media.Ended || media.Error != MediaErrorCode.None, "playback to end");
        Assert.True(media.Ended, media.Error + ": " + media.ErrorMessage);
        Assert.Equal(MediaErrorCode.None, media.Error);
    }

    [Theory]
    [InlineData(4000, 1)]
    [InlineData(4000, 2)]
    [InlineData(8000, 1)]
    [InlineData(8000, 2)]
    public void SoundAtALowSamplingRatePlaysToTheEnd(int rate, int channels)
    {
        var frames = rate / 4;
        using (var wav = new BinaryWriter(File.Create(Path.Combine(_dir, "low.wav"))))
        {
            var bytes = frames * channels * 2;
            wav.Write("RIFF"u8);
            wav.Write(36 + bytes);
            wav.Write("WAVEfmt "u8);
            wav.Write(16);
            wav.Write((short)1); // integer PCM
            wav.Write((short)channels);
            wav.Write(rate);
            wav.Write(rate * channels * 2);
            wav.Write((short)(channels * 2));
            wav.Write((short)16);
            wav.Write("data"u8);
            wav.Write(bytes);
            wav.Write(new byte[bytes]);
        }

        using var host = AppHost.Create(new AppOptions("<html><body><audio id=m src='low.wav'></audio></body></html>")
        {
            Backend = OnePlatform.PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 360,
            Height = 240,
            BaseUrl = new Uri(_dir + Path.DirectorySeparatorChar).AbsoluteUri,
        });
        host.Step(0);
        var page = host.Page!;
        var media = page.GetMedia(page.NodeOf(page.MutableDocument!.GetElementById("m")))!;
        Until(host, () => media.ReadyState >= MediaReadyState.EnoughData || media.Error != MediaErrorCode.None, "the file to load");
        Assert.True(media.Error == MediaErrorCode.None, media.Error + ": " + media.ErrorMessage);
        var player = host.Media.Players.Single();
        player.SilentClockOnly = true;

        media.Play();
        Until(host, () => media.Ended || media.Error != MediaErrorCode.None, "playback to end");
        Assert.True(media.Ended, media.Error + ": " + media.ErrorMessage);
        Assert.Equal(frames, player.PlayedFrames);
    }

    private static void Until(AppHost host, Func<bool> done, string what)
    {
        var until = DateTime.UtcNow.AddSeconds(15);
        while (!done() && DateTime.UtcNow < until)
        {
            host.Step(20);
        }

        if (!done())
        {
            Assert.Fail("timed out waiting for " + what + ": " + MediaPlaybackTests.Stall(host));
        }
    }
}
