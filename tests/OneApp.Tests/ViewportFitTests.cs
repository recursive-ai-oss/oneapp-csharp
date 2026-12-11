using OneApp.Accessibility;
using OnePlatform;
using OnePlatform.Accessibility;

namespace OneApp.Tests;

/// <summary>
/// A page on a phone lays out inside the area the system bars leave (<c>viewport-fit=auto</c>) or under them (<c>cover</c>): where its boxes are,
/// what a touch at a box hits, what the capture shows behind the bars, and which custom properties the page gets.
/// </summary>
public sealed class ViewportFitTests
{
    private const string Page = "<html style=\"background:#102030\"><head>{0}</head><body style=\"margin:0\"><div id=\"bar\" style=\"height:60px;background:#ff0000\">x</div>"
        + "<button id=\"b\" style=\"display:block;width:100px;height:40px\">go</button></body></html>";

    private static AppHost Open(string meta = "", ViewportFit fit = ViewportFit.Auto)
    {
        var host = AppHost.Create(new AppOptions(Page.Replace("{0}", meta, StringComparison.Ordinal)) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, ViewportFit = fit });
        host.Platform.Injector.SafeAreaChanged(host.Window.Id, new EdgeInsets(10, 24, 6, 32));
        host.Step(0);
        host.Step(0);
        return host;
    }

    private static (byte R, byte G, byte B) Pixel(CapturedFrame f, int x, int y)
    {
        var i = ((y * f.Width) + x) * 4;
        return (f.Rgba[i], f.Rgba[i + 1], f.Rgba[i + 2]);
    }

    [Fact]
    public void ByDefaultThePageLaysOutInsideTheSafeAreaAndTheCanvasShowsBehindTheBars()
    {
        using var host = Open();
        var frame = host.CaptureRasterized();
        Assert.Equal((400, 300), (frame.Width, frame.Height));
        Assert.Equal(((byte)16, (byte)32, (byte)48), Pixel(frame, 200, 5));      // under the status bar: the page's canvas
        Assert.Equal(((byte)16, (byte)32, (byte)48), Pixel(frame, 3, 100));      // beside the left inset
        Assert.Equal(((byte)16, (byte)32, (byte)48), Pixel(frame, 200, 295));    // under the gesture area
        Assert.Equal(((byte)255, (byte)0, (byte)0), Pixel(frame, 200, 24 + 5));  // the first box starts below the inset
        Assert.Equal(((byte)255, (byte)0, (byte)0), Pixel(frame, 10 + 2, 24 + 5));
        Assert.Equal((384, 244), (host.MainWindow.Screen.Size.Width, host.MainWindow.Screen.Size.Height));
    }

    [Fact]
    public void AccessibilityBoundsAreInWindowPixelsSoATapAtAnElementsCentreHitsIt()
    {
        // A screen reader or a UI-test driver taps the centre of the frame it reads, so the frame must include the inset the page sits behind.
        using var host = Open();
        using var hub = new PlatformAccessibility(host, AccessibilityMode.On, "Insets", requireSupport: false);
        hub.Attach(host.MainWindow);
        var provider = hub.ProviderOf(host.MainWindow)!;
        host.Step(0);
        AccessibleNode? Find(int id)
        {
            var n = provider.GetNode(id)!;
            return n.Role == AccessibleRole.Button && n.Name == "go" ? n : n.Children.Select(Find).FirstOrDefault(x => x is not null);
        }

        var button = Find(provider.RootId);
        Assert.NotNull(button);
        // The button is CSS (0, 60), 100 by 40, in a page whose origin is window (10, 24).
        Assert.Equal((10, 84, 100, 40), ((int)button.Bounds.X, (int)button.Bounds.Y, (int)button.Bounds.Width, (int)button.Bounds.Height));
    }

    [Fact]
    public void ATouchLandsOnTheBoxItIsOver()
    {
        using var host = Open();
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        var hits = new List<string?>();
        host.Page!.Events.AddEventListener(OneRender.Interaction.EventTarget.Window, "click", e => hits.Add(e.Target.IsElement ? host.Page!.GetAttribute(e.Target.Node, "id") : null));
        // The red box is CSS (0, 0) to (384, 60) in the page, so window (10, 24) to (394, 84); the button follows it.
        inj.TouchDown(id, 1, 50, 100);
        inj.TouchUp(id, 1, 50, 100);
        host.Step(0);
        Assert.Equal(["b"], hits);
        inj.TouchDown(id, 1, 50, 70);
        inj.TouchUp(id, 1, 50, 70);
        host.Step(0);
        Assert.Equal(["b", "bar"], hits);
        inj.TouchDown(id, 1, 50, 10); // under the status bar: the page is not there
        inj.TouchUp(id, 1, 50, 10);
        host.Step(0);
        Assert.Equal(2, hits.Count);
    }

    [Fact]
    public void TheGpuPlacesThePageAndFillsBehindTheBarsLikeTheRasterizer()
    {
        using var host = AppHost.Create(new AppOptions(Page.Replace("{0}", "", StringComparison.Ordinal)) { Backend = PlatformBackendKind.Headless, UseGpu = true, Width = 400, Height = 300 });
        host.Platform.Injector.SafeAreaChanged(host.Window.Id, new EdgeInsets(10, 24, 6, 32));
        host.Step(0);
        host.Step(0);
        Assert.SkipWhen(host.GpuUnavailable is not null, "no GPU device here: " + host.GpuUnavailable);
        var frame = host.MainWindow.CaptureGpu();
        Assert.Equal((400, 300), (frame.Width, frame.Height));
        Assert.Equal(((byte)16, (byte)32, (byte)48), Pixel(frame, 200, 5));
        Assert.Equal(((byte)16, (byte)32, (byte)48), Pixel(frame, 200, 295));
        Assert.Equal(((byte)255, (byte)0, (byte)0), Pixel(frame, 200, 24 + 5));
        Assert.Equal(((byte)16, (byte)32, (byte)48), Pixel(frame, 3, 100));
    }

    private const string EnvPage = "<html><head><meta name=\"viewport\" content=\"viewport-fit={0}\"></head><body style=\"margin:0\">"
        + "<div id=\"pad\" style=\"padding: env(safe-area-inset-top, 0px) env(safe-area-inset-right, 0px) 0 env(safe-area-inset-left, 0px)\"><span id=\"t\">hello</span></div></body></html>";

    private static AppHost OpenEnv(string fit)
    {
        var host = AppHost.Create(new AppOptions(EnvPage.Replace("{0}", fit, StringComparison.Ordinal)) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
        host.Step(0);
        return host;
    }

    [Fact]
    public void ACoverPageReadsTheInsetsThroughEnvAndFollowsTheirChanges()
    {
        using var host = OpenEnv("cover");
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        Assert.Equal(0f, host.BoundsOf("t")!.Value.Y, 0.5f);
        inj.SafeAreaChanged(id, new EdgeInsets(10, 24, 6, 32));
        host.Step(0);
        var (x, y) = (host.BoundsOf("t")!.Value.X, host.BoundsOf("t")!.Value.Y);
        Assert.Equal((10f, 24f), (x, y));
        inj.SafeAreaChanged(id, new EdgeInsets(0, 40, 0, 0)); // rotation or a taller cut-out
        host.Step(0);
        Assert.Equal((0f, 40f), (host.BoundsOf("t")!.Value.X, host.BoundsOf("t")!.Value.Y));
        inj.SafeAreaChanged(id, new EdgeInsets(0, 0, 0, 0));
        host.Step(0);
        Assert.Equal(0f, host.BoundsOf("t")!.Value.Y, 0.5f);
    }

    [Fact]
    public void AnAutoPageSeesZeroInsetsBecauseItIsAlreadyInsideThem()
    {
        using var host = OpenEnv("auto");
        host.Platform.Injector.SafeAreaChanged(host.Window.Id, new EdgeInsets(10, 24, 6, 32));
        host.Step(0);
        var b = host.BoundsOf("t")!.Value;
        Assert.Equal((10f, 24f), (b.X, b.Y)); // the window's offset, not env() padding on top of it
    }

    [Fact]
    public void CoverFillsTheWindow()
    {
        using var host = Open(fit: ViewportFit.Cover);
        var frame = host.CaptureRasterized();
        Assert.Equal(((byte)255, (byte)0, (byte)0), Pixel(frame, 200, 5));
        Assert.Equal((400, 300), (host.MainWindow.Screen.Size.Width, host.MainWindow.Screen.Size.Height));
    }

    [Theory]
    [InlineData("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1, viewport-fit=cover\">", true)]
    [InlineData("<meta name=\"viewport\" content=\"width=device-width, viewport-fit=auto\">", false)]
    [InlineData("<meta name=\"viewport\" content=\"width=device-width\">", false)]
    public void TheViewportTagDecides(string meta, bool cover)
    {
        // The tag wins over the option in both directions.
        foreach (var fit in new[] { ViewportFit.Auto, ViewportFit.Cover })
        {
            using var host = Open(meta, fit);
            Assert.Equal(cover ? 300 : 244, host.MainWindow.Screen.Size.Height);
        }
    }

    [Fact]
    public void AWindowWithoutInsetsIsUnchanged()
    {
        using var host = AppHost.Create(new AppOptions(Page.Replace("{0}", "", StringComparison.Ordinal)) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
        host.Step(0);
        Assert.Equal((400, 300), (host.MainWindow.Screen.Size.Width, host.MainWindow.Screen.Size.Height));
        Assert.Equal(((byte)255, (byte)0, (byte)0), Pixel(host.CaptureRasterized(), 1, 1));
    }
}
