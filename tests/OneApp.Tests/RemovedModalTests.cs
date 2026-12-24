using OnePlatform;

namespace OneApp.Tests;

/// <summary>A modal dialog that is removed while open no longer makes the rest of the page inert.</summary>
public sealed class RemovedModalTests
{
    [Fact]
    public void ThePageAnswersAfterAnOpenModalDialogIsRemoved()
    {
        var stage = new GoneDialog();
        using var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 300, Height = 200 });
        host.Step(0);
        var id = host.MainWindow.Window.Id;
        void Click(float x, float y)
        {
            host.Platform.Injector.PointerMove(id, x, y);
            host.Platform.Injector.PointerButton(id, MouseButton.Left, true);
            host.Platform.Injector.PointerButton(id, MouseButton.Left, false);
            host.Step(0);
            host.Step(0);
        }

        Click(10, 60);
        Click(10, 20);
        Assert.Equal(0, stage.Behind);
        Click(10, 120);
        Assert.True(stage.Gone);
        Click(10, 20);
        Assert.Equal(1, stage.Behind);
    }
}
