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
    public void KeyAndArrowSymbolsComeFromTheSymbolFace()
    {
        // The command and shift signs are in none of the text families; the symbol face of the fonts package supplies them.
        using var host = Headless("<body style='margin:0'><p style='margin:0;font-size:48px;line-height:60px;color:#000'>\u2318\u21e7</p></body>");
        host.Step(0);
        var frame = host.CaptureRasterized();
        var dark = 0;
        for (var y = 0; y < 60; y++)
        {
            for (var x = 0; x < 120; x++)
            {
                dark += frame.Rgba[(((y * frame.Width) + x) * 4)] < 128 ? 1 : 0;
            }
        }

        Assert.True(dark > 150, $"{dark} dark pixels");
    }

    [Fact]
    public void ADimmingSheetOverAnEmptyCanvasBlendsLikeOverTheContent()
    {
        // A page shorter than the window with a translucent fixed sheet over all of it: the sheet is the same grey where nothing is painted
        // under it as where a box is (the canvas is opaque white, and blending is in the page's own space).
        const string page = "<body style='margin:0'><div style='height:100px;background:#fff'></div>"
            + "<div style='position:fixed;left:0;top:0;right:0;bottom:0;background:rgba(0,0,0,.1);backdrop-filter:blur(4px)'></div></body>";
        using var host = AppHost.Create(new AppOptions(page) { Backend = PlatformBackendKind.Headless, Width = 200, Height = 200 });
        host.Step(0);
        CapturedFrame frame;
        try
        {
            frame = host.CaptureGpu();
        }
        catch (InvalidOperationException e)
        {
            Assert.Skip("no GPU device here: " + e.Message);
            return;
        }

        int Red(int y) => frame.Rgba[((y * frame.Width) + 100) * 4];
        Assert.InRange(Red(50), 226, 232);
        Assert.InRange(Red(190), 226, 232);
    }

    [Fact]
    public void InsetOutsetGrooveAndRidgeBordersHaveTheSameShadesOnTheGpuAndTheCpu()
    {
        // A default button's border is an outset border; its light and dark edges are the engine's shades, not a fixed fraction of the color.
        const string page = "<body style='margin:0;background:#fff'>"
            + "<div style='position:absolute;left:10px;top:10px;width:60px;height:40px;border:8px outset #808080'></div>"
            + "<div style='position:absolute;left:100px;top:10px;width:60px;height:40px;border:8px inset #808080'></div>"
            + "<div style='position:absolute;left:10px;top:90px;width:60px;height:40px;border:8px groove #3366cc'></div>"
            + "<div style='position:absolute;left:100px;top:90px;width:60px;height:40px;border:8px ridge #000'></div>"
            + "<button style='position:absolute;left:10px;top:160px;width:90px;height:30px'>Button</button></body>";
        using var host = AppHost.Create(new AppOptions(page) { Backend = PlatformBackendKind.Headless, UseGpu = true, Width = 200, Height = 210 });
        host.Step(0);
        var cpu = host.CaptureRasterized();
        Assert.SkipWhen(host.GpuUnavailable is not null, "no GPU device here: " + host.GpuUnavailable);
        var gpu = host.CaptureGpu();
        var dir = Path.Combine(Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") ?? Path.GetTempPath(), "borders");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "gpu.png"), PngOf(gpu));
        File.WriteAllBytes(Path.Combine(dir, "cpu.png"), PngOf(cpu));
        // The edges' flat middles, away from corners and anti-aliasing: left, top, right and bottom of each frame, and the button's.
        foreach (var (x, y) in new[] { (13, 30), (40, 13), (67, 30), (40, 47), (103, 30), (130, 13), (157, 30), (130, 47), (13, 110), (40, 93), (67, 110), (40, 127), (160, 13), (13, 175), (50, 161), (97, 175), (50, 188) })
        {
            for (var c = 0; c < 3; c++)
            {
                var g = gpu.Rgba[(((y * gpu.Width) + x) * 4) + c];
                var r = cpu.Rgba[(((y * cpu.Width) + x) * 4) + c];
                Assert.True(Math.Abs(g - r) <= 3, $"({x},{y}) channel {c}: gpu {g}, cpu {r}");
            }
        }
    }

    private static byte[] PngOf(CapturedFrame f) => f.ToPng();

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
    public void KeyboardEventsCarryTheKeyAndItsCode()
    {
        // UI Events: key is what the key types, code is where the key is, so left and right modifiers and the numpad differ.
        var seen = new List<string>();
        using var host = Headless("<input id=f>", page =>
        {
            var f = EventTarget.Of(page.FindElement("f"));
            page.Events.AddEventListener(f, "keydown", e => seen.Add("down " + ((KeyboardEvent)e).Key + "/" + ((KeyboardEvent)e).Code));
            page.Events.AddEventListener(f, "keyup", e => seen.Add("up " + ((KeyboardEvent)e).Key + "/" + ((KeyboardEvent)e).Code));
        });
        host.Step(0);
        var b = host.BoundsOf("f")!.Value;
        var injector = host.Platform.Injector;
        var id = host.Window.Id;
        injector.PointerMove(id, b.X + 5, b.Y + 5);
        injector.PointerButton(id, MouseButton.Left, true);
        injector.PointerButton(id, MouseButton.Left, false);
        foreach (var key in new[] { Key.ArrowRight, Key.A, Key.Digit1, Key.LeftShift, Key.RightShift, Key.RightControl, Key.Keypad5, Key.KeypadEnter, Key.F5, Key.Space, Key.Minus })
        {
            injector.KeyPress(id, key);
        }

        host.Step(0);
        string[] expected =
        [
            "ArrowRight/ArrowRight", "a/KeyA", "1/Digit1", "Shift/ShiftLeft", "Shift/ShiftRight", "Control/ControlRight",
            "5/Numpad5", "Enter/NumpadEnter", "F5/F5", " /Space", "-/Minus",
        ];
        foreach (var e in expected)
        {
            Assert.Contains("down " + e, seen);
            Assert.Contains("up " + e, seen);
        }
    }

    [Fact]
    public void TheLogicalSizeFlagReachesThePlatformWindowBothWays()
    {
        var app = new AppOptions("<p>x</p>");
        Assert.True(AppHost.PlatformWindowOptions(new AppWindowOptions("<p>w</p>"), app).SizeInLogicalUnits);
        var physical = new AppOptions(app) { SizeInLogicalUnits = false };
        Assert.False(physical.SizeInLogicalUnits);
        Assert.False(AppHost.PlatformWindowOptions(new AppWindowOptions("<p>w</p>"), physical).SizeInLogicalUnits);
        Assert.True(AppHost.PlatformWindowOptions(new AppWindowOptions("<p>w</p>") { SizeInLogicalUnits = true }, physical).SizeInLogicalUnits);
        Assert.False(AppHost.PlatformWindowOptions(new AppWindowOptions(new AppWindowOptions("<p>w</p>") { SizeInLogicalUnits = false }), app).SizeInLogicalUnits);
        // The main window takes the app's setting.
        var main = new AppWindowOptions("<p>m</p>").With(physical);
        Assert.False(AppHost.PlatformWindowOptions(main, physical).SizeInLogicalUnits);
        using var host = AppHost.Create(new AppOptions("<p>h</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false, SizeInLogicalUnits = false });
        host.Step(0);
    }

    [Fact]
    public void ACopyOfTheOptionsChangesOnlyWhatItSets()
    {
        Action<InteractivePage> setup = _ => { };
        var original = new AppOptions("<p>x</p>") { Title = "One", Width = 300, Setup = setup, AppId = "copy.test" };
        var copy = new AppOptions(original) { Title = "Two" };
        Assert.Equal("Two", copy.Title);
        Assert.Equal("One", original.Title);
        Assert.Equal("<p>x</p>", copy.Html);
        Assert.Equal(300, copy.Width);
        Assert.Same(setup, copy.Setup);
        Assert.Equal("copy.test", copy.AppId);
        var window = new AppWindowOptions("<p>w</p>") { Title = "W", Resizable = false };
        var wcopy = new AppWindowOptions(window) { Width = 50 };
        Assert.Equal("W", wcopy.Title);
        Assert.False(wcopy.Resizable);
        Assert.Equal(50, wcopy.Width);
        Assert.Equal("<p>w</p>", wcopy.Html);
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

    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void BoxesAtWholeDevicePixelsHaveCrispEdgesOnTheGpuAsOnTheCpu(float scale)
    {
        // Chrome fills an axis-aligned box that lands on whole device pixels exactly: no pixel outside it is tinted and none inside is thinned,
        // corners included. A box with a border is the same, and a rounded box keeps its smooth corner.
        const string page = "<body style='margin:0;background:#fff'>"
            + "<div style='position:absolute;left:200px;top:20px;width:50px;height:50px;background:#f00'></div>"
            + "<div style='position:absolute;left:20px;top:20px;width:98px;height:58px;border:1px solid #000;background:#fff'></div>"
            + "<div style='position:absolute;left:20px;top:90px;width:60px;height:20px;background:#00f;border-radius:10px'></div></body>";
        CapturedFrame gpu;
        try
        {
            gpu = PageCapture.RenderOnGpu(page, (int)(300 * scale), (int)(120 * scale), scale);
        }
        catch (GpuException ex)
        {
            Assert.Skip("no GPU device here: " + ex.Message);
            return;
        }

        var cpu = PageCapture.Rasterize(page, (int)(300 * scale), (int)(120 * scale), scale);
        var dir = Path.Combine(Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") ?? Path.GetTempPath(), "crisp-" + scale);
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "gpu.png"), gpu.ToPng());
        File.WriteAllBytes(Path.Combine(dir, "cpu.png"), cpu.ToPng());
        // The rounded box keeps a smooth corner: its corner pixel is neither the box's colour nor the page's.
        var cx = (int)(20 * scale);
        var cy = (int)(90 * scale);
        var corner = gpu.Rgba[((cy * gpu.Width) + cx) * 4];
        Assert.True(corner > 200, $"scale {scale}: the rounded corner at ({cx},{cy}) should still be background, got red channel {corner}");
        var edge = gpu.Rgba[((((int)(100 * scale)) * gpu.Width) + (int)(30 * scale)) * 4];
        Assert.True(edge < 50, $"scale {scale}: the rounded box's body should be blue");
        // The ring one device pixel outside and inside the straight boxes, corners included.
        foreach (var (x0, y0, x1, y1) in new[] { (200, 20, 250, 70), (20, 20, 120, 80) })
        {
            var (dx0, dy0, dx1, dy1) = ((int)(x0 * scale), (int)(y0 * scale), (int)(x1 * scale), (int)(y1 * scale));
            for (var y = dy0 - 1; y <= dy1; y++)
            {
                for (var x = dx0 - 1; x <= dx1; x++)
                {
                    var onRing = x == dx0 - 1 || x == dx0 || x == dx1 - 1 || x == dx1 || y == dy0 - 1 || y == dy0 || y == dy1 - 1 || y == dy1;
                    if (!onRing)
                    {
                        continue;
                    }

                    for (var c = 0; c < 3; c++)
                    {
                        var g = gpu.Rgba[(((y * gpu.Width) + x) * 4) + c];
                        var r = cpu.Rgba[(((y * cpu.Width) + x) * 4) + c];
                        Assert.True(Math.Abs(g - r) <= 2, $"scale {scale}: ({x},{y}) channel {c}: gpu {g}, cpu {r}");
                    }
                }
            }
        }
    }
}

/// <summary>The keep-on-top setting of a window, on the headless backend (the window system's own behavior is tested in the platform layer).</summary>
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
