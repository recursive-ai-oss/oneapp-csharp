#if ONEAPP_HARNESS
using OnePlatform;
using Xunit;

namespace OneApp.Tests;

/// <summary>How many sheets a print makes, against what a browser's print of the same page makes (testdata/print; the counts were read from headless Chrome's PDF of each file).</summary>
[Collection("Harness listeners")]
public sealed class PrintPagesTests : IDisposable
{
    private readonly HarnessTests _h = new();

    public void Dispose() => _h.Dispose();

    private (int Reported, int InFile, int Jobs) Print(string file, string paper)
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PrintPages", file));
        using var host = AppHost.Create(new AppOptions(html)
        {
            Title = "Print pages",
            Width = 800,
            Height = 560,
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Harness = "unix:" + _h.SocketPath("pp"),
        });
        host.Step(10);
        var path = ZoomPrintTests.Out(Path.Combine("print", Path.GetFileNameWithoutExtension(file) + ".pdf"));
        var result = HarnessTests.Drive(host, null, async s => (await s.Call("print", "{\"paper\":\"" + paper + "\",\"path\":\"" + path.Replace("\\", "\\\\") + "\"}")).Json);
        var inFile = int.Parse(PdfTools.Info(File.ReadAllBytes(path), "Pages", "pages-" + Path.GetFileNameWithoutExtension(file)), System.Globalization.CultureInfo.InvariantCulture);
        return (result.GetProperty("pages").GetInt32(), inFile, result.GetProperty("jobs").GetInt32());
    }

    [Theory]
    [InlineData("one-screen.html", "letter", 1)]
    [InlineData("three-screen.html", "letter", 4)]
    [InlineData("at-page.html", "letter", 4)]
    [InlineData("full-height.html", "letter", 1)]
    [InlineData("full-height-padded.html", "letter", 2)]
    public void APrintMakesTheSheetsTheContentNeedsAndReportsThem(string file, string paper, int chrome)
    {
        var (reported, inFile, _) = Print(file, paper);
        Assert.Equal(chrome, inFile);
        Assert.Equal(inFile, reported);
    }
}
#endif
