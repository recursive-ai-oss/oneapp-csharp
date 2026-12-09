using OneRender.Pdf;

namespace OneApp.Harness;

internal sealed partial class Verbs
{
    private Verb ExportPdf => new("export_pdf",
        "Writes the window's page (or the first element matching 'selector' with everything inside it) to a PDF file, as it is now: the values typed into fields, the checked boxes and chosen options, the styles and theme tokens in effect. The whole page is written cut into pages, not only the part the window shows. Result {path, pages, bytes, diagnostics}.",
        Schema(Props(
            Prop("path", "string", "File to write; folders are created and an existing file is replaced."),
            SelectorProp,
            IndexProp,
            OneOf("page", "Paper size (default a4, or letter where the culture's region uses it).", "a4", "letter"),
            Prop("margin", "number", "Page margin in CSS pixels on every edge (default 48).", ",\"minimum\":0,\"maximum\":600"),
            Prop("tagged", "boolean", "Write the structure tree (default true)."),
            Prop("printStyles", "boolean", "Apply @media print and @page rules (default true)."),
            Prop("title", "string", "Document title (default the page's title element).")), "\"path\""),
        false,
        a =>
        {
            var path = a.RequiredString("path");
            var selector = a.String("selector");
            var index = a.Int("index", 0, int.MaxValue) ?? 0;
            var paper = a.Choice("page", "a4", "letter");
            var margin = a.Number("margin");
            if (margin is < 0 or > 600)
            {
                throw HarnessException.Invalid("'export_pdf': 'margin' must be from 0 to 600.");
            }

            var setup = paper switch { "a4" => PdfPageSetup.A4, "letter" => PdfPageSetup.Letter, _ => (PdfPageSetup?)null };
            if (margin is { } m)
            {
                var basis = setup ?? new PdfExportOptions().EffectivePage;
                setup = basis with { MarginTop = m, MarginRight = m, MarginBottom = m, MarginLeft = m };
            }

            var options = new PdfExportOptions
            {
                Page = setup,
                Tagged = a.Bool("tagged") ?? true,
                PrintStyles = a.Bool("printStyles") ?? true,
                Title = a.String("title"),
            };
            if (W.IsClosed)
            {
                throw new HarnessException("no_window", "The window is closed.");
            }

            var root = selector is null ? default : Page.MutableNodeOf(Find(selector, index, out _));
            Settle();
            var full = Path.GetFullPath(path);
            PdfExportResult result;
            try
            {
                result = AppWindow.WriteFile(full, stream => W.ExportCore(root, stream, options));
            }
            catch (ArgumentOutOfRangeException e)
            {
                throw HarnessException.Invalid("The page setup leaves no room for content: " + e.Message);
            }
            catch (Exception e) when (e is PdfRenderException or IOException or UnauthorizedAccessException)
            {
                throw new HarnessException("unavailable", "The PDF could not be written: " + e.Message);
            }

            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteString("path", full);
            w.WriteNumber("pages", result.PageCount);
            w.WriteNumber("bytes", new FileInfo(full).Length);
            w.WriteStartArray("diagnostics");
            foreach (var d in result.Diagnostics)
            {
                w.WriteStringValue(d);
            }

            w.WriteEndArray();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });
}
