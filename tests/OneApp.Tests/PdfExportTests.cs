using OneImage;
using OnePlatform;
using OneUI.Components;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneApp.Tests;

/// <summary>
/// Exporting a window or an element to PDF: the file holds what the page shows now, including values typed into controls. The files are read back
/// with poppler's pdftotext, pdfinfo and pdftoppm (separate programs), so the text, the page count and the pixels are not judged by the code that wrote them.
/// </summary>
public sealed class PdfExportTests
{
    private static readonly PdfExportOptions A4 = new() { Page = OneRender.Pdf.PdfPageSetup.A4 };

    private static AppHost Open(Component root, int width = 800, int height = 900) =>
        AppHost.Create(new AppOptions(root) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = width, Height = height });

    private static void Click(AppHost host, string id)
    {
        var b = host.BoundsOf(id)!.Value;
        var injector = host.Platform.Injector;
        var window = host.Window.Id;
        injector.PointerMove(window, b.X + (b.W / 2), b.Y + (b.H / 2));
        injector.PointerButton(window, MouseButton.Left, true);
        injector.PointerButton(window, MouseButton.Left, false);
        host.Step(0);
    }

    private static void Type(AppHost host, string id, string text)
    {
        Click(host, id);
        host.Platform.Injector.Text(host.Window.Id, text);
        host.Step(0);
    }

    private static MutableNode Node(AppHost host, string id) => host.Page!.MutableDocument!.GetElementById(id);

    /// <summary>Fills the report form the way a person does: typing, ticking, choosing.</summary>
    private static void Fill(AppHost host)
    {
        Type(host, "name", "Ada Lovelace");
        Type(host, "code", "ZX-81");
        Type(host, "visits", "42");
        Type(host, "notes", "First note line");
        Type(host, "rich", " plus edited words");
        Click(host, "ok");
        Click(host, "urgent");
        Click(host, "kb");
        host.Page!.SetSelectedIndex(host.Page.NodeOf(Node(host, "region")), 1, TestContext.Current.CancellationToken);
        host.Step(0);
    }

    private static byte[] Export(AppHost host, PdfExportOptions? options = null)
    {
        using var pdf = new MemoryStream();
        var result = host.Windows[0].ExportPdf(pdf, options ?? A4);
        Assert.True(pdf.CanWrite, "the stream was closed");
        Assert.Equal(result.PageCount, int.Parse(PdfTools.Info(pdf.ToArray(), "Pages"), System.Globalization.CultureInfo.InvariantCulture));
        return pdf.ToArray();
    }

    [Fact]
    public void AFixedHeaderIsOnEveryPageOfALongDocument()
    {
        // 240,000 copied boxes over 20 pages: a limit on the copies that does not grow with the document drops the header from the last pages.
        var html = "<!doctype html><style>.h { position: fixed; top: 0 } .p { break-after: page }</style><div class=h>HEADER"
            + string.Concat(Enumerable.Repeat("<div></div>", 12_000)) + "</div>"
            + string.Concat(Enumerable.Range(1, 20).Select(i => "<div class=p><br>page " + i + "</div>"));
        using var host = AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false });
        host.Step(0);

        var pages = PdfTools.Text(Export(host), "fixed-header").Split('\f', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(20, pages.Length);
        Assert.All(pages, page => Assert.Contains("HEADER", page));
    }

    // The pixels of a rendered page.
    private static Rgba32[] Pixels(string png, out int width, out int height)
    {
        var image = Image.Load(png);
        width = image.Width;
        height = image.Height;
        var pixels = new Rgba32[width * height];
        image.CopyPixelsTo<Rgba32>(pixels, new ImageRect(0, 0, width, height));
        return pixels;
    }

    private static int Count(Rgba32[] pixels, int width, int x, int y, int w, int h, Func<Rgba32, bool> test)
    {
        var n = 0;
        for (var j = y; j < y + h; j++)
        {
            for (var i = x; i < x + w; i++)
            {
                n += test(pixels[(j * width) + i]) ? 1 : 0;
            }
        }

        return n;
    }

    // The accent colour a checked box or radio is filled with (blue), as opposed to the outline of an unchecked one.
    private static bool Accent(Rgba32 p) => p.B > 200 && p.R < 60 && p.G > 80 && p.G < 160;

    [Fact]
    public void AWindowExportHoldsEveryTypedAndChosenValue()
    {
        using var host = Open(new ReportForm());
        host.Step(0);
        Fill(host);
        ((ReportForm)host.Windows[0].Root!).Findings = ["Cracked lintel", "Loose rail"];
        host.Step(0);

        var pdf = Export(host);
        var text = PdfTools.Text(pdf, nameof(AWindowExportHoldsEveryTypedAndChosenValue));
        foreach (var expected in new[] { "Site report", "Ada Lovelace", "ZX-81", "42", "First note line", "Edit me plus edited words", "South", "URGENT: escalate today", "Cracked lintel", "Loose rail" })
        {
            Assert.Contains(expected, text);
        }

        // The control the person did not choose is not in the file.
        Assert.DoesNotContain("Westward", text);
        Assert.Equal("yes", PdfTools.Info(pdf, "Tagged"));

        // Ticked boxes and the chosen radio are drawn filled; the unchosen radio is not.
        var png = PdfTools.Render(pdf, 1, nameof(AWindowExportHoldsEveryTypedAndChosenValue));
        var px = Pixels(png, out var w, out _);
        foreach (var (id, filled) in new[] { ("ok", true), ("urgent", true), ("kb", true), ("ka", false) })
        {
            var b = host.BoundsOf(id)!.Value;
            var blue = Count(px, w, (int)b.X + 48 - 2, (int)b.Y + 48 - 2, 18, 18, Accent);
            Assert.True(filled ? blue > 20 : blue == 0, $"{id}: {blue} accent pixels");
        }
    }

    [Fact]
    public void ControlsLeftAloneExportAsTheyAre()
    {
        using var host = Open(new ReportForm());
        host.Step(0);
        var pdf = Export(host);
        var text = PdfTools.Text(pdf, nameof(ControlsLeftAloneExportAsTheyAre));
        Assert.Contains("North", text);
        Assert.DoesNotContain("URGENT", text);
        var px = Pixels(PdfTools.Render(pdf, 1, nameof(ControlsLeftAloneExportAsTheyAre)), out var w, out _);
        var b = host.BoundsOf("ok")!.Value;
        Assert.Equal(0, Count(px, w, (int)b.X + 48 - 2, (int)b.Y + 48 - 2, 18, 18, Accent));
    }

    [Fact]
    public void AnElementExportHoldsOnlyThatElement()
    {
        using var host = Open(new ReportForm());
        host.Step(0);
        Fill(host);
        var form = (ReportForm)host.Windows[0].Root!;
        form.Findings = ["Cracked lintel", "Loose rail"];
        host.Step(0);

        using var stream = new MemoryStream();
        var result = host.Windows[0].ExportPdf(form.List, stream, A4);
        Assert.Equal(1, result.PageCount);
        var text = PdfTools.Text(stream.ToArray(), nameof(AnElementExportHoldsOnlyThatElement));
        Assert.Contains("Cracked lintel", text);
        Assert.Contains("Loose rail", text);
        Assert.DoesNotContain("Site report", text);
        Assert.DoesNotContain("Ada Lovelace", text);

        // The component's root element carries its form, with the values.
        var whole = PdfTools.Text(host.Windows[0].ExportPdfBytes(form.Root, A4), nameof(AnElementExportHoldsOnlyThatElement) + "-root");
        Assert.Contains("Ada Lovelace", whole);
        Assert.Contains("Site report", whole);
    }

    [Fact]
    public void LongContentRunsOnToMoreThanOnePage()
    {
        using var host = Open(new ReportForm());
        host.Step(0);
        ((ReportForm)host.Windows[0].Root!).Findings = [.. Enumerable.Range(1, 160).Select(i => $"Finding number {i:000}")];
        host.Step(0);
        var pdf = Export(host);
        var pages = int.Parse(PdfTools.Info(pdf, "Pages", "long"), System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(pages >= 3, pages + " pages");
        Assert.Contains("Finding number 001", PdfTools.PageText(pdf, 1, "long"));
        Assert.Contains("Finding number 160", PdfTools.PageText(pdf, pages, "long"));
        Assert.DoesNotContain("Finding number 160", PdfTools.PageText(pdf, 1, "long"));
    }

    [Fact]
    public void AScrollingBoxExportsAllOfItsContentNotOnlyWhatShows()
    {
        using var host = Open(new ScrollShell(), 800, 500);
        host.Step(0);
        var pdf = Export(host);
        var pages = int.Parse(PdfTools.Info(pdf, "Pages", "scroll"), System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(pages >= 2, pages + " pages");
        var all = PdfTools.Text(pdf, "scroll");
        Assert.Contains("Shell header", all);
        Assert.Contains("Scrolled line 001", all);
        Assert.Contains("Scrolled line 120", all);
        Assert.Contains("Shell footer", all);
    }

    [Fact]
    public void ALongTableBreaksBetweenRowsRepeatsItsHeadAndNumbersEachPage()
    {
        using var host = Open(new TableReport(), 900, 700);
        host.Step(0);
        var pdf = Export(host, new PdfExportOptions { StyleSheet = TableReport.PrintStyles });
        var pages = int.Parse(PdfTools.Info(pdf, "Pages", "table"), System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(pages >= 4, pages + " pages");
        var rowPages = new Dictionary<int, int>();
        for (var p = 1; p <= pages; p++)
        {
            var text = PdfTools.PageText(pdf, p, "table");
            Assert.Contains("Parts ledger", text);
            Assert.Contains($"Page {p} of {pages}", text);
            if (p < pages)
            {
                Assert.Contains("Part", text);
                Assert.Matches(@"No\.\s+Part\s+Qty", text);
            }

            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"^\s*(\d+)\s+Part (\d+)\s+(\d+)\s*$", System.Text.RegularExpressions.RegexOptions.Multiline))
            {
                // A row is whole: its three cells are on the page together.
                Assert.Equal(m.Groups[1].Value, m.Groups[2].Value);
                Assert.Equal(m.Groups[1].Value, m.Groups[3].Value);
                rowPages[int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)] = p;
            }
        }

        Assert.Equal(130, rowPages.Count);
        Assert.True(rowPages[1] < rowPages[130], "the table did not span pages");
        Assert.Contains("End of ledger", PdfTools.PageText(pdf, pages - 1, "table"));
        // break-before: page puts the appendix alone on the last page.
        var last = PdfTools.PageText(pdf, pages, "table");
        Assert.Contains("Appendix", last);
        Assert.DoesNotContain("Part 130", last);
    }

    [Fact]
    public void PrintRulesApplyUnlessTurnedOff()
    {
        using var host = Open(new ReportForm());
        host.Step(0);
        Assert.DoesNotContain("Screen only note", PdfTools.Text(Export(host), "print-on"));
        var screen = Export(host, new PdfExportOptions { Page = OneRender.Pdf.PdfPageSetup.A4, PrintStyles = false });
        Assert.Contains("Screen only note", PdfTools.Text(screen, "print-off"));
    }

    [Fact]
    public void TaggingIsOnByDefaultAndCanBeTurnedOff()
    {
        using var host = Open(new ReportForm());
        host.Step(0);
        Assert.Equal("yes", PdfTools.Info(Export(host), "Tagged", "tagged"));
        Assert.Equal("no", PdfTools.Info(Export(host, new PdfExportOptions { Page = OneRender.Pdf.PdfPageSetup.A4, Tagged = false }), "Tagged", "untagged"));
    }

    [Fact]
    public void PageSizeAndTitleFollowTheOptions()
    {
        using var host = Open(new ReportForm());
        host.Step(0);
        var pdf = Export(host, new PdfExportOptions { Page = OneRender.Pdf.PdfPageSetup.Letter, Title = "Site 12", Language = "en" });
        Assert.Contains("612 x 792", PdfTools.Info(pdf, "Page size", "letter"));
        Assert.Equal("Site 12", PdfTools.Info(pdf, "Title", "letter"));
    }

    [Fact]
    public void TheKitsFormSurvivesTheExportInLightAndDark()
    {
        using var host = Open(new KitReport(), 700, 700);
        host.Step(0);
        var report = (KitReport)host.Windows[0].Root!;
        Type(host, "kname", "Grace Hopper");
        Type(host, "knotes", "Compiled the first one");
        Click(host, "kreviewed");
        Click(host, "knotify");
        host.Step(0);

        var light = Export(host);
        var lightText = PdfTools.Text(light, "kit-light");
        foreach (var expected in new[] { "Kit report", "Grace Hopper", "Compiled the first one", "Pear tree", "Save" })
        {
            Assert.Contains(expected, lightText);
        }

        var lightPx = Pixels(PdfTools.Render(light, 1, "kit-light"), out var w, out var h);
        report.Dark = true;
        host.Step(0);
        var dark = Export(host);
        var darkPx = Pixels(PdfTools.Render(dark, 1, "kit-dark"), out var dw, out var dh);
        Assert.Equal((w, h), (dw, dh));
        Assert.Contains("Grace Hopper", PdfTools.Text(dark, "kit-dark"));

        // The card is near white in light and near black in dark: a point inside it, left of the text.
        var card = host.BoundsOf("kname")!.Value;
        var (cx, cy) = ((int)card.X + 48 + 4, (int)card.Y + 48 + 6);
        Assert.True(lightPx[(cy * w) + cx].R > 200, "light card is not light");
        Assert.True(darkPx[(cy * w) + cx].R < 100, "dark card is not dark");
    }

    [Fact]
    public void AFileExportWritesAPdfAndReplacesAnOldOne()
    {
        using var host = Open(new ReportForm());
        host.Step(0);
        var path = Path.Combine(PdfTools.OutDir, "file", "report.pdf");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "old");
        var result = host.Windows[0].ExportPdf(path, A4);
        Assert.Equal(1, result.PageCount);
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, 5), StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp"));
    }

    [Fact]
    public void AnUnboundOrForeignElementReferenceIsRefused()
    {
        using var host = Open(new ReportForm());
        host.Step(0);
        using var stream = new MemoryStream();
        Assert.Throws<InvalidOperationException>(() => host.Windows[0].ExportPdf(new ElementRef(), stream));
    }

    [Fact]
    public void ExportFromAnotherThreadIsRefusedWithAWayOut()
    {
        using var host = Open(new ReportForm());
        host.Step(0);
        InvalidOperationException? thrown = null;
        var thread = new Thread(() =>
        {
            using var stream = new MemoryStream();
            thrown = Record.Exception(() => host.Windows[0].ExportPdf(stream)) as InvalidOperationException;
        });
        thread.Start();
        thread.Join();
        Assert.NotNull(thrown);
        Assert.Contains("Post", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AClosedWindowIsRefused()
    {
        using var host = Open(new ReportForm());
        host.Step(0);
        var window = host.Windows[0];
        window.Close();
        using var stream = new MemoryStream();
        Assert.Throws<InvalidOperationException>(() => window.ExportPdf(stream));
    }
}
