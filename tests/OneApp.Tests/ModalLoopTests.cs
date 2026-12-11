#if ONEAPP_HARNESS
using OnePlatform;

namespace OneApp.Tests;

/// <summary>Windows runs its own loop while a window is moved or sized or its system menu is open; the host gives the platform one turn of its loop to run meanwhile.</summary>
public sealed class ModalLoopTests
{
    [Fact]
    public void TheHarnessAnswersWhileOnlyTheSystemLoopsTicksRun()
    {
        // While Windows moves or sizes a window the program's own loop does not run; only the platform's tick does. A query must still be answered.
        using var host = AppHost.Create(new AppOptions("<body style='margin:0'><p id=a>hello</p></body>")
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 300,
            Height = 200,
            Harness = "unix:auto",
        });
        host.Step(0);
        var tick = host.Platform.ModalLoopTick;
        Assert.NotNull(tick);
        var ran = false;
        host.Post(() => ran = true);
        var text = HarnessTests.Drive(host, null, async s => (await s.Call("page_text", """{"selector":"#a"}""")).Json.GetProperty("text").GetString(), _ => tick());
        Assert.Equal("hello", text);
        Assert.True(ran);
    }

    [Fact]
    public void ATickInsideATickDoesNothing()
    {
        using var host = AppHost.Create(new AppOptions("<body>x</body>") { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 200, Height = 100 });
        host.Step(0);
        var tick = host.Platform.ModalLoopTick!;
        var depth = 0;
        var deepest = 0;
        host.Post(() =>
        {
            deepest = Math.Max(deepest, ++depth);
            tick();
            depth--;
        });
        tick();
        Assert.Equal(1, deepest);
    }
}
#endif
