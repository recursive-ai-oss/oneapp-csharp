using OnePlatform;
using OneRender.Interaction;

namespace OneApp.Tests;

/// <summary>
/// Picture in picture: a video floats in a small window kept above the others, fed by the element's own player. The API, the events and the menu
/// offer need no decoder; the pictures in the small window need one and skip without.
/// </summary>
public sealed class PictureInPictureTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oneapp-pip-" + Guid.NewGuid().ToString("N")[..8]);

    public PictureInPictureTests()
    {
        Directory.CreateDirectory(_dir);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "TestMedia", "clip.mp4"), Path.Combine(_dir, "clip.mp4"));
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private AppHost Open(Action<InteractivePage>? setup = null)
    {
        var host = AppHost.Create(new AppOptions("<html><body style='margin:0'><video id=v src='clip.mp4' controls style='display:block;width:320px;height:180px'></video><p id=t>text</p></body></html>")
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 360,
            Height = 240,
            BaseUrl = new Uri(_dir + Path.DirectorySeparatorChar).AbsoluteUri,
            Setup = setup,
        });
        host.Step(0);
        // A host closed while its player is still opening can crash the decoder's teardown (seen without picture in picture too), so each test
        // starts once the clip has loaded or failed.
        var v = host.Page!.GetMedia(host.Page.FindElement("v"))!;
        Until(host, () => v.ReadyState >= MediaReadyState.EnoughData || v.Error != MediaErrorCode.None, "the clip to load");
        return host;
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

    private static List<string> Listen(InteractivePage p)
    {
        var seen = new List<string>();
        var v = EventTarget.Of(p.FindElement("v"));
        p.Events.AddEventListener(v, "enterpictureinpicture", _ => seen.Add("enter"));
        p.Events.AddEventListener(v, "leavepictureinpicture", _ => seen.Add("leave"));
        return seen;
    }

    [Fact]
    public void AVideoFloatsInAKeptAboveWindowAndLeavesWhenItIsBroughtBack()
    {
        List<string>? seen = null;
        using var host = Open(p => seen = Listen(p));
        Assert.Null(host.PictureInPictureWindow);
        host.MainWindow.RequestPictureInPicture("v");

        var pip = host.PictureInPictureWindow!;
        Assert.NotNull(pip);
        Assert.False(pip.IsMain);
        Assert.True(pip.KeepAbove);
        Assert.Equal("v", host.MainWindow.PictureInPictureElementId);
        Assert.Equal(["enter"], seen);
        Assert.Equal(2, host.Windows.Count(w => !w.IsClosed));

        // The same video again changes nothing; a second request does not open a second window.
        host.MainWindow.RequestPictureInPicture("v");
        Assert.Equal(["enter"], seen);
        Assert.Equal(2, host.Windows.Count(w => !w.IsClosed));

        Assert.True(host.ExitPictureInPicture());
        Assert.True(pip.IsClosed);
        Assert.Null(host.PictureInPictureWindow);
        Assert.Null(host.MainWindow.PictureInPictureElementId);
        Assert.Equal(["enter", "leave"], seen);
        Assert.False(host.ExitPictureInPicture());
    }

    [Fact]
    public void ClosingTheSmallWindowEndsPictureInPictureAndTheElementKeepsItsState()
    {
        List<string>? seen = null;
        using var host = Open(p => seen = Listen(p));
        var v = host.Page!.GetMedia(host.Page.FindElement("v"))!;
        host.MainWindow.RequestPictureInPicture("v");
        host.PictureInPictureWindow!.Close();
        host.Step(0);
        Assert.Equal(["enter", "leave"], seen);
        Assert.Null(host.PictureInPictureWindow);
        Assert.False(host.MainWindow.IsClosed);
        Assert.True(v.Paused);
    }

    [Fact]
    public void AClickOnTheSmallWindowPlaysAndPausesTheElement()
    {
        using var host = Open();
        var v = host.Page!.GetMedia(host.Page.FindElement("v"))!;
        Until(host, () => v.ReadyState >= MediaReadyState.EnoughData || v.Error != MediaErrorCode.None, "the clip to load");
        Assert.SkipWhen(v.Error == MediaErrorCode.SrcNotSupported, "no H.264 decoder on this machine");
        host.MainWindow.RequestPictureInPicture("v");
        var pip = host.PictureInPictureWindow!;
        var inj = host.Platform.Injector;
        void Click()
        {
            inj.PointerMove(pip.Window.Id, 40, 40);
            inj.PointerButton(pip.Window.Id, MouseButton.Left, true);
            inj.PointerButton(pip.Window.Id, MouseButton.Left, false);
            host.Step(25);
        }

        Click();
        Assert.False(v.Paused);
        Click();
        Assert.True(v.Paused);
    }

    [Fact]
    public void ASecondVideoRequestReplacesTheFirst()
    {
        using var host = Open();
        host.MainWindow.RequestPictureInPicture("v");
        var first = host.PictureInPictureWindow!;
        var other = host.OpenWindow(new AppWindowOptions("<video id=w src='clip.mp4'></video>") { BaseUrl = new Uri(_dir + Path.DirectorySeparatorChar).AbsoluteUri });
        host.Step(0);
        var w = other.Page!.GetMedia(other.Page.FindElement("w"))!;
        Until(host, () => w.ReadyState >= MediaReadyState.EnoughData || w.Error != MediaErrorCode.None, "the second clip to load");
        other.RequestPictureInPicture("w");
        Assert.True(first.IsClosed);
        Assert.NotSame(first, host.PictureInPictureWindow);
        Assert.Equal("w", other.PictureInPictureElementId);
        Assert.Null(host.MainWindow.PictureInPictureElementId);
        Assert.Equal(1, host.Windows.Count(w => !w.IsClosed && w.PictureInPictureElementId is null && !ReferenceEquals(w, host.MainWindow) && !ReferenceEquals(w, other)));
    }

    [Fact]
    public void ARequestForNoVideoOrWithoutKeepAboveThrowsATypedErrorAndTheMenuOffersNothing()
    {
        using var host = Open();
        Assert.Throws<PictureInPictureUnavailableException>(() => host.MainWindow.RequestPictureInPicture("t"));
        Assert.Throws<PictureInPictureUnavailableException>(() => host.MainWindow.RequestPictureInPicture("nothing"));
        var page = host.Page!;
        Assert.True((page.MediaHost!.Features & MediaHostFeatures.PictureInPicture) != 0, "offered where keep-above works");

        // A window system that cannot keep a window above the others.
        using var plain = Open();
        plain.PictureInPictureState.KeepAboveProbe = _ => false;
        var ex = Assert.Throws<PictureInPictureUnavailableException>(() => plain.MainWindow.RequestPictureInPicture("v"));
        Assert.Contains("keep a window above", ex.Message, StringComparison.Ordinal);
        Assert.Equal(MediaHostFeatures.PlaybackRate, plain.Page!.MediaHost!.Features);
        Assert.Null(plain.PictureInPictureWindow);
    }

    [Fact]
    public void ThePlayersPicturesAppearInTheSmallWindowAndAdvanceWithPlayback()
    {
        using var host = Open();
        var v = host.Page!.GetMedia(host.Page.FindElement("v"))!;
        Until(host, () => v.ReadyState >= MediaReadyState.EnoughData || v.Error != MediaErrorCode.None, "the clip to load");
        Assert.SkipWhen(v.Error == MediaErrorCode.SrcNotSupported, "no H.264 decoder on this machine");
        Until(host, () => host.Media.Players.Single().FramesShown >= 1, "the first picture");
        host.MainWindow.RequestPictureInPicture("v");
        var pip = host.PictureInPictureWindow!;
        host.Step(0);
        var small = pip.Page ?? throw new InvalidOperationException("no page");
        var mirror = small.GetMedia(small.FindElement("pip"))!;
        Until(host, () => mirror.VideoWidth == 320, "the small window to receive the first picture");
        v.Play();
        Until(host, () => v.CurrentTime > 0.5, "playback");
        host.Step(0);
        var a = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pip.CaptureRasterized().ToPng()));
        Until(host, () => v.CurrentTime > 1.5, "later playback");
        host.Step(0);
        var b = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pip.CaptureRasterized().ToPng()));
        Assert.NotEqual(a, b);
        if (Environment.GetEnvironmentVariable("ONEAPP_CAPTURES") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "pip-small.png"), pip.CaptureRasterized().ToPng());
            File.WriteAllBytes(Path.Combine(dir, "pip-main.png"), host.MainWindow.CaptureRasterized().ToPng());
        }
    }

    [Fact]
    public void TheMenuEntryChosenAgainBringsTheVideoBackAndTheScriptRequestDoesNot()
    {
        List<string>? seen = null;
        using var host = Open(p => seen = Listen(p));
        var page = host.Page!;
        var v = page.FindElement("v");
        Assert.True(page.MediaHost!.SetPictureInPicture(v, true));
        Assert.Equal("v", host.MainWindow.PictureInPictureElementId);

        // requestPictureInPicture() on a video that floats changes nothing (Picture-in-Picture); the controls' menu entry is a toggle.
        host.MainWindow.RequestPictureInPicture("v");
        Assert.Equal(["enter"], seen);
        Assert.True(page.MediaHost.SetPictureInPicture(v, true));
        Assert.Null(host.MainWindow.PictureInPictureElementId);
        Assert.Null(host.PictureInPictureWindow);
        Assert.Equal(["enter", "leave"], seen);
    }

    [Fact]
    public void TheCloseControlOfTheSmallWindowBringsTheVideoBack()
    {
        List<string>? seen = null;
        using var host = Open(p => seen = Listen(p));
        host.MainWindow.RequestPictureInPicture("v");
        var pip = host.PictureInPictureWindow!;
        host.Step(0);
        var b = pip.BoundsOf("pip-close") ?? throw new InvalidOperationException("no close control");
        var inj = host.Platform.Injector;
        inj.PointerMove(pip.Window.Id, b.X + (b.W / 2), b.Y + (b.H / 2));
        inj.PointerButton(pip.Window.Id, MouseButton.Left, true);
        inj.PointerButton(pip.Window.Id, MouseButton.Left, false);
        host.Step(25);
        Assert.True(pip.IsClosed);
        Assert.Null(host.PictureInPictureWindow);
        Assert.Null(host.MainWindow.PictureInPictureElementId);
        Assert.Equal(["enter", "leave"], seen);
    }

    [Fact]
    public void ADragOfTheSmallWindowIsNotAClickOnThePicture()
    {
        using var host = Open();
        var v = host.Page!.GetMedia(host.Page.FindElement("v"))!;
        Assert.SkipWhen(v.Error == MediaErrorCode.SrcNotSupported, "no H.264 decoder on this machine");
        host.MainWindow.RequestPictureInPicture("v");
        var pip = host.PictureInPictureWindow!;
        var inj = host.Platform.Injector;
        inj.PointerMove(pip.Window.Id, 100, 90);
        inj.PointerButton(pip.Window.Id, MouseButton.Left, true);
        inj.PointerMove(pip.Window.Id, 120, 100);
        inj.PointerButton(pip.Window.Id, MouseButton.Left, false);
        host.Step(25);
        Assert.True(v.Paused);
    }
}
