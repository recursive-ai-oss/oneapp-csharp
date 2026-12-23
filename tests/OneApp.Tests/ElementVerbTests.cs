#if ONEAPP_HARNESS
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The element harness verb opens and closes a component page's dialogs and popovers, and Escape then closes the modal dialog.</summary>
[Collection("Harness listeners")]
public sealed class ElementVerbTests
{
    [Fact]
    public void TheElementVerbOpensADialogAndEscapeRaisesCancelThenClose()
    {
        var stage = new ElementEventsStage();
        using var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 360, Harness = "unix:auto" });
        host.Step(0);
        HarnessTests.Drive(host, null, async s =>
        {
            var opened = await s.Call("element", """{"selector":"#dlg","action":"showModal"}""");
            Assert.False(opened.IsError, opened.Json.ToString());
            Assert.True(opened.Json.GetProperty("done").GetBoolean());
            Assert.True(opened.Json.GetProperty("open").GetBoolean());

            var pressed = await s.Call("press", """{"keys":"Escape"}""");
            Assert.False(pressed.IsError, pressed.Json.ToString());
            var shown = await s.Call("element", """{"selector":"#dlg","action":"close"}""");
            Assert.False(shown.Json.GetProperty("done").GetBoolean());
            Assert.False(shown.Json.GetProperty("open").GetBoolean());
            Assert.Equal("cancel;close;", (await s.Call("page_text", """{"selector":"#log"}""")).Json.GetProperty("text").GetString());

            var tip = await s.Call("element", """{"selector":"#tip","action":"showPopover"}""");
            Assert.True(tip.Json.GetProperty("open").GetBoolean());
            var wrong = await s.Call("element", """{"selector":"#tip","action":"showModal"}""");
            Assert.True(wrong.IsError);
            return 0;
        });
    }

    [Fact]
    public void ThePopoverInvokerReportsExpandedWhileItsPopoverShows()
    {
        var stage = new DialogStage();
        using var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, Harness = "unix:auto" });
        host.Step(0);
        HarnessTests.Drive(host, null, async s =>
        {
            Assert.False((await s.Call("a11y", """{"selector":"#invoker"}""")).Json.GetProperty("expanded").GetBoolean());
            Assert.False((await s.Call("click", """{"selector":"#invoker"}""")).IsError);
            Assert.True((await s.Call("a11y", """{"selector":"#invoker"}""")).Json.GetProperty("expanded").GetBoolean());
            Assert.False((await s.Call("click", """{"selector":"#invoker"}""")).IsError);
            Assert.False((await s.Call("a11y", """{"selector":"#invoker"}""")).Json.GetProperty("expanded").GetBoolean());
            return 0;
        });
    }

    [Fact]
    public void ShowingAPopoverThatShowsIsNotDone()
    {
        using var host = AppHost.Create(new AppOptions(new ElementEventsStage()) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 360, Harness = "unix:auto" });
        host.Step(0);
        HarnessTests.Drive(host, null, async s =>
        {
            async Task<bool> Done(string action) => (await s.Call("element", $$"""{"selector":"#tip","action":"{{action}}"}""")).Json.GetProperty("done").GetBoolean();
            Assert.False(await Done("hidePopover"));
            Assert.True(await Done("showPopover"));
            Assert.False(await Done("showPopover"));
            Assert.True(await Done("hidePopover"));
            return 0;
        });
    }
}
#endif
