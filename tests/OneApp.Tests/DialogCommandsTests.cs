using OnePlatform;

namespace OneApp.Tests;

/// <summary>Dialog, popover and fullscreen commands a component sends through its element references, carried out the way the HTML Standard says.</summary>
public sealed class DialogCommandsTests
{
    private static AppHost Open(DialogStage stage)
    {
        var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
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

    private static void Escape(AppHost host)
    {
        var inj = host.Platform.Injector;
        inj.Key(host.Window.Id, Key.Escape, true);
        inj.Key(host.Window.Id, Key.Escape, false);
        host.Step(0);
    }

    private static string? Focused(AppHost host) => host.Page!.FocusedMutableNode.GetAttribute("id");

    private static bool Has(AppHost host, string id, string attr) => host.Page!.GetAttribute(host.Page.FindElement(id), attr) is not null;

    [Fact]
    public void AModalOpensFromAButtonFocusesInsideAndEscapeCancelsThenClosesAndFocusReturns()
    {
        var stage = new DialogStage();
        using var host = Open(stage);
        Click(host, "open");
        Assert.True(Has(host, "dlg", "open"));
        Assert.True(stage.Dlg.IsDialogOpen);
        Assert.Equal("name", Focused(host));

        Escape(host);
        Assert.Equal("cancel;close:;", stage.Log);
        Assert.False(stage.Dlg.IsDialogOpen);
        Assert.Equal("open", Focused(host));
    }

    [Fact]
    public void ACancelledEscapeKeepsTheModalAndCloseCarriesItsReturnValue()
    {
        var stage = new DialogStage { KeepOpen = true };
        using var host = Open(stage);
        Click(host, "open");
        Escape(host);
        Assert.Equal("cancel;", stage.Log);
        Assert.True(stage.Dlg.IsDialogOpen);

        Click(host, "done");
        Assert.Equal("cancel;close:done;", stage.Log);
        Assert.Equal("done", stage.Dlg.ReturnValue);
        Assert.Equal("open", Focused(host));
    }

    [Fact]
    public void AnAutoPopoverIsDismissedByAClickOutsideAndAnotherAutoPopoverReplacesIt()
    {
        var stage = new DialogStage();
        using var host = Open(stage);
        Click(host, "menu");
        Assert.True(stage.Pop.IsPopoverOpen);
        Assert.Equal("before;toggle;", stage.Log);

        Click(host, "outside");
        Assert.False(stage.Pop.IsPopoverOpen);
        Assert.Equal("before;toggle;before;toggle;", stage.Log);

        stage.Pop.ShowPopover();
        host.Step(0);
        Assert.True(stage.Pop.IsPopoverOpen);
        stage.Pop2.ShowPopover();
        host.Step(0);
        Assert.True(stage.Pop2.IsPopoverOpen);
        Assert.False(stage.Pop.IsPopoverOpen);
        Assert.True(stage.Pop.TogglePopover());
        Assert.False(stage.Pop2.IsPopoverOpen);
    }

    [Fact]
    public void RequestFullscreenTakesTheWindowAndTheElementHearsFullscreenchange()
    {
        var stage = new DialogStage();
        using var host = Open(stage);
        Click(host, "full");
        host.Step(0);
        host.Step(0);
        Assert.Equal("full;", stage.Log);
        stage.Stage.ExitFullscreen();
        host.Step(0);
        host.Step(0);
        Assert.Equal("full;full;", stage.Log);
    }

    [Fact]
    public void EscapeLeavesTheFullscreenAnElementAskedFor()
    {
        var stage = new DialogStage();
        using var host = Open(stage);
        Click(host, "full");
        host.Step(0);
        host.Step(0);
        Assert.True(host.MainWindow.Fullscreen);
        Escape(host);
        host.Step(0);
        host.Step(0);
        Assert.False(host.MainWindow.Fullscreen);
        Assert.Equal("full;full;", stage.Log);

        // A window the program made fullscreen itself keeps its own way out: Escape does not end it.
        host.MainWindow.Fullscreen = true;
        host.Step(0);
        Escape(host);
        host.Step(0);
        Assert.True(host.MainWindow.Fullscreen);
    }
}
