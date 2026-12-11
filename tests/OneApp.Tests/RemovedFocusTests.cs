using OnePlatform;

namespace OneApp.Tests;

/// <summary>
/// Removing the focused element from a component's state change fires blur and focusout at it, as the UI Events specification and
/// browsers do, and the component's handlers see them.
/// </summary>
public sealed class RemovedFocusTests
{
    private static void Click(AppHost host, string id)
    {
        var b = host.BoundsOf(id)!.Value;
        var inj = host.Platform.Injector;
        inj.PointerMove(host.Window.Id, b.X + (b.W / 2), b.Y + (b.H / 2));
        inj.PointerButton(host.Window.Id, MouseButton.Left, true);
        inj.PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
    }

    [Fact]
    public void RemovingTheFocusedElementDeliversBlurAndFocusoutToTheComponent()
    {
        var stage = new RemovedFocusStage();
        using var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 200 });
        host.Step(0);
        Click(host, "field");
        Assert.Equal("field", host.Page!.FocusedElement.Id);
        Assert.Equal("", stage.Log);

        stage.Hide();
        host.Step(0);
        Assert.Equal("blur:null;focusout:null;boxfocusout;", stage.Log);
    }
}
