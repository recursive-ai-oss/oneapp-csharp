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
