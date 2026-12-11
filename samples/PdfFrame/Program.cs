using System.Text;
using OneApp;
using OneApp.Pdf;
using OnePlatform;

// A PDF in an embed (first page) and in an object (opened at page 2). Without arguments it writes a two-page PDF of its own next to the program.
//
//   PdfFrame [file.pdf]            open the window
//   PdfFrame --self-check          headless: check that both frames drew their pages, exit non-zero on a wrong answer
var check = args.Contains("--self-check");
var folder = Path.Combine(Path.GetTempPath(), "oneapp-pdfframe-" + Environment.ProcessId);
Directory.CreateDirectory(folder);
var path = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) is { } given ? Path.GetFullPath(given) : Path.Combine(folder, "two.pdf");
if (!File.Exists(path))
{
    File.WriteAllBytes(path, TwoPages());
}

var url = new Uri(path).AbsoluteUri;
var html = "<html><body style='margin:0;background:#fff'>" +
    $"<embed src='{url}' type='application/pdf' style='position:absolute;left:0;top:0;width:300px;height:260px'>" +
    $"<object data='{url}#page=2' type='application/pdf' style='position:absolute;left:320px;top:0;width:300px;height:260px'></object></body></html>";
using var host = AppHost.Create(new AppOptions(html)
{
    Title = "PDF frames",
    Width = 640,
    Height = 300,
    Backend = check ? PlatformBackendKind.Headless : PlatformBackendKind.Auto,
    UseGpu = !check,
    DocumentConverters = [new PdfDocumentConverter()],
    // The PDF is outside the page's folder, so the app allows it by address.
    Documents = r => r.Address.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? DocumentAnswer.Allow : DocumentAnswer.Default,
});
if (!check)
{
    host.Run();
    return 0;
}

host.Step(0);
host.Step(0);
var frame = host.CaptureRasterized();
int Count(int x0, byte r, byte g, byte b)
{
    var n = 0;
    for (var y = 0; y < 260; y++)
    {
        for (var x = x0; x < x0 + 300; x++)
        {
            var i = ((y * frame.Width) + x) * 4;
            n += Math.Abs(frame.Rgba[i] - r) < 40 && Math.Abs(frame.Rgba[i + 1] - g) < 40 && Math.Abs(frame.Rgba[i + 2] - b) < 40 ? 1 : 0;
        }
    }

    return n;
}

var red = Count(0, 255, 0, 0);
var blue = Count(320, 0, 0, 255);
Console.WriteLine($"embed red pixels={red}, object blue pixels={blue}");
Directory.Delete(folder, recursive: true);
return red > 2000 && blue > 2000 ? 0 : 1;

static byte[] TwoPages()
{
    static string Content(string colour, string label) => $"{colour} rg 0 0 300 160 re f 0 g BT /F1 36 Tf 60 300 Td ({label}) Tj ET";
    static string Stream(string s) => $"<< /Length {s.Length} >>\nstream\n{s}\nendstream";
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
}
