using OnePlatform;

namespace OneApp.Tests;

/// <summary>A colour input's answer reaches the component's input and change handlers, in that order.</summary>
public sealed class ColorStageTests
{
    [Fact]
    public void AChosenColourFiresInputThenChangeOnTheComponent()
    {
        var stage = new ColorStage();
        using var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
        host.Step(0);
        var page = host.Page!;
        // The person clicked the input, so it holds the focus when the system's panel answers.
        page.Focus(page.FindElement("c"), cancellationToken: TestContext.Current.CancellationToken);
        host.Step(0);
        // The way the host answers a chooser that finished later.
        host.MainWindow.Screen.Complete(page, p => p.ChooseColor(p.FindElement("c"), "#ff0000", TestContext.Current.CancellationToken));
        Assert.Equal(["input #ff0000", "change #ff0000"], stage.Heard);
        var doc = host.Page!.MutableDocument!;
        Assert.Contains("input #ff0000,change #ff0000", doc.SerializeChildren(doc.DocumentElement.LastChild));
    }

    [Fact]
    public void ALiveColourFiresInputAsItMovesAndTheCommitFiresChangeOnce()
    {
        var stage = new ColorStage();
        using var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
        host.Step(0);
        var page = host.Page!;
        var handle = page.MutableNodeOf(page.FindElement("c"));
        var screen = host.MainWindow.Screen;
        // The panel reports each step of a drag; the node the request carried is stale after the first one, so each step finds the control again.
        foreach (var hex in new[] { "#110000", "#220000", "#330000" })
        {
            screen.Complete(page, p => p.InputColor(p.NodeOf(handle), hex, TestContext.Current.CancellationToken));
        }

        Assert.Equal(["input #110000", "input #220000", "input #330000"], stage.Heard);
        // Closing the panel after live steps is the commit: change alone, since each step already fired input.
        screen.Complete(page, p =>
        {
            p.Events.Dispatch(new OneRender.Interaction.DomEvent("change", true, false), OneRender.Interaction.EventTarget.Of(p.NodeOf(handle)));
            return OneRender.Interaction.InputOutcome.None;
        });
        Assert.Equal(["input #110000", "input #220000", "input #330000", "change #330000"], stage.Heard);
    }
}
