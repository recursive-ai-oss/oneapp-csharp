using OnePlatform;
using OneUI.Components;

namespace OneApp.Tests;

/// <summary>
/// <c>&lt;window&gt;</c> and <c>&lt;document&gt;</c> listeners in a component, driven as a person drives the app: resizing, printing, minimizing, typing.
/// Also the two bugs found beside them: a copy handler's HTML reaching the system clipboard, and a link hook that changes state.
/// </summary>
public sealed class WindowEventTests
{
    private static AppHost Open(WindowProbe probe) =>
        AppHost.Create(new AppOptions(probe) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 500, Height = 400 });

    private static void Pump(AppHost host)
    {
        for (var i = 0; i < 4; i++)
        {
            host.Step(0);
        }
    }

    private static void Click(AppHost host, string id)
    {
        var b = host.BoundsOf(id)!.Value;
        var inj = host.Platform.Injector;
        inj.PointerMove(host.Window.Id, b.X + 3, b.Y + 3);
        inj.PointerButton(host.Window.Id, MouseButton.Left, true);
        inj.PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
    }

    private static void Chord(AppHost host, Key key)
    {
        // The shortcut modifier is Command on macOS and Control elsewhere.
        var modifier = OperatingSystem.IsMacOS() ? Key.LeftMeta : Key.LeftControl;
        var inj = host.Platform.Injector;
        inj.Key(host.Window.Id, modifier, true);
        inj.KeyPress(host.Window.Id, key);
        inj.Key(host.Window.Id, modifier, false);
        host.Step(0);
    }

    [Fact]
    public void ResizingTheWindowRaisesOneResizeWithTheNewViewport()
    {
        var probe = new WindowProbe();
        using var host = Open(probe);
        Pump(host);
        Assert.DoesNotContain(probe.Log, l => l.StartsWith("resize", StringComparison.Ordinal));
        host.Window.RequestSize(640, 480);
        Pump(host);
        Assert.Equal(["pageshow", "resize:640x480"], probe.Log);
        Assert.Equal(1, probe.Resizes);
        Assert.Contains("size 640x480", host.Page!.FindElement("counts").TextContent, StringComparison.Ordinal);
        // Nothing changed: no further event, however many frames are drawn.
        Pump(host);
        Assert.Equal(1, probe.Resizes);
    }

    [Fact]
    public void PrintingBracketsTheJobWithBeforeprintAndAfterprint()
    {
        var probe = new WindowProbe();
        using var host = Open(probe);
        Pump(host);
        var file = Path.Combine(Path.GetTempPath(), "window-events-" + Guid.NewGuid().ToString("N") + ".pdf");
        try
        {
            var job = host.MainWindow.PrintAsync(new PrintOptions { ShowDialog = false, OutputFile = file }, TestContext.Current.CancellationToken);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!job.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(20))
            {
                host.Step(10);
            }

            Assert.True(job.IsCompletedSuccessfully);
            Assert.Equal(["pageshow", "beforeprint", "afterprint"], probe.Log);
            Assert.Equal(1, probe.Prints);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void MinimizingAndRestoringRaiseVisibilitychangeOnTheDocumentThatBubblesToTheWindow()
    {
        var probe = new WindowProbe();
        using var host = Open(probe);
        Pump(host);
        host.MainWindow.Minimize();
        Pump(host);
        host.MainWindow.Restore();
        Pump(host);
        Assert.Equal(["pageshow", "visibilitychange:hidden", "visibilitychange:visible"], probe.Log);
        Assert.Equal("visible", probe.Visibility);
    }

    [Fact]
    public void FullscreenChangesReachTheDocument()
    {
        var probe = new WindowProbe();
        using var host = Open(probe);
        Pump(host);
        host.MainWindow.Fullscreen = true;
        Pump(host);
        host.MainWindow.Fullscreen = false;
        Pump(host);
        Assert.Equal(["pageshow", "fullscreenchange", "fullscreenchange"], probe.Log);
    }

    [Fact]
    public void TheSystemsNetworkAndLanguageNoticesReachTheWindow()
    {
        var probe = new WindowProbe();
        using var host = Open(probe);
        Pump(host);
        host.NetworkChanged(false);
        host.NetworkChanged(false);
        host.NetworkChanged(true);
        host.NotifyLanguageChanged();
        Pump(host);
        Assert.Equal(["pageshow", "offline", "online", "languagechange"], probe.Log);
    }

    [Fact]
    public void AKeyReachesTheFocusedElementThenTheDocumentThenTheWindowAndACancelIsHonoured()
    {
        var probe = new WindowProbe();
        using var host = Open(probe);
        Pump(host);
        Click(host, "field");
        host.Platform.Injector.KeyPress(host.Window.Id, Key.A);
        host.Step(0);
        var keys = probe.Log.Where(l => l.EndsWith(":a", StringComparison.Ordinal) || l.EndsWith(":A", StringComparison.Ordinal)).ToList();
        Assert.Equal(["field:a", "document:a", "window:a"], keys);

        var typed = host.Page!.GetValue(host.Page.FindElement("field"));
        probe.CancelWindowKey = true;
        probe.Log.Clear();
        host.Platform.Injector.KeyPress(host.Window.Id, Key.B);
        host.Step(0);
        Assert.Equal(["field:b", "document:b", "window:b"], probe.Log.Where(l => l.EndsWith(":b", StringComparison.Ordinal)).ToList());
        // The window's handler cancelled the key after the field and the document had seen it, so the field did not take the character.
        Assert.Equal(typed, host.Page.GetValue(host.Page.FindElement("field")));
    }

    [Theory]
    [InlineData("copyme", false)]
    [InlineData("copysrc", true)]
    public void ACopyHandlersHtmlReachesTheSystemClipboard(string id, bool selectAllFirst)
    {
        var probe = new WindowProbe();
        using var host = Open(probe);
        Pump(host);
        if (selectAllFirst)
        {
            // Text of the page, not of a field: the page's own selection, made by dragging across it, is what the copy shortcut works on.
            var b = host.BoundsOf(id)!.Value;
            var inj = host.Platform.Injector;
            inj.PointerMove(host.Window.Id, b.X + 2, b.Y + (b.H / 2));
            inj.PointerButton(host.Window.Id, MouseButton.Left, true);
            inj.PointerMove(host.Window.Id, b.X + (b.W / 2), b.Y + (b.H / 2));
            inj.PointerMove(host.Window.Id, b.X + b.W - 1, b.Y + (b.H / 2));
            inj.PointerButton(host.Window.Id, MouseButton.Left, false);
            host.Step(0);
        }
        else
        {
            Click(host, id);
        }

        Chord(host, Key.C);
        Assert.Contains("copy", probe.Log);
        var clip = host.Platform.Clipboard;
        Assert.Equal("plain words", clip.GetText());
        Assert.Equal("<b>bold words</b>", clip.GetHtml());
    }

    [Fact]
    public void AFragmentLinkStillScrollsWhenTheLinkHookChangesTheAppsState()
    {
        var probe = new WindowProbe();
        using var host = Open(probe);
        Pump(host);
        host.MainWindow.LinkActivated += _ => probe.LinkFollowed();
        Click(host, "frag");
        Pump(host);
        Assert.Equal(1, probe.Followed);
        var p = host.MainWindow.Page!;
        Assert.True(p.Layout.ScrollTop(p.Page.Document.Root.QuerySelector("html")) > 1000);
    }
}
