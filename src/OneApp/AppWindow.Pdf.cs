using OneApp.Rendering;
using OneUI.Components;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp;

public sealed partial class AppWindow
{
    /// <summary>
    /// Writes the window's page to a PDF as it is now: the live document with the values people typed or chose in its form controls, its styles
    /// (component styles, the theme's custom properties as currently applied), fonts and images. The whole page is written, cut into pages, not only the part
    /// the window shows. See <c>docs/pdf.md</c>.
    /// </summary>
    /// <param name="output">Where the file goes. It is left open and is not rewound.</param>
    /// <param name="options">Page, tagging and print rules; null for the defaults.</param>
    /// <returns>The page count and what was approximated or left out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The window is closed, or the call is not on the thread that runs the host's loop (see <see cref="AppHost.Post"/>).</exception>
    /// <exception cref="ArgumentOutOfRangeException">The page size or margins are out of range.</exception>
    /// <exception cref="OneRender.Pdf.PdfRenderException">The document would need more than 100,000 pages.</exception>
    public PdfExportResult ExportPdf(Stream output, PdfExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        return ExportCore(default, output, options ?? new PdfExportOptions());
    }

    /// <summary>Writes the window's page to a PDF file, creating its folder. See <see cref="ExportPdf(Stream, PdfExportOptions?)"/>.</summary>
    /// <param name="path">The file to write; an existing file is replaced.</param>
    /// <param name="options">Page, tagging and print rules; null for the defaults.</param>
    /// <returns>The page count and what was approximated or left out.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    /// <exception cref="IOException">The file could not be written.</exception>
    /// <exception cref="InvalidOperationException">The window is closed, or the call is not on the host's loop thread.</exception>
    public PdfExportResult ExportPdf(string path, PdfExportOptions? options = null) =>
        WriteFile(path, stream => ExportCore(default, stream, options ?? new PdfExportOptions()));

    /// <summary>Returns the window's page as PDF bytes. See <see cref="ExportPdf(Stream, PdfExportOptions?)"/>; use that overload with a <see cref="MemoryStream"/> to also get the diagnostics.</summary>
    /// <param name="options">Page, tagging and print rules; null for the defaults.</param>
    /// <returns>The file's bytes.</returns>
    /// <exception cref="InvalidOperationException">The window is closed, or the call is not on the host's loop thread.</exception>
    public byte[] ExportPdfBytes(PdfExportOptions? options = null)
    {
        using var stream = new MemoryStream();
        ExportCore(default, stream, options ?? new PdfExportOptions());
        return stream.ToArray();
    }

    /// <summary>
    /// Writes one element of the window's page, with everything inside it, to a PDF: a component's root element (bind it with <c>ref</c>) or any
    /// element of a template. Its ancestors are not drawn but still style it, so a rule like <c>.dark .card</c> and inherited text properties apply as on screen. The
    /// element is laid out at the page's width, not at the width it has on screen.
    /// </summary>
    /// <param name="element">A bound reference to an element of this window's components.</param>
    /// <param name="output">Where the file goes. It is left open and is not rewound.</param>
    /// <param name="options">Page, tagging and print rules; null for the defaults.</param>
    /// <returns>The page count and what was approximated or left out.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">The window is closed, shows no components, the reference is not bound to an element of this window, or the call is not on the host's loop thread.</exception>
    public PdfExportResult ExportPdf(ElementRef element, Stream output, PdfExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(output);
        return ExportCore(NodeOf(element), output, options ?? new PdfExportOptions());
    }

    /// <summary>Writes one element to a PDF file, creating its folder. See <see cref="ExportPdf(ElementRef, Stream, PdfExportOptions?)"/>.</summary>
    /// <param name="element">A bound reference to an element of this window's components.</param>
    /// <param name="path">The file to write; an existing file is replaced.</param>
    /// <param name="options">Page, tagging and print rules; null for the defaults.</param>
    /// <returns>The page count and what was approximated or left out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    /// <exception cref="IOException">The file could not be written.</exception>
    /// <exception cref="InvalidOperationException">See <see cref="ExportPdf(ElementRef, Stream, PdfExportOptions?)"/>.</exception>
    public PdfExportResult ExportPdf(ElementRef element, string path, PdfExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(element);
        return WriteFile(path, stream => ExportCore(NodeOf(element), stream, options ?? new PdfExportOptions()));
    }

    /// <summary>Returns one element as PDF bytes. See <see cref="ExportPdf(ElementRef, Stream, PdfExportOptions?)"/>.</summary>
    /// <param name="element">A bound reference to an element of this window's components.</param>
    /// <param name="options">Page, tagging and print rules; null for the defaults.</param>
    /// <returns>The file's bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is null.</exception>
    /// <exception cref="InvalidOperationException">See <see cref="ExportPdf(ElementRef, Stream, PdfExportOptions?)"/>.</exception>
    public byte[] ExportPdfBytes(ElementRef element, PdfExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(element);
        using var stream = new MemoryStream();
        ExportCore(NodeOf(element), stream, options ?? new PdfExportOptions());
        return stream.ToArray();
    }

    // The file is written next to its final name and moved into place, so a failed export leaves no half file where a good one was.
    internal static PdfExportResult WriteFile(string path, Func<Stream, PdfExportResult> export)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var full = Path.GetFullPath(path);
        var folder = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        var temp = full + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            PdfExportResult result;
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                result = export(file);
            }

            File.Move(temp, full, overwrite: true);
            return result;
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    private MutableNode NodeOf(ElementRef element)
    {
        ThrowIfCannotExport();
        if (_screen.Components is not { } components)
        {
            throw new InvalidOperationException("The window shows an HTML page, not components; export it whole, or find the element in the page.");
        }

        if (!element.IsBound || !components.TryGetNode(element.Node, out var node))
        {
            throw new InvalidOperationException("The element reference is not bound to an element of this window (it is not mounted, was removed, or belongs to another window).");
        }

        return node;
    }

    private void ThrowIfCannotExport()
    {
        if (IsClosed || _host.IsClosed)
        {
            throw new InvalidOperationException("The window is closed.");
        }

        if (!_host.IsOnUiThread)
        {
            throw new InvalidOperationException("PDF export reads the live page, so it runs on the thread that runs the host's loop. Use AppHost.Post to get there.");
        }
    }

    /// <summary>Exports the element of the page's document found by a selector (the harness's way in); null root is the whole page.</summary>
    internal PdfExportResult ExportCore(MutableNode root, Stream output, PdfExportOptions options, Action<OneRender.Paged.PagedDocument>? paged = null)
    {
        ThrowIfCannotExport();
        EnsurePage();
        _screen.Components?.Settle();
        _screen.Sync();
        var page = _screen.Interactive ?? throw new InvalidOperationException("The page is not laid out yet.");
        var notes = new List<string>();
        var html = PdfSnapshot.Write(page, page.MutableDocument ?? page.EventDocument, root, PdfGrowth.Find(page, root), notes, options.StyleSheet);
        var screenOptions = _screen.Options;
        var images = _screen.ImageSource ?? throw new InvalidOperationException("The window has no image set.");
        var resolver = screenOptions.Images ?? throw new InvalidOperationException("The window has no image set.");
        // Vector images are rasterised where the writer cannot draw them as vectors; at twice the screen's pixel density they stay sharp on paper.
        var before = resolver.RasterScale;
        resolver.RasterScale = 2f;
        try
        {
            return PdfExporter.Export(html, options, screenOptions.Fonts.Provider, images, resolver, screenOptions.BaseUrl, screenOptions.StylesheetBytes, output, notes, paged);
        }
        finally
        {
            resolver.RasterScale = before;
        }
    }
}
