using OnePlatform;

namespace OneApp.Tests;

/// <summary>Escape as a close request on dialogs: the closedby attribute decides which non-modal dialogs it closes and which modal ones ignore it (HTML Standard, the dialog element).</summary>
public sealed class CloseRequestTests
{
    private static AppHost Open(ClosedByStage stage)
    {
        var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 500, Height = 400 });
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

    private static bool IsOpen(AppHost host, string id) => host.Page!.GetAttribute(host.Page.FindElement(id), "open") is not null;

    [Theory]
    [InlineData("request")]
    [InlineData("any")]
    public void AnEscapeClosesANonModalDialogThatAsksForCloseRequests(string id)
    {
        var stage = new ClosedByStage();
        using var host = Open(stage);
        Click(host, id + "-open");
        Assert.True(IsOpen(host, id));
        Escape(host);
        Assert.False(IsOpen(host, id));
        Assert.Equal("cancel;close;", stage.Log);
    }

    [Theory]
    [InlineData("request")]
    [InlineData("any")]
    public void TheBackButtonIsACloseRequestForADialogThatAnswersOne(string id)
    {
        var stage = new ClosedByStage();
        using var host = Open(stage);
        Click(host, id + "-open");
        Assert.True(IsOpen(host, id));
        host.Platform.Injector.Back(host.Window.Id);
        host.Step(0);
        Assert.False(IsOpen(host, id));
        Assert.Equal("cancel;close;", stage.Log);
    }

    [Fact]
    public void AnEscapeLeavesAPlainNonModalDialogOpen()
    {
        var stage = new ClosedByStage();
        using var host = Open(stage);
        Click(host, "plain-open");
        Escape(host);
        Assert.True(IsOpen(host, "plain"));
        Assert.Equal("", stage.Log);
    }

    [Fact]
    public void AnEscapeLeavesAModalDialogWithClosedByNoneOpenAndStillClosesAPlainModal()
    {
        var stage = new ClosedByStage();
        using var host = Open(stage);
        stage.None.ShowModal();
        host.Step(0);
        Assert.True(IsOpen(host, "none"));
        Escape(host);
        Assert.True(IsOpen(host, "none"));
        Assert.Equal("", stage.Log);
        stage.None.Close();
        host.Step(0);

        stage.Modal.ShowModal();
        host.Step(0);
        Escape(host);
        Assert.False(IsOpen(host, "modal"));
    }

    [Fact]
    public void ANewerNonModalDialogClosesFirstAndAnOpenModalDialogGoesBeforeANonModalOne()
    {
        var stage = new ClosedByStage();
        using var host = Open(stage);
        stage.Request.Show();
        host.Step(0);
        stage.Any.Show();
        host.Step(0);
        Escape(host);
        Assert.False(IsOpen(host, "any"));
        Assert.True(IsOpen(host, "request"));
        Escape(host);
        Assert.False(IsOpen(host, "request"));

        stage.Request.Show();
        stage.Modal.ShowModal();
        host.Step(0);
        Escape(host);
        Assert.False(IsOpen(host, "modal"));
        Assert.True(IsOpen(host, "request"));
        Escape(host);
        Assert.False(IsOpen(host, "request"));
    }
}
