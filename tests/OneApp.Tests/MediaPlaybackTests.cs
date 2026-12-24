using OnePlatform;
using OneRender.Interaction;

namespace OneApp.Tests;

/// <summary>Audio elements play through the app: the element loads, play moves the position and raises events, seek, pause, volume and the end work, a video fails with a typed error.</summary>
public sealed class MediaPlaybackTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oneapp-media-" + Guid.NewGuid().ToString("N")[..8]);

    public MediaPlaybackTests()
    {
        Directory.CreateDirectory(_dir);
        var frames = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestMedia", "plain.mp3"));
        File.WriteAllBytes(Path.Combine(_dir, "tone.mp3"), Repeat(frames, 60));
        File.WriteAllBytes(Path.Combine(_dir, "short.mp3"), Repeat(frames, 12));
        File.WriteAllBytes(Path.Combine(_dir, "junk.mp3"), [1, 2, 3, 4, 5, 6, 7, 8]);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "TestMedia", "clip.mp4"), Path.Combine(_dir, "clip.mp4"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "TestMedia", "silent.mp4"), Path.Combine(_dir, "silent.mp4"));
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static byte[] Repeat(byte[] clip, int times)
    {
        var all = new byte[clip.Length * times];
        for (var i = 0; i < times; i++)
        {
            clip.CopyTo(all, i * clip.Length);
        }

        return all;
    }

    private AppHost Open(string body) =>
        AppHost.Create(new AppOptions($"<html><body style='margin:0'>{body}</body></html>")
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 360,
            Height = 120,
            BaseUrl = new Uri(_dir + Path.DirectorySeparatorChar).AbsoluteUri,
        });

    private static HtmlMediaElement Media(AppHost host, string id)
    {
        var page = host.Page!;
        return page.GetMedia(page.NodeOf(page.MutableDocument!.GetElementById(id)))!;
    }

    private static void Until(AppHost host, Func<bool> done, string what, int seconds = 15)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (!done() && DateTime.UtcNow < until)
        {
            host.Step(20);
        }

        if (!done())
        {
            Assert.Fail("timed out waiting for " + what + ": " + Stall(host));
        }
    }

    // What can stop the position: the players' own threads, or the thread pool, whose timer carries each report to the loop.
    internal static string Stall(AppHost host)
    {
        var pooled = new ManualResetEventSlim();
        var asked = System.Diagnostics.Stopwatch.StartNew();
        ThreadPool.QueueUserWorkItem(static e => ((ManualResetEventSlim)e!).Set(), pooled);
        var ran = pooled.Wait(TimeSpan.FromSeconds(30));
        return $"pool threads={ThreadPool.ThreadCount} pending={ThreadPool.PendingWorkItemCount} probe={(ran ? asked.ElapsedMilliseconds + "ms" : "not run in 30 s")}; " +
            string.Join(" | ", host.Media.Players.Select(p => p.Describe()));
    }

    private static void Click(AppHost host, float x, float y)
    {
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        inj.PointerMove(id, x, y);
        inj.PointerButton(id, MouseButton.Left, true);
        inj.PointerButton(id, MouseButton.Left, false);
        host.Step(0);
    }

    [Fact]
    public void AnAudioElementLoadsItsDurationAndPlaysToTheEnd()
    {
        using var host = Open("<audio id=a src='short.mp3' controls></audio>");
        host.Step(0);
        var a = Media(host, "a");
        Until(host, () => a.ReadyState >= MediaReadyState.EnoughData || a.Error != MediaErrorCode.None, "the file to load");
        Assert.True(a.Error == MediaErrorCode.None, a.Error + ": " + a.ErrorMessage);
        Assert.True(a.Duration > 0.2, "duration " + a.Duration);
        Assert.True(a.Paused);
        a.Play();
        Until(host, () => a.CurrentTime > 0.05, "the position to advance");
        Assert.False(a.Paused);
        Until(host, () => a.Ended, "the end");
        Assert.Equal(a.Duration, a.CurrentTime, 0.1);
    }

    [Fact]
    public void ClickingTheBuiltInPlayButtonPlaysAndPauses()
    {
        using var host = Open("<audio id=a src='tone.mp3' controls style='display:block;width:300px'></audio>");
        host.Step(0);
        var a = Media(host, "a");
        Until(host, () => a.ReadyState >= MediaReadyState.EnoughData, "the file to load");
        host.Step(0);
        var page = host.Page!;
        var play = page.GetMediaControls(page.NodeOf(page.MutableDocument!.GetElementById("a"))).First(c => c.Kind == MediaControlKind.PlayPause);
        Click(host, (float)(play.Bounds.X + (play.Bounds.Width / 2)), (float)(play.Bounds.Y + (play.Bounds.Height / 2)));
        Until(host, () => !a.Paused && a.CurrentTime > 0.05, "playback to start from the click");
        Click(host, (float)(play.Bounds.X + (play.Bounds.Width / 2)), (float)(play.Bounds.Y + (play.Bounds.Height / 2)));
        Assert.True(a.Paused);
        var held = a.CurrentTime;
        for (var i = 0; i < 20; i++)
        {
            host.Step(20);
        }

        Assert.Equal(held, a.CurrentTime, 0.05);
    }

    [Fact]
    public void PlayingAndPausedPseudoClassesFollowTheElementIntoItsStyle()
    {
        using var host = Open("<style>#a { display: block; width: 300px } #a:paused { width: 280px } #a:playing { width: 200px } #a:muted { width: 150px }</style><audio id=a src='tone.mp3' controls></audio>");
        host.Step(0);
        var a = Media(host, "a");
        Until(host, () => a.ReadyState >= MediaReadyState.EnoughData, "the file to load");
        Assert.Equal(280, host.BoundsOf("a")!.Value.W, 0.5);
        a.Play();
        Until(host, () => !a.Paused && a.CurrentTime > 0.05, "playback to start");
        host.Step(0);
        Assert.Equal(200, host.BoundsOf("a")!.Value.W, 0.5);
        a.Muted = true;
        host.Step(0);
        Assert.Equal(150, host.BoundsOf("a")!.Value.W, 0.5);
        a.Pause();
        a.Muted = false;
        host.Step(0);
        Assert.Equal(280, host.BoundsOf("a")!.Value.W, 0.5);
    }

    [Fact]
    public void SeekVolumeAndMuteReachThePlayer()
    {
        using var host = Open("<audio id=a src='tone.mp3'></audio>");
        host.Step(0);
        var a = Media(host, "a");
        Until(host, () => a.ReadyState >= MediaReadyState.EnoughData, "the file to load");
        var half = a.Duration / 2;
        a.CurrentTime = half;
        Until(host, () => !a.Seeking, "the seek to finish");
        Assert.Equal(half, a.CurrentTime, 0.1);
        a.Volume = 0.25;
        a.Muted = true;
        a.Play();
        Until(host, () => a.CurrentTime > half + 0.05, "playback from the new position");
        Assert.Equal(0.25, a.Volume, 3);
    }

    [Fact]
    public void ARateChangeKeepsPlayingFromWhereItWas()
    {
        using var host = Open("<audio id=a src='tone.mp3'></audio>");
        host.Step(0);
        var a = Media(host, "a");
        Until(host, () => a.ReadyState >= MediaReadyState.EnoughData, "the file to load");
        a.PlaybackRate = 2;
        a.Play();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Until(host, () => a.Ended, "the end at double speed");
        Assert.True(watch.Elapsed.TotalSeconds < (a.Duration * 0.75) + 0.3, $"{a.Duration:F2} s of audio at 2x took {watch.Elapsed.TotalSeconds:F2} s");
    }

    [Fact]
    public void AFileThatIsNoMediaAndAVideoFailWithTypedErrors()
    {
        using var host = Open("<audio id=a src='junk.mp3'></audio><audio id=b src='missing.mp3'></audio>");
        host.Step(0);
        var a = Media(host, "a");
        var b = Media(host, "b");
        Until(host, () => a.Error != MediaErrorCode.None && b.Error != MediaErrorCode.None, "both errors");
        Assert.NotEqual(MediaErrorCode.None, a.Error);
        Assert.NotEqual(MediaErrorCode.None, b.Error);
    }

    [Fact]
    public void APausedElementGivesTheSoundDeviceBackAndPlaysAgain()
    {
        using var host = Open("<audio id=a src='tone.mp3' controls></audio>");
        host.Step(0);
        var a = Media(host, "a");
        Until(host, () => a.ReadyState >= MediaReadyState.EnoughData, "the file to load");
        a.Play();
        Until(host, () => a.CurrentTime > 0.05, "playback");
        var player = host.Media.Players.Single();
        var hadDevice = player.HoldsDevice;
        var usedDevice = player.UsesDevice;
        a.Pause();
        var held = a.CurrentTime;

        // An open device keeps a service thread waking for as long as it is open, so a page left paused lets it go.
        Until(host, () => !player.HoldsDevice, "the device to be given back", seconds: 6);
        Assert.True(player.UsesDevice == usedDevice, "the player still says whether it plays through a device");
        Assert.Equal(held, a.CurrentTime, 0.05);

        a.Play();
        Until(host, () => a.CurrentTime > held + 0.1, "playback from the held position");
        Assert.Equal(hadDevice, player.HoldsDevice);
    }

    [Fact]
    public void AnIdlePausedElementCostsNothing()
    {
        using var host = Open("<audio id=a src='tone.mp3' controls></audio>");
        host.Step(0);
        var a = Media(host, "a");
        Until(host, () => a.ReadyState >= MediaReadyState.EnoughData, "the file to load");
        a.Play();
        Until(host, () => a.CurrentTime > 0.05, "playback");
        a.Pause();
        // Callbacks that were already queued when it paused (a timer tick, a decoder wake-up) still run; the claim is about the steady state after them, which
        // is a turn that sleeps its whole time.
        var settle = System.Diagnostics.Stopwatch.StartNew();
        var quiet = 0;
        while (quiet < 2 && settle.Elapsed < TimeSpan.FromSeconds(15))
        {
            var turn = System.Diagnostics.Stopwatch.StartNew();
            host.Step(100);
            quiet = turn.ElapsedMilliseconds >= 90 ? quiet + 1 : 0;
        }

        Assert.True(quiet >= 2, "the loop never went quiet after the pause");
        var before = host.PresentedFrames;

        // What an idle element must not do is wake the loop: a turn that has nothing to do sleeps in the system for the whole time it was given. The process's CPU
        // time says the same but also counts every other test running at once, which made this one fail in full runs, so the turns are counted instead: a loop
        // that spins, or a timer that keeps firing, returns at once and takes many turns to cover the same time.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var turns = 0;
        while (clock.ElapsedMilliseconds < 1500)
        {
            host.Step(1500 - (int)clock.ElapsedMilliseconds);
            turns++;
        }

        Assert.Equal(before, host.PresentedFrames);
        Assert.True(turns <= 3, $"a paused element woke the loop {turns} times in 1.5 s");
    }

    // The system may have no decoder for H.264 (a machine without Vulkan Video): the element then reports a typed error and the video tests have nothing to show.
    private static void RequireVideo(HtmlMediaElement v)
    {
        Assert.SkipWhen(v.Error == MediaErrorCode.SrcNotSupported, "no H.264 decoder on this machine: " + v.ErrorMessage);
        Assert.True(v.Error == MediaErrorCode.None, v.Error + ": " + v.ErrorMessage);
    }

    private static AudioPlayerView Player(AppHost host) => new(host.Media.Players.Single());

    private readonly record struct AudioPlayerView(OneApp.Media.AudioPlayer P)
    {
        public long Shown => P.FramesShown;
    }

    [Fact]
    public void AVideoShowsItsFirstPictureThenPlaysItsPicturesAndEnds()
    {
        using var host = Open("<video id=v src='clip.mp4' controls style='display:block;width:320px;height:180px'></video>");
        host.Step(0);
        var v = Media(host, "v");
        Until(host, () => v.ReadyState >= MediaReadyState.EnoughData || v.Error != MediaErrorCode.None, "the clip to load");
        RequireVideo(v);
        Assert.Equal(320, v.VideoWidth);
        Assert.Equal(180, v.VideoHeight);
        Until(host, () => Player(host).Shown >= 1, "the first picture");
        host.Step(0);
        SaveCapture(host, "video-first");
        var first = Player(host).Shown;
        v.Play();
        Until(host, () => v.CurrentTime > 1.0, "playback");
        // How many pictures are decoded by the first second depends on what else the machine is doing (the decoder is a thread of its own, and a picture
        // that is late is dropped for a newer one), so the test waits for the pictures to keep coming while the clock runs instead of counting them at one instant.
        Until(host, () => Player(host).Shown > first + 5 || v.Ended, "pictures to keep coming while the clip plays");
        Assert.True(Player(host).Shown > first + 5, $"pictures shown: {Player(host).Shown}, dropped {Player(host).P.FramesDropped}, time {v.CurrentTime:F2}");
        SaveCapture(host, "video-playing");
        Until(host, () => v.Ended, "the end");
        Assert.True(Player(host).Shown >= 12, "pictures shown over 3 s at 10 fps (30 in the clip; late ones are dropped on a busy machine): " + Player(host).Shown);
    }

    [Fact]
    public void ASeekWhilePausedShowsThePictureAtTheNewPosition()
    {
        using var host = Open("<video id=v src='clip.mp4' style='display:block;width:320px;height:180px'></video>");
        host.Step(0);
        var v = Media(host, "v");
        Until(host, () => v.ReadyState >= MediaReadyState.EnoughData || v.Error != MediaErrorCode.None, "the clip to load");
        RequireVideo(v);
        Until(host, () => Player(host).Shown >= 1, "the first picture");
        var before = Player(host).Shown;
        v.CurrentTime = 2.0;
        Until(host, () => Player(host).Shown > before, "the picture after the seek");
        host.Step(0);
        SaveCapture(host, "video-seek-2s");
        Assert.True(v.Paused);
    }

    [Fact]
    public void AVideoWithoutSoundIsTimedByTheClock()
    {
        using var host = Open("<video id=v src='silent.mp4' style='display:block;width:320px;height:180px'></video>");
        host.Step(0);
        var v = Media(host, "v");
        Until(host, () => v.ReadyState >= MediaReadyState.EnoughData || v.Error != MediaErrorCode.None, "the clip to load");
        RequireVideo(v);
        v.Play();
        Until(host, () => v.Ended, "the end of a picture-only clip", 10);
        Assert.Equal(3.0, v.CurrentTime, 0.3);
    }

    [Fact]
    public void AVideoGoesFullscreenWithTheWindowAndBack()
    {
        using var host = Open("<video id=v src='clip.mp4' style='display:block;width:320px;height:180px'></video>");
        host.Step(0);
        var v = Media(host, "v");
        Until(host, () => v.ReadyState >= MediaReadyState.EnoughData || v.Error != MediaErrorCode.None, "the clip to load");
        RequireVideo(v);
        Assert.True(v.SetFullscreen(true));
        Until(host, () => v.Fullscreen, "the element to report fullscreen");
        Assert.True(host.Window.IsFullscreen || host.Window.State == WindowState.Fullscreen);
        Assert.True(v.SetFullscreen(false));
        Until(host, () => !v.Fullscreen, "the element to leave fullscreen");
        Assert.False(host.Window.IsFullscreen);
    }

    [Fact]
    public void AComponentPlaysAVideoFromCSharpAndHearsItsEvents()
    {
        var stage = new MediaStage { Src = new Uri(Path.Combine(_dir, "clip.mp4")).AbsoluteUri };
        using var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 360, Height = 260 });
        host.Step(0);
        var clip = stage.Clip.Media;
        Until(host, () => clip.State.ReadyState >= 4 || clip.State.Error != OneUI.Media.MediaErrorKind.None, "the clip to load", 30);
        Assert.SkipWhen(clip.State.Error == OneUI.Media.MediaErrorKind.SrcNotSupported, "no H.264 decoder on this machine");
        Assert.Contains("metadata;", stage.Log);
        Assert.Equal(180, clip.State.VideoHeight);
        clip.Volume = 0.5;
        clip.CurrentTime = 1.0;
        clip.Play();
        Until(host, () => stage.Ticks > 0 && clip.CurrentTime > 1.3, "timeupdate events while playing");
        Assert.Contains("play;", stage.Log);
        clip.Pause();
        Assert.True(clip.Paused);
        clip.CurrentTime = 2.9;
        clip.Play();
        Until(host, () => clip.Ended, "the end");
        Assert.Contains("ended;", stage.Log);
    }

    [Fact]
    public void LoadRestoresTheDefaultPlaybackRate()
    {
        var stage = new MediaStage { Src = new Uri(Path.Combine(_dir, "short.mp3")).AbsoluteUri };
        using var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 360, Height = 260 });
        host.Step(0);
        var clip = stage.Clip.Media;
        Until(host, () => clip.State.ReadyState >= 4, "the clip to load", 30);
        clip.DefaultPlaybackRate = 1.5;
        clip.PlaybackRate = 2;
        clip.Load();
        Assert.Equal(1.5, clip.PlaybackRate);
    }

    [Fact]
    public void DataThatIsNoMediaIsAnUnsupportedSource()
    {
        using var host = Open("<audio id=a src='data:audio/wav;base64,bm90IGEgc291bmQgYXQgYWxs'></audio>");
        host.Step(0);
        var a = Media(host, "a");
        Until(host, () => a.Error != MediaErrorCode.None, "the error");
        Assert.Equal(MediaErrorCode.SrcNotSupported, a.Error);
        Assert.Equal(MediaNetworkState.NoSource, a.NetworkState);
    }

    [Theory]
    [InlineData("data:audio/wav;base64,UklGRg==", ".wav")]
    [InlineData("data:AUDIO/MPEG;base64,SUQz", ".mp3")]
    [InlineData("data:video/mp4;codecs=avc1;base64,AAAA", ".mp4")]
    [InlineData("data:;base64,AAAA", ".bin")]
    public void ADataAddressIsWrittenUnderTheExtensionOfItsType(string url, string extension)
    {
        var path = OneApp.Media.AppMediaHost.LocalPath(url, out var temporary)!;
        try
        {
            Assert.True(temporary);
            Assert.Equal(extension, Path.GetExtension(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void SaveCapture(AppHost host, string name)
    {
        var dir = Environment.GetEnvironmentVariable("ONEAPP_CAPTURES");
        if (string.IsNullOrEmpty(dir))
        {
            return;
        }

        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, name + ".png"), host.CaptureRasterized().ToPng());
    }
}
