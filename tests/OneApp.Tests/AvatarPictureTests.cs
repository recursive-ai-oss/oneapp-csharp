using OneApp;

namespace OneApp.Tests;

/// <summary>A round avatar: initials with a picture stacked over them (an absolutely positioned image in a clipped, rounded box).</summary>
public sealed class AvatarPictureTests
{
    // A solid red 8x8 RGB (no alpha channel) PNG, as written by common tools.
    private const string RedRgb = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAIAAABLbSncAAAAEklEQVR4nGP4z8CAFWEXHbQSACj/P8Fu7N9hAAAAAElFTkSuQmCC";

    private static string Page() =>
        "<body style='margin:0;background:#fff'><span style='position:relative;display:inline-flex;width:40px;height:40px;overflow:hidden;border-radius:9999px'>"
        + "<span style='display:flex;width:100%;height:100%;background:#eee'>AB</span>"
        + $"<img src=\"{RedRgb}\" alt='Red picture' style='position:absolute;top:0;left:0;display:block;width:100%;height:100%'>"
        + "<span style='position:absolute;top:0;left:0;box-sizing:border-box;width:100%;height:100%;border:1px solid #ccc;border-radius:9999px'></span></span></body>";

    private static (int R, int G, int B) At(CapturedFrame f, int x, int y) => (f.Rgba[((y * f.Width) + x) * 4], f.Rgba[(((y * f.Width) + x) * 4) + 1], f.Rgba[(((y * f.Width) + x) * 4) + 2]);

    [Fact]
    public void ThePictureCoversTheInitialsOnTheRasterizer() => Assert.Equal((255, 0, 0), At(PageCapture.Rasterize(Page(), 60, 60), 20, 20));

    [Fact]
    public void ThePictureCoversTheInitialsOnTheGpu()
    {
        using var host = AppHost.Create(new AppOptions(Page()) { Backend = OnePlatform.PlatformBackendKind.Headless, UseGpu = true, Width = 60, Height = 60 });
        host.Step(0);
        Assert.SkipWhen(host.GpuUnavailable is not null, "no GPU");
        Assert.Equal((255, 0, 0), At(host.MainWindow.CaptureGpu(), 20, 20));
    }
}
