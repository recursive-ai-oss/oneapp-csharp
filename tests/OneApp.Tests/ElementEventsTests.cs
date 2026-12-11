using OnePlatform;
using OneUI.Media;

namespace OneApp.Tests;

/// <summary>
/// Element events and the media members components reach: details, popovers and dialogs raise toggle, beforetoggle, cancel and close in the order
/// the HTML Standard gives, and a component asks for picture in picture and reads the element's state.
/// </summary>
public sealed class ElementEventsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oneapp-elev-" + Guid.NewGuid().ToString("N")[..8]);

    public ElementEventsTests()
    {
        Directory.CreateDirectory(_dir);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "TestMedia", "clip.mp4"), Path.Combine(_dir, "clip.mp4"));
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private AppHost Open(ElementEventsStage stage, bool withVideo = false)
    {
        if (withVideo)
        {
            stage.Src = new Uri(Path.Combine(_dir, "clip.mp4")).AbsoluteUri;
        }

        var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 360 });
        host.Step(0);
        return host;
    }

    private static void Click(AppHost host, string id)
    {
        var b = host.BoundsOf(id)!.Value;
        var inj = host.Platform.Injector;
        inj.PointerMove(host.Window.Id, b.X + (b.W / 2), b.Y + (b.H / 2));
        inj.PointerButton(host.Window.Id, MouseButton.Left, true);
        inj.PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
    }

    private static void Key(AppHost host, string name)
    {
        var inj = host.Platform.Injector;
        inj.Key(host.Window.Id, Enum.Parse<Key>(name), true);
        inj.Key(host.Window.Id, Enum.Parse<Key>(name), false);
        host.Step(0);
    }

    private static bool IsOpen(AppHost host, string id) => host.Page!.GetAttribute(host.Page.FindElement(id), "open") is not null;

    [Fact]
    public void ClickingASummaryOpensAndClosesItsDetailsAndRaisesToggleAfterEach()
    {
        var stage = new ElementEventsStage();
        using var host = Open(stage);
        Click(host, "sum");
        Assert.True(IsOpen(host, "more"));
        Assert.Equal("toggle;", stage.Log);
        Click(host, "sum");
        Assert.False(IsOpen(host, "more"));
        Assert.Equal("toggle;toggle;", stage.Log);
    }

    [Fact]
    public void AnInvokerShowsAPopoverAndEscapeHidesIt()
    {
        var stage = new ElementEventsStage();
        using var host = Open(stage);
        Click(host, "invoker");
        Assert.Equal("beforetoggle;tip-toggle;", stage.Log);
        Assert.True(host.MainWindow.SetPopover("tip", true));
        Assert.Equal("beforetoggle;tip-toggle;", stage.Log);
        Key(host, "Escape");
        Assert.Equal("beforetoggle;tip-toggle;beforetoggle;tip-toggle;", stage.Log);
    }

    [Fact]
    public void ACancelledBeforetoggleKeepsAPopoverClosed()
    {
        var stage = new ElementEventsStage { RefuseTip = true };
        using var host = Open(stage);
        Click(host, "invoker");
        Assert.Equal("beforetoggle;", stage.Log);
        Assert.False(host.MainWindow.SetPopover("tip", true));
    }

    [Fact]
    public void EscapeOnAModalDialogRaisesCancelThenCloseAndAHandlerCanKeepItOpen()
    {
        var stage = new ElementEventsStage { KeepOpen = true };
        using var host = Open(stage);
        Assert.True(host.MainWindow.ShowModalDialog("dlg"));
        Assert.False(host.MainWindow.ShowModalDialog("dlg"));
        Assert.True(IsOpen(host, "dlg"));

        Key(host, "Escape");
        Assert.Equal("cancel;", stage.Log);
        Assert.True(IsOpen(host, "dlg"));

        stage.KeepOpen = false;
        Key(host, "Escape");
        Assert.Equal("cancel;cancel;close;", stage.Log);
        Assert.False(IsOpen(host, "dlg"));
        Assert.False(host.MainWindow.CloseDialog("dlg"));
    }

    [Fact]
    public void ANonModalDialogIgnoresEscapeAndCloseRaisesCloseOnly()
    {
        var stage = new ElementEventsStage();
        using var host = Open(stage);
        Assert.True(host.MainWindow.ShowDialog("dlg"));
        Key(host, "Escape");
        Assert.Equal("", stage.Log);
        Assert.True(host.MainWindow.CloseDialog("dlg"));
        Assert.Equal("close;", stage.Log);
    }

    [Fact]
    public void AComponentAsksForPictureInPictureAndReadsTheElementsState()
    {
        var stage = new ElementEventsStage();
        using var host = Open(stage, withVideo: true);
        var clip = stage.Clip.Media;
        var until = DateTime.UtcNow.AddSeconds(15);
        while (clip.State.ReadyState < 4 && clip.State.Error == MediaErrorKind.None && DateTime.UtcNow < until)
        {
            host.Step(20);
        }

        Assert.False(clip.State.PictureInPicture);

        clip.DisablePictureInPicture = true;
        Click(host, "pip");
        Assert.False(stage.PipAnswer);
        Assert.Equal("", stage.Log);
        clip.DisablePictureInPicture = false;

        // A video whose metadata has not loaded is refused (Picture-in-Picture: readyState HAVE_NOTHING), so the rest needs a decoder.
        if (clip.State.ReadyState == 0)
        {
            Click(host, "pip");
            Assert.False(stage.PipAnswer);
            Assert.False(clip.State.PictureInPicture);
            Assert.Equal("", stage.Log);
            Assert.SkipWhen(true, "no H.264 decoder on this machine");
        }

        Click(host, "pip");
        Assert.True(stage.PipAnswer);
        Assert.Equal("enter-pip;", stage.Log);
        Assert.True(clip.State.PictureInPicture);

        // Disabling it while it floats brings it back.
        clip.DisablePictureInPicture = true;
        host.Step(0);
        Assert.Equal("enter-pip;leave-pip;", stage.Log);
        Assert.False(clip.State.PictureInPicture);
        clip.DisablePictureInPicture = false;
        clip.RequestPictureInPicture();
        Assert.True(clip.ExitPictureInPicture());
        Assert.False(clip.ExitPictureInPicture());
    }

    [Fact]
    public void ADecodedVideoOfAComponentReportsTheFullscreenItAskedFor()
    {
        var stage = new ElementEventsStage();
        using var host = Open(stage, withVideo: true);
        var clip = stage.Clip.Media;
        var until = DateTime.UtcNow.AddSeconds(15);
        while (clip.State.ReadyState < 4 && clip.State.Error == MediaErrorKind.None && DateTime.UtcNow < until)
        {
            host.Step(20);
        }

        Assert.SkipWhen(clip.State.ReadyState == 0, "no H.264 decoder on this machine");
        Assert.True(clip.EnterFullscreen());
        host.Step(0);
        host.Step(0);
        Assert.True(host.MainWindow.Fullscreen);
        Assert.True(clip.State.Fullscreen);
        Assert.True(clip.ExitFullscreen());
        host.Step(0);
        host.Step(0);
        Assert.False(clip.State.Fullscreen);
    }

    [Fact]
    public void ThePlaybackSettingsComponentsWriteAreReadBack()
    {
        var stage = new ElementEventsStage();
        using var host = Open(stage, withVideo: true);
        var clip = stage.Clip.Media;
        Assert.Equal(1, clip.State.DefaultPlaybackRate);
        Assert.True(clip.State.PreservesPitch);
        Assert.NotEmpty(clip.State.CurrentSrc);
        clip.DefaultPlaybackRate = 1.5;
        Assert.Equal(1.5, clip.State.DefaultPlaybackRate);
        clip.PreservesPitch = false;
        Assert.False(clip.State.PreservesPitch);
        Assert.Equal("", clip.CanPlayType("audio/x-unknown-format"));
    }
}
