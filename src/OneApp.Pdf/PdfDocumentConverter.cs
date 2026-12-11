using System.Globalization;
using System.Net;
using System.Text;
using OneImage;
using OneImage.Pdf;

namespace OneApp.Pdf;

/// <summary>How <see cref="PdfDocumentConverter"/> draws a PDF.</summary>
public sealed class PdfDocumentOptions
{
    /// <summary>The resolution pages are drawn at, in dots per inch of the page's size in points. A page is shown at 96 dpi of CSS size, so 144 (the default) draws 1.5 pixels per CSS pixel and stays sharp up to that scale. Must be finite and positive.</summary>
    public double Dpi { get; init; } = 144;

    /// <summary>The most pages shown, counted from the first; more are left out. Default 100. Each page is a picture held by the frame, so the limit bounds memory.</summary>
    public int MaxPages { get; init; } = 100;

    /// <summary>The largest PDF, in bytes, that is opened. Default 64 MiB.</summary>
    public long MaxBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>The colour behind and between the pages, as a CSS colour. Default <c>#525659</c>, a dark grey that the white pages stand out from.</summary>
    public string Background { get; init; } = "#525659";

    /// <summary>The password of encrypted documents; null tries the empty user password.</summary>
    public string? Password { get; init; }
}

/// <summary>
/// Shows PDF documents in <c>iframe</c>, <c>object</c> and <c>embed</c> elements. Register it with <see cref="AppOptions.DocumentConverters"/>:
/// the element then shows the document's pages one under the other, scrollable, at the element's width. A <c>#page=2</c> on the address scrolls to that page, as
/// in a browser. The pages are pictures: the text of a page cannot be selected in them, and links inside the PDF do nothing.
/// Pages are drawn by <c>RecursiveAI.OneImage.Pdf</c>, in safe C# with no native code; a file it cannot read leaves the element empty.
/// </summary>
public sealed class PdfDocumentConverter : IDocumentConverter
{
    private readonly PdfDocumentOptions _options;
    private readonly ImageConfiguration _configuration;
    private readonly string _background;

    /// <summary>Creates a converter.</summary>
    /// <param name="options">How to draw; null for the defaults.</param>
    /// <exception cref="ArgumentOutOfRangeException">The resolution is not positive and finite, or <see cref="PdfDocumentOptions.MaxPages"/> or <see cref="PdfDocumentOptions.MaxBytes"/> is below 1.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfDocumentOptions.Background"/> holds characters that are not part of a colour.</exception>
    public PdfDocumentConverter(PdfDocumentOptions? options = null)
    {
        _options = options ?? new PdfDocumentOptions();
        if (!double.IsFinite(_options.Dpi) || _options.Dpi <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The resolution must be positive and finite.");
        }

        if (_options.MaxPages < 1 || _options.MaxBytes < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "MaxPages and MaxBytes must be at least 1.");
        }

        _background = _options.Background;
        foreach (var c in _background)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '#' or '(' or ')' or ',' or '.' or '%' or ' ' or '/' or '-'))
            {
                throw new ArgumentException("The background is not a plain CSS colour.", nameof(options));
            }
        }

        _configuration = new ImageConfiguration().Add(new PdfFormat(new PdfRenderOptions { Dpi = _options.Dpi, PageCount = _options.MaxPages, Password = _options.Password }));
    }

    /// <inheritdoc />
    public long MaxBytes => _options.MaxBytes;

    /// <inheritdoc />
    /// <remarks>Safe to call from several threads. Pages are drawn one after the other on the calling thread.</remarks>
    public string? ToHtml(ReadOnlyMemory<byte> content, string address)
    {
        if (!LooksLikePdf(content.Span))
        {
            return null;
        }

        var pdf = Image.Load(content, new LoadOptions { Configuration = _configuration });
        var html = new StringBuilder(content.Length / 2 + 1024);
        var count = pdf.Frames.Count;
        html.Append("<!doctype html><html><head><meta charset=\"utf-8\"><style>")
            .Append("html{background:").Append(_background).Append('}')
            .Append("body{margin:0;padding:8px 0}")
            .Append("img{display:block;margin:0 auto 8px;max-width:calc(100% - 16px);height:auto;background:#fff;box-shadow:0 1px 4px rgba(0,0,0,.45)}")
            .Append("</style></head><body>");
        for (var i = 0; i < count; i++)
        {
            var page = pdf.Frames[i].ToImage();
            using var png = new MemoryStream();
            page.Save(png, PngFormat.Instance);
            var cssWidth = Math.Max(1, (int)Math.Round(page.Width * 96.0 / _options.Dpi));
            var number = (i + 1).ToString(CultureInfo.InvariantCulture);
            // The id is what "#page=2" scrolls to.
            html.Append("<img id=\"page=").Append(number).Append("\" alt=\"")
                .Append(WebUtility.HtmlEncode("Page " + number + " of " + count.ToString(CultureInfo.InvariantCulture)))
                .Append("\" width=\"").Append(cssWidth.ToString(CultureInfo.InvariantCulture))
                .Append("\" src=\"data:image/png;base64,").Append(Convert.ToBase64String(png.GetBuffer(), 0, (int)png.Length)).Append("\">");
        }

        return html.Append("</body></html>").ToString();
    }

    // The standard allows the header anywhere in the first kilobyte (ISO 32000-2, 7.5.2).
    private static bool LooksLikePdf(ReadOnlySpan<byte> bytes) => bytes[..Math.Min(bytes.Length, 1024)].IndexOf("%PDF-"u8) >= 0;
}
