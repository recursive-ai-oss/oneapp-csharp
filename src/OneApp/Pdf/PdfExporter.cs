using OneRender;
using OneRender.Image;
using OneRender.Layout;
using OneRender.Paged;
using OneRender.Painting;
using OneRender.Pdf;
using OneRender.Text;
using OneRender.Tree;

namespace OneApp.Rendering;

/// <summary>
/// Turns the HTML source of a window's page into a PDF. It follows OneRender.Pdf's <c>HtmlPdf</c> step by step (lay out, cut into pages, paint,
/// write each page) with the one difference that matters here: the page's images come from the window's own image set (registered images,
/// <c>data:</c> addresses, the host's image source), which <c>HtmlPdf</c> cannot be given because it reads image bytes by address.
/// </summary>
internal static class PdfExporter
{
    public static PdfExportResult Export(string html, PdfExportOptions options, IFontProvider fonts, IImageSource images, IImageResolver resolver, string? baseUrl, Func<string, byte[]?>? resources, Stream output, IReadOnlyList<string> notes, Action<PagedDocument>? paged = null, CancellationToken cancellationToken = default)
    {
        var setup = options.EffectivePage;
        setup.Validate();
        var diagnostics = new List<string>(notes);
        var replaced = new PageImageSizes(images);
        var output0 = new PdfOutputOptions { Tagged = options.Tagged, Title = options.Title, Language = options.Language, LeaveOpen = true, Creator = "OneApp" };
        int pages;
        if (options.PrintStyles)
        {
            pages = Paged(html, setup, output0, fonts, images, replaced, resolver, baseUrl, resources, output, diagnostics, paged, cancellationToken);
        }
        else
        {
            pages = Screen(html, setup, output0, fonts, images, replaced, resolver, baseUrl, resources, output, diagnostics, cancellationToken);
        }

        return new PdfExportResult(pages, diagnostics);
    }

    private static int Paged(string html, PdfPageSetup setup, PdfOutputOptions o, IFontProvider fonts, IImageSource images, IResourceResolver replaced, IImageResolver resolver, string? baseUrl, Func<string, byte[]?>? resources, Stream output, List<string> diagnostics, Action<PagedDocument>? paged, CancellationToken ct)
    {
        var pagedOptions = new PagedOptions(fonts)
        {
            DefaultPage = new PageGeometry(setup.Width, setup.Height, setup.MarginTop, setup.MarginRight, setup.MarginBottom, setup.MarginLeft),
            Images = images,
            Replaced = replaced,
            BaseUrl = baseUrl,
            Resources = resources,
            MaxPages = o.MaxPages,
        };
        var doc = PagedDocument.Create(html, pagedOptions, ct);
        paged?.Invoke(doc);
        if (doc.Truncated)
        {
            throw new PdfRenderException("The document would have more than " + o.MaxPages + " pages.");
        }

        var list = new DisplayList();
        var painter = new Painter();
        doc.PaintContent(list, painter, o.Tagged, ct);
        AddAll(diagnostics, doc.Diagnostics);
        AddAll(diagnostics, painter.Diagnostics.Items);
        o = Complete(o, doc.Content);
        using var writer = new DisplayListPdfWriter(output, o, resolver);
        var names = new List<string>(doc.Destinations.Count);
        foreach (var d in doc.Destinations)
        {
            names.Add(d.Name);
        }

        writer.DeclareDestinations(names);
        var next = 0;
        for (var i = 0; i < doc.PageCount; i++)
        {
            var p = doc.GetPage(i);
            var g = p.Geometry;
            var ps = new PdfPageSetup(g.Width, g.Height, g.MarginTop, g.MarginRight, g.MarginBottom, g.MarginLeft) { Rotation = g.Rotation };
            writer.AddPage(list, ps, p.ContentRegion, doc.GetPageLayer(i, ct), ct);
            for (; next < doc.Destinations.Count && doc.Destinations[next].PageIndex == i; next++)
            {
                writer.AddDestination(doc.Destinations[next].Name, i, ps, doc.Destinations[next].Y);
            }
        }

        writer.Finish(ct);
        AddAll(diagnostics, writer.Diagnostics.Items);
        return doc.PageCount;
    }

    // The screen's style rules, laid out at the page area's width and cut into pages of its height: no @page rules, margin boxes or print rules.
    private static int Screen(string html, PdfPageSetup setup, PdfOutputOptions o, IFontProvider fonts, IImageSource images, IResourceResolver replaced, IImageResolver resolver, string? baseUrl, Func<string, byte[]?>? resources, Stream output, List<string> diagnostics, CancellationToken ct)
    {
        double cw = setup.ContentWidth, ch = setup.ContentHeight;
        var page = HtmlPage.Create(html, new HtmlPageOptions(fonts)
        {
            ViewportWidth = cw,
            ViewportHeight = ch,
            BaseUrl = baseUrl,
            StylesheetBytes = resources,
            Replaced = replaced,
            Images = images,
            DevicePixelRatio = 1,
            Scrollbars = ScrollbarMode.Hidden,
        }, ct);
        var count = PageFragmentation.Paginate(page.Fragments, cw, ch, ct);
        if (count > o.MaxPages)
        {
            throw new PdfRenderException("The document would have more than " + o.MaxPages + " pages.");
        }

        var list = new DisplayList();
        var painter = new Painter();
        painter.Paint(page.Fragments, list, new PaintOptions(cw, ch) { Scroll = page.Scroll, Images = images, Fonts = fonts, DevicePixelRatio = 1, Tags = o.Tagged, BaseUrl = baseUrl }, ct);
        AddAll(diagnostics, page.Styled.Diagnostics.Items);
        AddAll(diagnostics, painter.Diagnostics.Items);
        o = Complete(o, page);
        using var writer = new DisplayListPdfWriter(output, o, resolver);
        var stride = PageFragmentation.PageStride(cw);
        for (var i = 0; i < count; i++)
        {
            writer.AddPage(list, setup, new RectF((float)(i * stride), 0, (float)cw, (float)ch), null, ct);
        }

        writer.Finish(ct);
        AddAll(diagnostics, writer.Diagnostics.Items);
        return count;
    }

    private static void AddAll(List<string> into, IEnumerable<Diagnostic> items)
    {
        foreach (var d in items)
        {
            into.Add(d.Kind + ": " + d.Message);
        }
    }

    // The title and language the document names itself, unless the caller gave them.
    private static PdfOutputOptions Complete(PdfOutputOptions o, HtmlPage page)
    {
        var title = o.Title;
        var lang = o.Language;
        var root = page.Document.DocumentElement;
        if (!root.IsNull)
        {
            if (title is null)
            {
                var t = root.QuerySelector("title");
                var text = t.IsNull ? null : t.TextContent?.Trim();
                title = string.IsNullOrEmpty(text) ? null : text;
            }

            if (lang is null)
            {
                var l = root.GetAttribute("lang");
                lang = string.IsNullOrWhiteSpace(l) ? null : l.Trim();
            }
        }

        return new PdfOutputOptions
        {
            Title = title,
            Language = lang,
            Author = o.Author,
            Subject = o.Subject,
            Keywords = o.Keywords,
            Creator = o.Creator,
            CreationDate = o.CreationDate,
            Tagged = o.Tagged,
            Profile = o.Profile,
            Compress = o.Compress,
            DocumentId = o.DocumentId,
            RasterDpi = o.RasterDpi,
            MaxPages = o.MaxPages,
            Links = o.Links,
            LeaveOpen = o.LeaveOpen,
        };
    }
}
