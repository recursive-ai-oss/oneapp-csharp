using System.Text;
using OneApp.Rendering;

namespace OneApp.Tests;

public sealed class DataUriTests
{
    private const string Svg = "<svg xmlns='http://www.w3.org/2000/svg' width='48' height='24'><rect width='48' height='24' fill='%23c4b5fd'/></svg>";

    [Fact]
    public void PercentEncodedTextIsDecoded()
    {
        Assert.True(DataUri.TryDecode("data:image/svg+xml;utf8," + Svg, out var bytes));
        Assert.Contains("fill='#c4b5fd'", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void Base64IsDecoded()
    {
        var url = "data:image/svg+xml;base64," + Convert.ToBase64String("<svg/>"u8);
        Assert.True(DataUri.TryDecode(url, out var bytes));
        Assert.Equal("<svg/>", Encoding.UTF8.GetString(bytes));
    }

    [Theory]
    [InlineData("data:image/png")]
    [InlineData("data:text/plain,%zz")]
    [InlineData("data:text/plain,abc%2")]
    [InlineData("data:image/png;base64,@@@@")]
    [InlineData("https://example.org/a.png")]
    public void MalformedAddressesGiveNothing(string url) => Assert.False(DataUri.TryDecode(url, out _));

    [Fact]
    public void AnImageInADataUrlDrawsWithoutTheAppRegisteringIt()
    {
        var page = "<body style='margin:0;background:#fff'><img width='48' height='24' src=\"data:image/svg+xml;utf8," + Svg + "\"></body>";
        using var host = AppHost.Create(new AppOptions(page) { Backend = OnePlatform.PlatformBackendKind.Headless, Width = 100, Height = 50 });
        host.Step(0);
        CapturedFrame frame;
        try
        {
            // Page images are drawn by the GPU path; the CPU rasterizer used by the rasterized capture does not draw them.
            frame = host.CaptureGpu();
        }
        catch (InvalidOperationException e)
        {
            Assert.Skip("no GPU device here: " + e.Message);
            return;
        }

        var i = ((10 * frame.Width) + 10) * 4;

        // The rectangle is #c4b5fd, not the white page.
        Assert.True(frame.Rgba[i] < 220 && frame.Rgba[i + 2] > 240, $"{frame.Rgba[i]},{frame.Rgba[i + 1]},{frame.Rgba[i + 2]}");
    }
}
