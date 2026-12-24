using OneRender.Image;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>A canvas the host supplies bitmaps for paints them in a window, follows changes of the pixels, and is empty without a source.</summary>
public sealed class CanvasTests
{
    private const string Page = "<html><body style='margin:0'><canvas id=c width=40 height=20 style='display:block'></canvas></body></html>";

    // A source with one bitmap: a solid colour at the canvas's size.
    private sealed class Bitmaps(byte r, byte g, byte b, int handle = 7) : IImageSource, IImageResolver
    {
        public byte[] Rgba { get; private set; } = Solid(r, g, b);

        public int Asked { get; private set; }

        public static byte[] Solid(byte r, byte g, byte b)
        {
            var px = new byte[40 * 20 * 4];
            for (var i = 0; i < px.Length; i += 4)
            {
                (px[i], px[i + 1], px[i + 2], px[i + 3]) = (r, g, b, 255);
            }

            return px;
        }

        public void Set(byte r, byte g, byte b) => Rgba = Solid(r, g, b);

        public bool TryGetImage(string address, out ImageInfo image)
        {
            image = default;
            return false;
        }

        public bool TryGetCanvas(Node element, out ImageInfo image)
        {
            Asked++;
            image = new ImageInfo(new ImageHandle(handle), 40, 20);
            return true;
        }

        public RgbaImage? Resolve(ImageHandle asked) => asked.Value == handle ? new RgbaImage(40, 20, Rgba) : null;
    }

    private static AppHost Open(IImageSource? app)
    {
        var options = new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 60, Height = 40, ImageSource = app };
        return AppHost.Create(options);
    }

    private static (byte R, byte G, byte B, byte A) Pixel(CapturedFrame f, int x, int y)
    {
        var i = (y * f.Width + x) * 4;
        return (f.Rgba[i], f.Rgba[i + 1], f.Rgba[i + 2], f.Rgba[i + 3]);
    }

    private static void Save(CapturedFrame frame, string name)
    {
        if (Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            frame.SavePng(Path.Combine(dir, name));
        }
    }

    [Fact]
    public void ACanvasShowsTheHostsBitmapAndTheNextFrameShowsChangedPixels()
    {
        var bitmaps = new Bitmaps(255, 0, 0);
        using var host = Open(bitmaps);
        host.Step(0);
        var first = host.MainWindow.CaptureRasterized();
        Save(first, "canvas-red.png");
        Assert.Equal((255, 0, 0, 255), Pixel(first, 20, 10));
        Assert.True(bitmaps.Asked > 0);

        bitmaps.Set(0, 0, 255);
        host.MainWindow.InvalidateImage(new ImageHandle(7));
        host.Step(0);
        var second = host.MainWindow.CaptureRasterized();
        Save(second, "canvas-blue.png");
        Assert.Equal((0, 0, 255, 255), Pixel(second, 20, 10));
        Assert.Equal(1, host.MainWindow.PageCreations);
    }

    [Fact]
    public void TheGpuDrawsTheBitmapAndTheChangedPixels()
    {
        var bitmaps = new Bitmaps(255, 0, 0);
        using var host = AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = true, Width = 60, Height = 40, ImageSource = bitmaps });
        Assert.SkipWhen(host.GpuUnavailable is not null, "no GPU device: " + host.GpuUnavailable);
        host.Step(0);
        var first = host.MainWindow.CaptureGpu();
        Save(first, "canvas-gpu-red.png");
        Assert.True(Pixel(first, 20, 10).R > 240 && Pixel(first, 20, 10).B < 15);

        bitmaps.Set(0, 0, 255);
        host.MainWindow.InvalidateImage(new ImageHandle(7));
        host.Step(0);
        var second = host.MainWindow.CaptureGpu();
        Save(second, "canvas-gpu-blue.png");
        Assert.True(Pixel(second, 20, 10).B > 240 && Pixel(second, 20, 10).R < 15);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(0x4000_0000)]
    [InlineData(0x4000_0005)]
    [InlineData(int.MaxValue)]
    public void InAWindowOfComponentsTheHostsImageShowsWhateverItsHandle(int handle)
    {
        var options = new AppOptions(new CanvasStage()) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 240, Height = 120, ImageSource = new Bitmaps(255, 0, 0, handle) };
        using var host = AppHost.Create(options);
        host.Step(0);
        host.Step(0);
        Assert.Equal((255, 0, 0, 255), Pixel(host.MainWindow.CaptureRasterized(), 5, 5));
    }

    [Fact]
    public void TheWindowsSourceWinsOverTheApps()
    {
        using var host = Open(new Bitmaps(255, 0, 0));
        var other = host.OpenWindow(new AppWindowOptions(Page) { Width = 60, Height = 40, ImageSource = new Bitmaps(0, 255, 0) });
        host.Step(0);
        Assert.Equal((255, 0, 0, 255), Pixel(host.MainWindow.CaptureRasterized(), 20, 10));
        Assert.Equal((0, 255, 0, 255), Pixel(other.CaptureRasterized(), 20, 10));
    }

    [Fact]
    public void WithoutASourceTheCanvasIsTransparentAndNothingThrows()
    {
        using var host = Open(null);
        host.Step(0);
        host.MainWindow.InvalidateImage(new ImageHandle(7));
        host.Step(0);
        Assert.Equal((255, 255, 255, 255), Pixel(host.MainWindow.CaptureRasterized(), 20, 10));
    }

    [Fact]
    public void ASourceThatCannotResolvePixelsShowsAnEmptyCanvas()
    {
        using var host = Open(new NoPixels());
        host.Step(0);
        Assert.Equal((255, 255, 255, 255), Pixel(host.MainWindow.CaptureRasterized(), 20, 10));
    }

    private sealed class NoPixels : IImageSource
    {
        public bool TryGetImage(string address, out ImageInfo image)
        {
            image = default;
            return false;
        }

        public bool TryGetCanvas(Node element, out ImageInfo image)
        {
            image = new ImageInfo(new ImageHandle(1), 40, 20);
            return true;
        }
    }

    [Fact]
    public void TheOptionsCopiesCarryTheSource()
    {
        var source = new Bitmaps(1, 2, 3);
        Assert.Same(source, new AppOptions(new AppOptions("<p>x</p>") { ImageSource = source }).ImageSource);
        Assert.Same(source, new AppWindowOptions(new AppWindowOptions("<p>x</p>") { ImageSource = source }).ImageSource);
    }
}
