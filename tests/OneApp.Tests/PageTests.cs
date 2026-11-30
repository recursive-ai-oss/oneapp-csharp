using System.Reflection;
using OneApp;
using OnePlatform;
using OneRender.Interaction;
using OneRender.Tree;
using RecursiveAI.OneGpu;

namespace OneApp.Tests;

public sealed class PageTests
{
    private static string SamplePage()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Page.html")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static AppHost Headless(string html, Action<InteractivePage>? setup = null) =>
        AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, Setup = setup });

    [Fact]
    public void ClickAndTypingReachThePage()
    {
        var clicks = 0;
        using var host = Headless(SamplePage(), page =>
            page.Events.AddEventListener(EventTarget.Of(page.FindElement("count")), "click", _ => clicks++));
        host.Step(0);
        var injector = host.Platform.Injector;
        var id = host.Window.Id;
        var b = host.BoundsOf("count")!.Value;
        injector.PointerMove(id, b.X + 5, b.Y + 5);
        injector.PointerButton(id, MouseButton.Left, true);
        injector.PointerButton(id, MouseButton.Left, false);
        var field = host.BoundsOf("name")!.Value;
        injector.PointerMove(id, field.X + 10, field.Y + 10);
        injector.PointerButton(id, MouseButton.Left, true);
        injector.PointerButton(id, MouseButton.Left, false);
        injector.Text(id, "Ada");
        host.Step(0);
        Assert.Equal(1, clicks);
        Assert.Equal("Ada", host.TextOf("name"));
    }

    private const string ScrollBox = "<div id=box style='width:200px;height:100px;overflow:auto'><div id=inner style='height:1000px'>x</div></div>";

    [Fact]
    public void DraggingAScrollbarThumbScrollsTheBox()
    {
        using var host = Headless(ScrollBox);
        host.Step(0);
        var injector = host.Platform.Injector;
        var id = host.Window.Id;
        var box = host.BoundsOf("box")!.Value;
        var x = box.X + box.W - 7;
        injector.PointerMove(id, x, box.Y + 30);
        injector.PointerButton(id, MouseButton.Left, true);
        injector.PointerMove(id, x, box.Y + 45);
        injector.PointerMove(id, x, box.Y + 60);
        injector.PointerButton(id, MouseButton.Left, false);
        host.Step(0);

        // A move during the press carries the held button, so the thumb follows the pointer.
        Assert.True(host.Page!.Layout.ScrollTop(host.Page.FindElement("box")) > 100);
    }

    [Fact]
    public void ScrollbarsTakeRoomFromAnOverflowingBoxOnlyUnlessHidden()
    {
        using var classic = Headless(ScrollBox);
        classic.Step(0);
        Assert.Equal(185, classic.BoundsOf("inner")!.Value.W, 0.5);

        using var hidden = AppHost.Create(new AppOptions(ScrollBox) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, Scrollbars = OneRender.Layout.ScrollbarMode.Hidden });
        hidden.Step(0);
        Assert.Equal(200, hidden.BoundsOf("inner")!.Value.W, 0.5);
    }

    [Fact]
    public void ListenerEditsAreDrawnAgain()
    {
        using var host = Headless(SamplePage(), page =>
            page.Events.AddEventListener(EventTarget.Of(page.FindElement("count")), "click", _ =>
                page.SetTextContent(page.FindElement("counter"), "Clicked once")));
        host.Step(0);
        var before = host.CaptureRasterized();
        var b = host.BoundsOf("count")!.Value;
        host.Platform.Injector.PointerMove(host.Window.Id, b.X + 5, b.Y + 5);
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Left, true);
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
        Assert.Equal("Clicked once", host.TextOf("counter"));
        Assert.True(CapturedFrame.Compare(before, host.CaptureRasterized(), 0).ShareAbove > 0);
    }

    [Fact]
    public void ResizeMakesThePageAgain()
    {
        var setups = 0;
        using var host = Headless("<p id=p>hi</p>", _ => setups++);
        host.Step(0);
        Assert.Equal(1, setups);
        host.Window.RequestSize(500, 400);
        host.Step(0);
        Assert.True(setups >= 1);
    }

    [Fact]
    public void KeyThenTextFromOneKeystrokeTypesOnce()
    {
        // Wayland, X11 and Win32 report a printable keystroke as a key event and as the text it produced.
        using var host = Headless("<input id=f>");
        host.Step(0);
        var b = host.BoundsOf("f")!.Value;
        var injector = host.Platform.Injector;
        var id = host.Window.Id;
        injector.PointerMove(id, b.X + 5, b.Y + 5);
        injector.PointerButton(id, MouseButton.Left, true);
        injector.PointerButton(id, MouseButton.Left, false);
        injector.Key(id, Key.A, true);
        injector.Text(id, "a");
        injector.Key(id, Key.A, false);
        host.Step(0);
        Assert.Equal("a", host.TextOf("f"));
    }

    [Fact]
    public void AKeyWithNoTextStillTypes()
    {
        // The harness presses keys without text: the key is the only source of the character.
        using var host = Headless("<input id=f>");
        host.Step(0);
        var b = host.BoundsOf("f")!.Value;
        var injector = host.Platform.Injector;
        var id = host.Window.Id;
        injector.PointerMove(id, b.X + 5, b.Y + 5);
        injector.PointerButton(id, MouseButton.Left, true);
        injector.PointerButton(id, MouseButton.Left, false);
        injector.KeyPress(id, Key.B);
        host.Step(0);
        Assert.Equal("b", host.TextOf("f"));
    }

    [Fact]
    public void ResizeKeepsWhatWasTypedAndTheListeners()
    {
        var clicks = 0;
        using var host = Headless("<input id=f><button id=b>b</button>", page =>
            page.Events.AddEventListener(EventTarget.Of(page.FindElement("b")), "click", _ => clicks++));
        host.Step(0);
        var f = host.BoundsOf("f")!.Value;
        var injector = host.Platform.Injector;
        var id = host.Window.Id;
        injector.PointerMove(id, f.X + 5, f.Y + 5);
        injector.PointerButton(id, MouseButton.Left, true);
        injector.PointerButton(id, MouseButton.Left, false);
        injector.Text(id, "Ada");
        host.Step(0);
        host.Window.RequestSize(500, 400);
        host.Step(0);
        host.Step(0);
        Assert.Equal(1, host.PageCreations);
        Assert.Equal("Ada", host.TextOf("f"));
        var b = host.BoundsOf("b")!.Value;
        injector.PointerMove(id, b.X + 3, b.Y + 3);
        injector.PointerButton(id, MouseButton.Left, true);
        injector.PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void IdlePageDoesNotDraw()
    {
        using var host = Headless("<p>still</p>");
        host.Step(0);
        var creations = host.PageCreations;
        for (var i = 0; i < 5; i++)
        {
            host.Step(1);
        }

        Assert.Equal(creations, host.PageCreations);
        Assert.Equal(0, host.PresentedFrames);
    }

    [Fact]
    public void InlineSvgDrawsOnTheGpuLikeTheRasterizer()
    {
        // Inline SVG has no xmlns (HTML parsing doesn't need one); the GPU path must still read it as an SVG document.
        const string html = "<body style='margin:0;background:#fff'><svg width='48' height='48' viewBox='0 0 24 24' fill='currentColor' style='color:#d00'>"
            + "<circle cx='12' cy='12' r='10'/></svg></body>";
        CapturedFrame gpu;
        try
        {
            gpu = PageCapture.RenderOnGpu(html, 64, 64);
        }
        catch (GpuException ex)
        {
            Console.WriteLine("skipped: no GPU device: " + ex.Message);
            return;
        }

        var raster = PageCapture.Rasterize(html, 64, 64);
        var d = CapturedFrame.Compare(gpu, raster, 8);
        Console.WriteLine($"svg gpu {gpu.Source} vs rasterizer: max={d.Max} mean={d.Mean:F3} share>8={d.ShareAbove:P3}");
        Assert.True(d.ShareAbove < 0.02, $"share above tolerance {d.ShareAbove}");
    }

    [Fact]
    public void GpuFrameMatchesRasterizer()
    {
        CapturedFrame gpu;
        try
        {
            gpu = PageCapture.RenderOnGpu(SamplePage(), 800, 560);
        }
        catch (GpuException ex)
        {
            Console.WriteLine("skipped: no GPU device: " + ex.Message);
            return;
        }

        var raster = PageCapture.Rasterize(SamplePage(), 800, 560);
        if (Environment.GetEnvironmentVariable("ONEAPP_CAPTURE_DIR") is { Length: > 0 } dir)
        {
            gpu.SavePng(Path.Combine(dir, "sample-gpu.png"));
            raster.SavePng(Path.Combine(dir, "sample-rasterizer.png"));
        }

        var d = CapturedFrame.Compare(gpu, raster, 8);
        Console.WriteLine($"gpu {gpu.Source} vs rasterizer: max={d.Max} mean={d.Mean:F3} share>8={d.ShareAbove:P3}");
        Assert.True(d.Mean < 2.0, $"mean difference {d.Mean}");
        Assert.True(d.ShareAbove < 0.05, $"share above tolerance {d.ShareAbove}");
    }
}

/// <summary>The keep-on-top setting of a window, on the headless backend (the window system's own behaviour is tested in the platform layer).</summary>
public sealed class KeepAboveWindowTests
{
    private static AppHost Open(AppOptions? options = null) =>
        AppHost.Create(options ?? new AppOptions("<p>still</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false });

    [Fact]
    public void TheSettingIsHeldAndReadBack()
    {
        using var host = Open();
        host.Step(0);
        var window = host.MainWindow;
        Assert.True(window.CanKeepAbove);
        Assert.False(window.KeepAbove);
        window.KeepAbove = true;
        Assert.True(window.KeepAbove);
        Assert.True(window.Window.KeepAbove);
        window.KeepAbove = false;
        Assert.False(window.KeepAbove);
    }

    [Fact]
    public void TheOptionAsksOnOpeningTheWindowAndOtherWindowsAreLeftAlone()
    {
        using var host = Open(new AppOptions("<p>main</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false, KeepAbove = true });
        var dialog = host.OpenWindow(new AppWindowOptions("<p>dialog</p>") { Parent = host.MainWindow });
        var pinned = host.OpenWindow(new AppWindowOptions("<p>pinned</p>") { KeepAbove = true });
        host.Step(0);
        Assert.True(host.MainWindow.KeepAbove);
        Assert.False(dialog.KeepAbove);
        Assert.True(pinned.KeepAbove);
    }

    [Fact]
    public void ASettingOnAClosedWindowThrows()
    {
        using var host = Open();
        var other = host.OpenWindow(new AppWindowOptions("<p>other</p>"));
        other.Close();
        Assert.False(other.CanKeepAbove);
        Assert.Throws<ObjectDisposedException>(() => other.KeepAbove = true);
    }
}
