using OnePlatform;

namespace OneApp.Tests;

/// <summary>Focus across a reordered list, and the events a key raises in a form.</summary>
public sealed class FocusAndFormTests
{
    private static AppHost Open(KeyedFields stage)
    {
        var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
        host.Step(0);
        return host;
    }

    private static void Press(AppHost host, Key key)
    {
        host.Platform.Injector.Key(host.Window.Id, key, true);
        host.Step(0);
        host.Platform.Injector.Key(host.Window.Id, key, false);
        host.Step(0);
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

    [Theory]
    [InlineData("c", "a", "b")]
    [InlineData("b", "c", "a")]
    [InlineData("c", "b", "a")]
    public void AFocusedFieldKeepsFocusWhenItsListIsReordered(string first, string second, string third)
    {
        foreach (var id in new[] { "f-a", "f-b", "f-c" })
        {
            var stage = new KeyedFields();
            using var host = Open(stage);
            Click(host, id);
            stage.Items = [first, second, third];
            host.Step(0);
            host.Step(0);
            Assert.Equal(id, host.Page!.FocusedElement.Id);
        }
    }

    [Fact]
    public void EnterInAFormWithoutASubmitButtonSubmitsItOnce()
    {
        var stage = new KeyedFields();
        using var host = Open(stage);
        Click(host, "only");
        Press(host, Key.Enter);
        Assert.Equal(1, stage.Submitted);
    }

    [Fact]
    public void TabIntoAFieldRaisesSelectOnce()
    {
        var stage = new KeyedFields();
        using var host = Open(stage);
        Click(host, "f-c");
        Press(host, Key.Tab);
        Assert.Equal("only", host.Page!.FocusedElement.Id);
        Assert.Equal(1, stage.Selected);
    }
}
