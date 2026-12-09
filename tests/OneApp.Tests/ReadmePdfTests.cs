using System.Runtime.CompilerServices;
using OnePlatform;
using Xunit;

namespace OneApp.Tests;

/// <summary>The PDF example in the README is the code in these tests: it builds, and exporting from its button writes a PDF with what was typed.</summary>
public sealed class ReadmePdfTests
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Where())!, "..", ".."));

    private static string Where([CallerFilePath] string path = "") => path;

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Root, .. parts])).ReplaceLineEndings("\n");

    [Theory]
    [InlineData("README.md")]
    [InlineData("docs/pdf.md")]
    public void TheDocumentedExampleIsTheTestedCode(string file)
    {
        var doc = Read(file.Split('/'));
        Assert.Contains(Read("tests", "OneApp.Tests", "Components", "Inspection.html").Trim(), doc, StringComparison.Ordinal);
        Assert.Contains(Read("tests", "OneApp.Tests", "Components", "Inspection.cs").Replace("namespace OneApp.Tests;\n\n", "").Trim(), doc, StringComparison.Ordinal);
        var text = Read("tests", "OneApp.Tests", "ReadmePdfProgram.cs");
        var a = text.IndexOf("// snippet:begin", StringComparison.Ordinal) + "// snippet:begin".Length;
        var b = text.IndexOf("// snippet:end", a, StringComparison.Ordinal);
        var snippet = string.Join("\n", text[a..b].Trim('\n').Split('\n').Select(l => l.Length >= 8 ? l[8..] : l.Trim()));
        Assert.Contains("using OneApp;\n\n" + snippet, doc, StringComparison.Ordinal);
    }

    [Fact]
    public void TheInspectionSampleIsTheDocumentedProgram()
    {
        Assert.Equal(Read("tests", "OneApp.Tests", "Components", "Inspection.html"), Read("samples", "Inspection", "Inspection.html"));
        Assert.Equal(Read("tests", "OneApp.Tests", "Components", "Inspection.cs").Replace("namespace OneApp.Tests;", "namespace InspectionApp;"), Read("samples", "Inspection", "Inspection.cs"));
        var text = Read("tests", "OneApp.Tests", "ReadmePdfProgram.cs");
        var a = text.IndexOf("// snippet:begin", StringComparison.Ordinal) + "// snippet:begin".Length;
        var b = text.IndexOf("// snippet:end", a, StringComparison.Ordinal);
        var snippet = string.Join("\n", text[a..b].Trim('\n').Split('\n').Select(l => l.Length >= 8 ? l[8..] : l.Trim()));
        Assert.Contains(snippet, Read("samples", "Inspection", "Program.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheLedgerExampleInTheDocsIsTheTestedCode()
    {
        var doc = Read("docs", "pdf.md");
        foreach (var file in new[] { "TableReport.html", "TableReport.css" })
        {
            Assert.Contains(Read("tests", "OneApp.Tests", "Components", file).Trim(), doc, StringComparison.Ordinal);
        }

        Assert.Contains(Read("tests", "OneApp.Tests", "Components", "TableReport.cs").Replace("namespace OneApp.Tests;\n\n", "").Trim(), doc, StringComparison.Ordinal);
        var text = Read("tests", "OneApp.Tests", "ReadmePdfProgram.cs");
        var a = text.IndexOf("// ledger:begin", StringComparison.Ordinal) + "// ledger:begin".Length;
        var b = text.IndexOf("// ledger:end", a, StringComparison.Ordinal);
        var snippet = string.Join("\n", text[a..b].Trim('\n').Split('\n').Select(l => l.Length >= 8 ? l[8..] : l.Trim()));
        Assert.Contains("using OneApp;\n\n" + snippet, doc, StringComparison.Ordinal);
    }

    [Fact]
    public void TheExportButtonWritesTheFilledFormToAPdf()
    {
        var path = Path.Combine(PdfTools.OutDir, "readme", "inspection.pdf");
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        var report = new Inspection();
        using var host = AppHost.Create(new AppOptions(report) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 700, Height = 500 });
        report.ExportRequested = () => host.MainWindow.ExportPdf(path);
        host.Step(0);

        void Click(string id)
        {
            var b = host.BoundsOf(id)!.Value;
            var i = host.Platform.Injector;
            i.PointerMove(host.Window.Id, b.X + (b.W / 2), b.Y + (b.H / 2));
            i.PointerButton(host.Window.Id, MouseButton.Left, true);
            i.PointerButton(host.Window.Id, MouseButton.Left, false);
            host.Step(0);
        }

        Click("site");
        host.Platform.Injector.Text(host.Window.Id, "North pier");
        host.Step(0);
        Click("notes");
        host.Platform.Injector.Text(host.Window.Id, "Rust on rail");
        host.Step(0);
        Click("passed");
        Click("export");

        Assert.True(File.Exists(path), "the button wrote no file");
        var bytes = File.ReadAllBytes(path);
        var text = PdfTools.Text(bytes, "readme-inspection");
        Assert.Contains("Inspection report", text);
        Assert.Contains("North pier", text);
        Assert.Contains("Rust on rail", text);
        Assert.Contains("Export PDF", text);
        Assert.Equal("1", PdfTools.Info(bytes, "Pages", "readme-inspection"));
        Assert.True(report.Passed);
    }
}
