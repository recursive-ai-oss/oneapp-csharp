using OnePlatform;

namespace OneApp.Tests;

/// <summary>The pointer leaving the window clears what it was hovering (Selectors 4 section 9.1: :hover follows the pointer, and there is none once it is outside).</summary>
public sealed class PointerLeaveTests
{
    [Fact]
    public void LeavingTheWindowEndsHover()
    {
        using var host = AppHost.Create(new AppOptions("<style>body{margin:0} #b{width:100px;height:40px;background:red} #b:hover{width:200px}</style><div id=b>b</div>")
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 300,
            Height = 200,
        });
        host.Step(0);
        host.Platform.Injector.PointerMove(host.Window.Id, 20, 20);
        host.Step(0);
        Assert.Equal(200, host.BoundsOf("b")!.Value.W, 0.5);

        host.MainWindow.Handle(new PlatformEvent { Kind = PlatformEventKind.PointerInside, WindowId = host.Window.Id, Focused = false });
        host.Step(0);
        Assert.Equal(100, host.BoundsOf("b")!.Value.W, 0.5);

        host.Platform.Injector.PointerMove(host.Window.Id, 20, 20);
        host.Step(0);
        Assert.Equal(200, host.BoundsOf("b")!.Value.W, 0.5);
    }
}
