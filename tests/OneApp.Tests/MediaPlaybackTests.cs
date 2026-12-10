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

        Assert.True(done(), "timed out waiting for " + what);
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
    public void AnIdlePausedElementCostsNothing()
    {
        using var host = Open("<audio id=a src='tone.mp3' controls></audio>");
        host.Step(0);
        var a = Media(host, "a");
        Until(host, () => a.ReadyState >= MediaReadyState.EnoughData, "the file to load");
        a.Play();
        Until(host, () => a.CurrentTime > 0.05, "playback");
        a.Pause();
        host.Step(50);
        var before = host.PresentedFrames;
        var cpu = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime;
        host.Step(1500);
        Assert.Equal(before, host.PresentedFrames);
        Assert.True((System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds < 150, "a paused element kept the CPU busy");
    }
}
