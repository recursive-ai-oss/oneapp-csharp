using OnePlatform;

namespace OneApp.Tests;

/// <summary>HTML lets an <c>a</c> element that has left the document still be followed, so a click listener may remove the link.</summary>
public sealed class RemovedLinkTests
{
    [Fact]
    public void ALinkItsClickListenerRemovedIsFollowed()
    {
        var stage = new LinkStage();
        using var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 200, Height = 100 });
        var followed = new List<string>();
        host.LinkActivated += link =>
        {
            followed.Add(link.Href);
            link.Handled = true;
        };
        host.Step(0);
        var id = host.MainWindow.Window.Id;
        host.Platform.Injector.PointerMove(id, 10, 10);
        host.Platform.Injector.PointerButton(id, MouseButton.Left, true);
        host.Platform.Injector.PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        Assert.True(stage.Gone);
        Assert.Equal(["myapp://next"], followed);
    }
}
