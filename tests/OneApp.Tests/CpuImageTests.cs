using OneApp;
using OneRender.Image;
using RecursiveAI.OneGpu;

namespace OneApp.Tests;

/// <summary>Images on the CPU rasterizer path (the one a window uses when there is no GPU device): placement, scaling, clipping and opacity.</summary>
public sealed class CpuImageTests
{
    // 4x2 image: left half red, right half blue.
    private static readonly string Halves = Uri(4, 2, (x, _) => x < 2 ? (255, 0, 0) : (0, 0, 255));

    private static string Uri(int w, int h, Func<int, int, (int R, int G, int B)> color)
    {
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var (r, g, b) = color(x, y);
                var i = ((y * w) + x) * 4;
                px[i] = (byte)r;
                px[i + 1] = (byte)g;
                px[i + 2] = (byte)b;
                px[i + 3] = 255;
            }
        }

        return "data:image/png;base64," + Convert.ToBase64String(new RgbaImage(w, h, px).ToPng());
    }

    private static (int R, int G, int B) At(CapturedFrame f, int x, int y)
    {
        var i = ((y * f.Width) + x) * 4;
        return (f.Rgba[i], f.Rgba[i + 1], f.Rgba[i + 2]);
    }

    private static string Page(string body) => "<body style='margin:0;background:#fff'>" + body + "</body>";

    [Fact]
    public void ImageIsPlacedAndScaledToItsBox()
    {
        var f = PageCapture.Rasterize(Page($"<div style='position:absolute;left:10px;top:6px'><img src=\"{Halves}\" width=\"40\" height=\"20\" style='image-rendering:pixelated;display:block'></div>"), 80, 40);
        Assert.Equal((255, 255, 255), At(f, 5, 20));
        Assert.Equal((255, 0, 0), At(f, 12, 8));
        Assert.Equal((255, 0, 0), At(f, 28, 24));
        Assert.Equal((0, 0, 255), At(f, 32, 8));
        Assert.Equal((0, 0, 255), At(f, 48, 24));
        Assert.Equal((255, 255, 255), At(f, 52, 20));
        Assert.Equal((255, 255, 255), At(f, 30, 30));
    }

    [Fact]
    public void ObjectFitCoverCropsAndBackgroundImageIsDrawn()
    {
        var f = PageCapture.Rasterize(Page(
            $"<img src=\"{Halves}\" style='position:absolute;left:0;top:0;width:20px;height:20px;object-fit:cover;image-rendering:pixelated'>"
            + $"<div style='position:absolute;left:30px;top:0;width:20px;height:20px;background:url({Halves}) 0 0/100% 100%;image-rendering:pixelated'></div>"), 60, 30);
        // cover: 4x2 scaled to 40x20, centred in 20x20: shows source x from 1 to 3, red then blue around the middle.
        Assert.Equal((255, 0, 0), At(f, 4, 10));
        Assert.Equal((0, 0, 255), At(f, 15, 10));
        Assert.Equal((255, 0, 0), At(f, 34, 10));
        Assert.Equal((0, 0, 255), At(f, 46, 10));
    }

    [Fact]
    public void BorderRadiusAndOverflowClipTheImage()
    {
        var f = PageCapture.Rasterize(Page(
            $"<img src=\"{Halves}\" style='position:absolute;left:0;top:0;width:40px;height:40px;border-radius:20px'>"
            + $"<div style='position:absolute;left:50px;top:0;width:20px;height:20px;overflow:hidden'><img src=\"{Halves}\" style='width:80px;height:20px'></div>"), 80, 50);
        Assert.Equal((255, 255, 255), At(f, 1, 1));
        Assert.Equal((255, 0, 0), At(f, 10, 20));
        // The wide image shows only its first 20 px (red) inside the clip.
        Assert.Equal((255, 0, 0), At(f, 60, 10));
        Assert.Equal((255, 255, 255), At(f, 75, 10));
    }

    [Fact]
    public void OpacityBlendsTheImageOverTheBackground()
    {
        var f = PageCapture.Rasterize(Page($"<img src=\"{Halves}\" style='width:20px;height:20px;opacity:0.5'>"), 30, 30);
        var (r, g, b) = At(f, 3, 10);
        Assert.InRange(r, 250, 255);
        Assert.InRange(g, 123, 132);
        Assert.InRange(b, 123, 132);
    }

    [Fact]
    public void SvgImageIsDrawnAtTheDeviceScale()
    {
        const string svg = "data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><rect width='10' height='10' fill='%2300aa00'/></svg>";
        var f = PageCapture.Rasterize(Page($"<img src=\"{svg}\" width=\"10\" height=\"10\">"), 40, 40, 2f);
        Assert.Equal((0, 170, 0), At(f, 18, 18));
        Assert.Equal((255, 255, 255), At(f, 24, 24));
    }

    [Fact]
    public void CpuFrameMatchesTheGpuFrame()
    {
        var html = Page($"<img src=\"{Halves}\" style='position:absolute;left:8px;top:8px;width:48px;height:32px;border-radius:8px;opacity:.8'>");
        CapturedFrame gpu;
        try
        {
            gpu = PageCapture.RenderOnGpu(html, 80, 56);
        }
        catch (GpuException ex)
        {
            Console.WriteLine("skipped: no GPU device: " + ex.Message);
            return;
        }

        var cpu = PageCapture.Rasterize(html, 80, 56);
        Save("image-clipped", gpu, cpu);
        var d = CapturedFrame.Compare(gpu, cpu, 8);
        Console.WriteLine($"image gpu {gpu.Source} vs cpu: max={d.Max} mean={d.Mean:F3} share>8={d.ShareAbove:P3}");
        Assert.True(d.ShareAbove < 0.03, $"share above tolerance {d.ShareAbove}");
    }

    /// <summary>Compares both paths on a page saved by a sample's export (<c>ONEAPP_COMPARE_HTML</c>); a way to look at real pages, skipped otherwise.</summary>
    [Fact]
    public void ExportedPageLooksTheSameOnBothPaths()
    {
        if (Environment.GetEnvironmentVariable("ONEAPP_COMPARE_HTML") is not { Length: > 0 } path)
        {
            return;
        }

        var html = File.ReadAllText(path);
        CapturedFrame gpu;
        try
        {
            gpu = PageCapture.RenderOnGpu(html, 520, 480);
        }
        catch (GpuException ex)
        {
            Console.WriteLine("skipped: no GPU device: " + ex.Message);
            return;
        }

        var cpu = PageCapture.Rasterize(html, 520, 480);
        Save("exported", gpu, cpu);
        var d = CapturedFrame.Compare(gpu, cpu, 8);
        Console.WriteLine($"exported gpu {gpu.Source} vs cpu: max={d.Max} mean={d.Mean:F3} share>8={d.ShareAbove:P3}");
    }

    private static void Save(string name, CapturedFrame gpu, CapturedFrame cpu)
    {
        if (Environment.GetEnvironmentVariable("ONEAPP_CAPTURE_DIR") is { Length: > 0 } dir)
        {
            gpu.SavePng(Path.Combine(dir, name + "-gpu.png"));
            cpu.SavePng(Path.Combine(dir, name + "-cpu.png"));
        }
    }
}
