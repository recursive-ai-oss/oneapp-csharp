using System.Globalization;
using OneRender.Pdf;

namespace OneApp;

/// <summary>How a window or an element is exported to PDF (<see cref="AppWindow.ExportPdf(Stream, PdfExportOptions?)"/>).</summary>
public sealed class PdfExportOptions
{
    /// <summary>
    /// Page size and margins in CSS pixels (96 per inch). Null, the default, is <see cref="PdfPageSetup.Letter"/> where the current culture's region
    /// uses Letter paper (the United States, Canada, Mexico and a few others) and <see cref="PdfPageSetup.A4"/> everywhere else. An <c>@page</c>
    /// rule in the page's styles overrides it when <see cref="PrintStyles"/> is on.
    /// </summary>
    public PdfPageSetup? Page { get; init; }

    /// <summary>Whether the file carries a structure tree (headings, paragraphs, lists, tables) for readers and accessibility tools. Default true.</summary>
    public bool Tagged { get; init; } = true;

    /// <summary>The document title. Null uses the page's <c>&lt;title&gt;</c> when it has one.</summary>
    public string? Title { get; init; }

    /// <summary>The document language tag (<c>en</c>, <c>de-CH</c>). Null uses the <c>lang</c> attribute of the page's root element.</summary>
    public string? Language { get; init; }

    /// <summary>
    /// Whether the page's <c>@media print</c> rules, <c>@page</c> rules and print-only page features (margin boxes, forced breaks) apply, as they do
    /// when a browser prints. Default true. False lays the content out with the screen's style rules and cuts it into pages of <see cref="Page"/>.
    /// </summary>
    public bool PrintStyles { get; init; } = true;

    /// <summary>
    /// CSS added after the page's own styles for this export only. It is where print-only rules go that a component stylesheet cannot hold:
    /// <c>@page</c> rules with page-margin boxes (running headers and footers, <c>counter(page)</c> and <c>counter(pages)</c>), named pages, and
    /// anything that should apply to the PDF and not to the window. Null for none. It applies whatever <see cref="PrintStyles"/> says, so with
    /// <see cref="PrintStyles"/> off leave <c>@page</c> rules out.
    /// </summary>
    public string? StyleSheet { get; init; }

    internal PdfPageSetup EffectivePage => Page ?? DefaultPage();

    // Letter is the paper of the Americas' north and a few neighbours; the rest of the world prints on A4. The region comes from the culture
    // the process runs in, so an invariant (or unknown) culture gives A4.
    private static PdfPageSetup DefaultPage()
    {
        string region;
        try
        {
            region = new RegionInfo(CultureInfo.CurrentCulture.Name).TwoLetterISORegionName;
        }
        catch (ArgumentException)
        {
            return PdfPageSetup.A4;
        }

        return region is "US" or "CA" or "MX" or "CL" or "CO" or "VE" or "PH" or "GT" or "CR" or "PA" or "DO" or "PR" ? PdfPageSetup.Letter : PdfPageSetup.A4;
    }
}

/// <summary>What an export wrote.</summary>
/// <param name="PageCount">The number of pages in the file.</param>
/// <param name="Diagnostics">What the export approximated or left out, one line each (a feature the PDF writer cannot express, an image that was not found). Empty when nothing was.</param>
public sealed record PdfExportResult(int PageCount, IReadOnlyList<string> Diagnostics);
