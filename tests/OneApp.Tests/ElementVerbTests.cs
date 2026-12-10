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
        var address = "unix:" + Path.Combine("/tmp", "oa-el-" + Guid.NewGuid().ToString("N")[..6] + ".sock");
        using var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 360, Harness = address });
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
}
#endif
