#if ONEAPP_HARNESS
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using OneApp.Pdf;
using OnePlatform;
using RecursiveAI.OneModelContext;
using RecursiveAI.OneModelContext.Protocol;

namespace OneApp.Tests;

/// <summary>A PDF in <c>embed</c> and <c>object</c>: its pages are drawn at the element's size and scroll, and <c>#page=2</c> opens at the second page.</summary>
[Collection("Harness listeners")]
public sealed class PdfEmbedTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oneapp-pdf-embed-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string _socketDir = Path.Combine(OneApp.Harness.HarnessDirectory.Resolve(), "t" + Guid.NewGuid().ToString("N")[..8]);

    public PdfEmbedTests()
    {
        Directory.CreateDirectory(_dir);
        Directory.CreateDirectory(_socketDir);
        File.WriteAllBytes(Path.Combine(_dir, "two.pdf"), TwoPagePdf());
    }

    public void Dispose()
    {
        Directory.Delete(_dir, recursive: true);
        Directory.Delete(_socketDir, recursive: true);
    }

    /// <summary>Two 300 x 400 point pages: the first has a red band, the second a blue one, each with its number in 36 point Helvetica.</summary>
    internal static byte[] TwoPagePdf()
    {
        static string Content(string colour, string label) => $"{colour} rg 0 0 300 160 re f 0 g BT /F1 36 Tf 60 300 Td ({label}) Tj ET";
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 400] /Contents 4 0 R /Resources << /Font << /F1 7 0 R >> >> >>",
            Stream(Content("1 0 0", "PAGE ONE")),
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 400] /Contents 6 0 R /Resources << /Font << /F1 7 0 R >> >> >>",
            Stream(Content("0 0 1", "PAGE TWO")),
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
        }

        var xref = pdf.Length;
        pdf.Append("xref\n0 ").Append(objects.Length + 1).Append("\n0000000000 65535 f \n");
        foreach (var o in offsets)
        {
            pdf.Append(o.ToString("D10")).Append(" 00000 n \n");
        }

        pdf.Append("trailer\n<< /Size ").Append(objects.Length + 1).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());

        static string Stream(string s) => $"<< /Length {s.Length} >>\nstream\n{s}\nendstream";
    }

    private AppHost Open(string html, string? harness = null) =>
        AppHost.Create(new AppOptions(html)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 640,
            Height = 300,
            BaseUrl = new Uri(_dir + Path.DirectorySeparatorChar).AbsoluteUri,
            DocumentConverters = [new PdfDocumentConverter()],
            Harness = harness,
        });

    private const string Both = "<html><body style='margin:0;background:#fff'>" +
        "<embed id='e' src='two.pdf' type='application/pdf' style='position:absolute;left:0;top:0;width:300px;height:260px'>" +
        "<object id='o' data='two.pdf#page=2' type='application/pdf' style='position:absolute;left:320px;top:0;width:300px;height:260px'></object></body></html>";

    // Counts the pixels of a region that are close to a colour.
    private static int Count(CapturedFrame f, int x0, int y0, int w, int h, byte r, byte g, byte b)
    {
        var n = 0;
        for (var y = y0; y < y0 + h; y++)
        {
            for (var x = x0; x < x0 + w; x++)
            {
                var i = ((y * f.Width) + x) * 4;
                if (Math.Abs(f.Rgba[i] - r) < 40 && Math.Abs(f.Rgba[i + 1] - g) < 40 && Math.Abs(f.Rgba[i + 2] - b) < 40)
                {
                    n++;
                }
            }
        }

        return n;
    }

    [Fact]
    public void AnEmbedShowsTheFirstPageAndAnObjectOpensAtThePageTheAddressNames()
    {
        using var host = Open(Both);
        host.Step(0);
        host.Step(0);
        var f = host.CaptureRasterized();
        Assert.True(Count(f, 0, 0, 300, 260, 255, 0, 0) > 2000, "page one's red band in the embed");
        Assert.Equal(0, Count(f, 0, 0, 300, 260, 0, 0, 255));
        Assert.Equal(0, Count(f, 320, 0, 300, 260, 255, 0, 0));
        Assert.True(Count(f, 320, 0, 300, 260, 0, 0, 255) > 2000, "page two's blue band in the object");
    }

    [Fact]
    public void WithoutAConverterTheBoxStaysEmpty()
    {
        using var host = AppHost.Create(new AppOptions(Both)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 640,
            Height = 300,
            BaseUrl = new Uri(_dir + Path.DirectorySeparatorChar).AbsoluteUri,
        });
        host.Step(0);
        var f = host.CaptureRasterized();
        Assert.Equal(0, Count(f, 0, 0, 300, 260, 255, 0, 0));
    }

    [Fact]
    public async Task ScrollingTheEmbedWithTheWheelReachesPageTwo()
    {
        var shots = Path.Combine(_dir, "shots");
        using var host = Open(Both, "unix:" + Path.Combine(_socketDir, "app.sock"));
        host.Step(0);
        var task = Task.Run(async () =>
        {
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(host.HarnessAddress![5..]));
            await using var client = await ContextClient.ConnectAsync(ContextTransport.Stream(new NetworkStream(socket, ownsSocket: true)));
            async Task Call(string verb, string args)
            {
                var result = await client.CallToolAsync(verb, JsonDocument.Parse(args).RootElement);
                Assert.True(result.IsError != true, ((TextContent)result.Content[0]).Text);
            }

            await Call("capture", JsonSerializer.Serialize(new { path = Path.Combine(shots, "before.png") }));
            await Call("wheel", """{"selector":"#e","dy":12}""");
            await Call("capture", JsonSerializer.Serialize(new { path = Path.Combine(shots, "after.png") }));
        }, TestContext.Current.CancellationToken);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            host.Step(5);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), "the script did not finish");
        }

        await task;
        File.Copy(Path.Combine(shots, "before.png"), Path.Combine(AppContext.BaseDirectory, "pdf-before.png"), overwrite: true);
        File.Copy(Path.Combine(shots, "after.png"), Path.Combine(AppContext.BaseDirectory, "pdf-after.png"), overwrite: true);
        var f = host.CaptureRasterized();
        Assert.True(Count(f, 0, 0, 300, 260, 0, 0, 255) > 1000, "the embed scrolled to the blue page");
    }

    [Fact]
    public void ADocumentThatIsNotAPdfFallsBackToHtmlAndGarbageStaysEmpty()
    {
        var converter = new PdfDocumentConverter();
        Assert.Null(converter.ToHtml(Encoding.UTF8.GetBytes("<html></html>"), "x.html"));
        Assert.ThrowsAny<Exception>(() => converter.ToHtml(Encoding.ASCII.GetBytes("%PDF-1.4\nnot really"), "x.pdf"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PdfDocumentConverter(new PdfDocumentOptions { Dpi = 0 }));
        Assert.Throws<ArgumentException>(() => new PdfDocumentConverter(new PdfDocumentOptions { Background = "red;}</style>" }));
    }
}
#endif
