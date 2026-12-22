using OnePlatform;
using OneUI.Components;

namespace OneApp.Tests;

/// <summary>
/// Drags from other programs onto a page and out of it: the HTML drag events a page sees, the data transfer they carry, and what the page's
/// answer tells the system. The system's side is the headless window's injected drag.
/// </summary>
public sealed class DragDropTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "oneapp-drop-" + Guid.NewGuid().ToString("N"));

    public DragDropTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string File(string name, string content)
    {
        var path = Path.Combine(_folder, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    private static AppHost Open(DropProbe probe) =>
        AppHost.Create(new AppOptions(probe) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 500, Height = 400 });

    private static (float X, float Y) Center(AppHost host, string id)
    {
        var b = host.BoundsOf(id)!.Value;
        return (b.X + (b.W / 2), b.Y + (b.H / 2));
    }

    private static void Pump(AppHost host)
    {
        for (var i = 0; i < 4; i++)
        {
            host.Step(0);
        }
    }

    private static void Over(AppHost host, DragData data, DragActions allowed, string id, out float x, out float y)
    {
        (x, y) = Center(host, id);
        var hooks = host.Window.TestHooks;
        Assert.True(hooks.DragEnter(data, allowed, x, y));
        Pump(host);
        hooks.DragOver(x + 1, y + 1);
        Pump(host);
    }

    [Fact]
    public void AFileDropReachesTheHandlerWithItsNameSizeAndContent()
    {
        var path = File("notes.txt", "hello file");
        var probe = new DropProbe();
        using var host = Open(probe);
        host.Step(0);
        var data = new DragData();
        data.Files.Add(path);
        Over(host, data, DragActions.Copy | DragActions.Move, "zone", out var x, out var y);
        Assert.Equal(DragActions.Copy, host.Window.TestHooks.DragAnswer);
        Assert.Contains("Files", probe.Types.Split(','));
        // Some systems' drop carries no position, so the page's last answer (the move to x + 1) is where it falls.
        host.Window.TestHooks.Drop(0, 0);
        Pump(host);
        Assert.Equal("notes.txt|text/plain|10;text=;html=;url=", probe.Dropped);
        Assert.Equal("hello file", probe.Content);
        Assert.Equal([path], probe.Paths);
        Assert.Equal(DragActions.Copy, host.Window.TestHooks.DropResult);
        Assert.Contains($"drop:Copy:{x + 1:0}", probe.Log);
    }

    [Fact]
    public void TextHtmlAndLinksArriveAsTheirFormats()
    {
        var probe = new DropProbe();
        using var host = Open(probe);
        host.Step(0);
        var data = new DragData { Text = "some words", Html = "<b>bold</b>" };
        data.Urls.Add("https://example.com/a");
        Over(host, data, DragActions.Copy, "zone", out var x, out var y);
        host.Window.TestHooks.Drop(x, y);
        Pump(host);
        Assert.Equal("text=some words;html=<b>bold</b>;url=https://example.com/a", probe.Dropped);
        Assert.Equal(DragActions.Copy, host.Window.TestHooks.DropResult);
    }

    [Fact]
    public void ADragTheHandlerDoesNotCancelIsRefused()
    {
        var probe = new DropProbe { Answer = null };
        using var host = Open(probe);
        host.Step(0);
        var data = new DragData { Text = "x" };
        Over(host, data, DragActions.Copy, "zone", out var x, out var y);
        Assert.Equal(DragActions.None, host.Window.TestHooks.DragAnswer);
        host.Window.TestHooks.Drop(x, y);
        Pump(host);
        Assert.DoesNotContain(probe.Log, l => l.StartsWith("drop", StringComparison.Ordinal));
        Assert.Equal(DragActions.None, host.Window.TestHooks.DropResult);
    }

    [Theory]
    [InlineData(DragEffects.Move, DragActions.Copy | DragActions.Move, DragActions.Move)]
    [InlineData(DragEffects.Link, DragActions.Copy | DragActions.Link, DragActions.Link)]
    [InlineData(DragEffects.Link, DragActions.Copy | DragActions.Move, DragActions.None)]
    [InlineData(DragEffects.None, DragActions.Copy, DragActions.None)]
    public void TheDropEffectIsWhatTheSystemIsTold(DragEffects effect, DragActions allowed, DragActions expected)
    {
        var probe = new DropProbe { Answer = effect };
        using var host = Open(probe);
        host.Step(0);
        Over(host, new DragData { Text = "x" }, allowed, "zone", out var x, out var y);
        Assert.Equal(expected, host.Window.TestHooks.DragAnswer);
        host.Window.TestHooks.Drop(x, y);
        Pump(host);
        Assert.Equal(expected, host.Window.TestHooks.DropResult);
    }

    [Fact]
    public void AnUnhandledDropDoesNothingAndAnAppThatWantsFilesGetsThePaths()
    {
        var path = File("a.bin", "x");
        var probe = new DropProbe();
        using var host = Open(probe);
        host.Step(0);
        var data = new DragData();
        data.Files.Add(path);
        Over(host, data, DragActions.Copy, "plain", out var x, out var y);
        Assert.Equal(DragActions.None, host.Window.TestHooks.DragAnswer);
        host.Window.TestHooks.Drop(x, y);
        Pump(host);
        Assert.Equal(DragActions.None, host.Window.TestHooks.DropResult);

        var got = new List<string>();
        host.Window.TestHooks.DragEnter(data, DragActions.Copy, x, y);
        Pump(host);
        Assert.Equal(DragActions.None, host.Window.TestHooks.DragAnswer);
        host.Window.TestHooks.DragLeave();
        Pump(host);
        host.MainWindow.FilesDropped += paths => got.AddRange(paths);
        Over(host, data, DragActions.Copy, "plain", out x, out y);
        Assert.Equal(DragActions.Copy, host.Window.TestHooks.DragAnswer);
        host.Window.TestHooks.Drop(x, y);
        Pump(host);
        Assert.Equal([path], got);
        Assert.Equal(DragActions.Copy, host.Window.TestHooks.DropResult);
    }

    [Fact]
    public void TurningAcceptanceOffLeavesTheWindowAbleToAccept()
    {
        using var host = Open(new DropProbe());
        Assert.True(host.MainWindow.CanAcceptDrops);
        host.MainWindow.SetAcceptDrops(false);
        Assert.True(host.MainWindow.CanAcceptDrops);
    }

    [Fact]
    public void LeavingTellsThePageAndDropsNothing()
    {
        var probe = new DropProbe();
        using var host = Open(probe);
        host.Step(0);
        Over(host, new DragData { Text = "x" }, DragActions.Copy, "zone", out _, out _);
        host.Window.TestHooks.DragLeave();
        Pump(host);
        Assert.Contains("dragleave", probe.Log);
        Assert.DoesNotContain(probe.Log, l => l.StartsWith("drop", StringComparison.Ordinal));
    }

    [Fact]
    public void ADragPastTheWindowEdgeBecomesTheSystemsDragAndDragEndReportsTheAction()
    {
        var path = File("out.txt", "payload");
        var probe = new DropProbe { ItemPath = path };
        using var host = Open(probe);
        host.Step(0);
        var (sx, sy) = Center(host, "item");
        var inj = host.Platform.Injector;
        var w = host.Window.Id;
        inj.PointerMove(w, sx, sy);
        inj.PointerButton(w, MouseButton.Left, true);
        host.Step(0);
        for (var i = 1; i <= 6; i++)
        {
            inj.PointerMove(w, sx + (i * 10), sy + (i * 5));
            host.Step(0);
        }

        Assert.Null(host.Window.TestHooks.StartedDrag);
        inj.PointerMove(w, 520, sy);
        host.Step(0);
        var started = host.Window.TestHooks.StartedDrag;
        Assert.NotNull(started);
        Assert.Equal("an item", started.Text);
        Assert.Equal([path], started.Files);
        Assert.Equal(DragActions.Copy | DragActions.Move, host.Window.TestHooks.StartedDragAllowed);
        // The system owns the pointer now: a release that still reaches the window does not end the page's drag.
        inj.PointerButton(w, MouseButton.Left, false);
        host.Step(0);
        Assert.DoesNotContain(probe.Log, l => l.StartsWith("dragend", StringComparison.Ordinal));
        host.Window.TestHooks.CompleteDrag(DragActions.Move);
        Pump(host);
        Assert.Contains("dragend:Move", probe.Log);
    }

    [Fact]
    public void ACancelledSystemDragEndsWithNone()
    {
        var path = File("out.txt", "payload");
        var probe = new DropProbe { ItemPath = path };
        using var host = Open(probe);
        host.Step(0);
        var (sx, sy) = Center(host, "item");
        var inj = host.Platform.Injector;
        var w = host.Window.Id;
        inj.PointerMove(w, sx, sy);
        inj.PointerButton(w, MouseButton.Left, true);
        host.Step(0);
        for (var i = 1; i <= 6; i++)
        {
            inj.PointerMove(w, sx + (i * 10), sy);
            host.Step(0);
        }

        inj.PointerMove(w, -5, sy);
        host.Step(0);
        Assert.NotNull(host.Window.TestHooks.StartedDrag);
        host.Window.TestHooks.CompleteDrag(DragActions.None);
        Pump(host);
        Assert.Contains("dragend:None", probe.Log);
    }
}
