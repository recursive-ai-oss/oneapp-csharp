using System.Text;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>A linked style sheet paints in a window: the app and window resolvers, the default lookup beside the program, and a sheet that is not there.</summary>
public sealed class StylesheetTests : IDisposable
{
    private const string Page = "<html><head><link rel=stylesheet href='site.css'></head><body style='margin:0'><div id=box>x</div></body></html>";
    private readonly string _dir = Path.Combine(AppContext.BaseDirectory, "sheets-" + Guid.NewGuid().ToString("N")[..8]);

    public StylesheetTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static byte[] Sheet(string color) => Encoding.UTF8.GetBytes("#box { width: 80px; height: 40px; background: " + color + "; }");

    private static AppOptions Options(Func<string, byte[]?>? sheets, string? baseUrl = "https://example.test/app/") =>
        new(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 120, Height = 60, BaseUrl = baseUrl, StylesheetBytes = sheets };

    // The pixel at the middle of the box, as r,g,b.
    private static (byte R, byte G, byte B) BoxPixel(CapturedFrame frame)
    {
        var i = (20 * frame.Width + 20) * 4;
        return (frame.Rgba[i], frame.Rgba[i + 1], frame.Rgba[i + 2]);
    }

    private static (byte R, byte G, byte B) Paint(AppOptions options, string? save = null)
    {
        using var host = AppHost.Create(options);
        host.Step(0);
        var frame = host.MainWindow.CaptureRasterized();
        if (save is not null && Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            frame.SavePng(Path.Combine(dir, save));
        }

        return BoxPixel(frame);
    }

    [Fact]
    public void ALinkedSheetPaintsAndTheAddressIsResolvedAgainstTheBase()
    {
        var asked = new List<string>();
        var painted = Paint(Options(url => { asked.Add(url); return Sheet("rgb(255,0,0)"); }), "linked-sheet-after.png");
        Assert.Equal(["https://example.test/app/site.css"], asked.Distinct());
        Assert.Equal((255, 0, 0), painted);
        var without = Paint(Options(null, baseUrl: "https://example.test/app/"), "linked-sheet-before.png");
        Assert.Equal((255, 255, 255), without);
    }

    [Fact]
    public void TheWindowsResolverWinsOverTheApps()
    {
        using var host = AppHost.Create(Options(_ => Sheet("rgb(255,0,0)")));
        var other = host.OpenWindow(new AppWindowOptions(Page) { Width = 120, Height = 60, StylesheetBytes = _ => Sheet("rgb(0,0,255)") });
        host.Step(0);
        Assert.Equal((255, 0, 0), BoxPixel(host.MainWindow.CaptureRasterized()));
        Assert.Equal((0, 0, 255), BoxPixel(other.CaptureRasterized()));
    }

    [Fact]
    public void AMissingOrFailingSheetLeavesThePageUnstyled()
    {
        Assert.Equal((255, 255, 255), Paint(Options(_ => null)));
        Assert.Equal((255, 255, 255), Paint(Options(_ => throw new IOException("offline"))));
    }

    [Fact]
    public void ASheetBesideTheBaseIsReadFromDiskByDefault()
    {
        File.WriteAllBytes(Path.Combine(_dir, "site.css"), Sheet("rgb(0,128,0)"));
        var baseUrl = new Uri(_dir + Path.DirectorySeparatorChar).AbsoluteUri;
        Assert.Equal((0, 128, 0), Paint(Options(null, baseUrl)));
    }

    [Fact]
    public void TheDefaultLookupStaysInsideTheBaseFolderAndSkipsOtherSchemes()
    {
        var inner = Path.Combine(_dir, "app");
        Directory.CreateDirectory(inner);
        File.WriteAllBytes(Path.Combine(_dir, "site.css"), Sheet("rgb(0,128,0)"));
        var page = "<html><head><link rel=stylesheet href='../site.css'></head><body style='margin:0'><div id=box>x</div></body></html>";
        using var host = AppHost.Create(new AppOptions(page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 120, Height = 60, BaseUrl = new Uri(inner + Path.DirectorySeparatorChar).AbsoluteUri });
        host.Step(0);
        Assert.Equal((255, 255, 255), BoxPixel(host.MainWindow.CaptureRasterized()));
        Assert.Equal((255, 255, 255), Paint(Options(null, "https://example.test/")));
    }

    [Fact]
    public void TheOptionsCopiesCarryTheResolver()
    {
        Func<string, byte[]?> f = _ => null;
        Assert.Same(f, new AppOptions(new AppOptions("<p>x</p>") { StylesheetBytes = f, BaseUrl = "file:///a/" }).StylesheetBytes);
        Assert.Equal("file:///a/", new AppOptions(new AppOptions("<p>x</p>") { BaseUrl = "file:///a/" }).BaseUrl);
        var w = new AppWindowOptions(new AppWindowOptions("<p>x</p>") { StylesheetBytes = f, BaseUrl = "file:///b/" });
        Assert.Same(f, w.StylesheetBytes);
        Assert.Equal("file:///b/", w.BaseUrl);
    }
}
