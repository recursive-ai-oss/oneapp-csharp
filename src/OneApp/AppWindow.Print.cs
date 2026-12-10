using OneApp.Rendering;
using OnePlatform.Printing;
using OneRender.Paged;
using OneRender.Pdf;

namespace OneApp;

/// <summary>Choices for <see cref="AppWindow.PrintAsync"/>.</summary>
public sealed class PrintOptions
{
    /// <summary>The job's name in the printer's queue. Default: the page's title, or the window's title when the page has none.</summary>
    public string? Title { get; init; }

    /// <summary>What the print dialog starts with (printer, copies, paper, orientation); null starts from the system's defaults.</summary>
    public PrintSettings? Initial { get; init; }

    /// <summary>
    /// Whether to show the system's print dialog. Default true. False prints at once with <see cref="Initial"/> on the printer it names (or the default one), for a fixed report
    /// or a test; it is available on Windows and macOS, and on Linux fails with <see cref="OnePlatform.Shell.ShellUnavailableException"/>, because the print portal prints only
    /// with the choices one of its dialogs returned.
    /// </summary>
    public bool ShowDialog { get; init; } = true;

    /// <summary>
    /// A file to print into instead of a printer, such as the file Windows' "Microsoft Print to PDF" printer writes without asking for a name. Windows and macOS only; on Linux
    /// the job fails with <see cref="OnePlatform.Shell.ShellUnavailableException"/> (the portal's dialog offers printing to a file itself). Null prints to the printer.
    /// </summary>
    public string? OutputFile { get; init; }
}

/// <summary>How a print ended when it did not fail: <see cref="AppWindow.PrintAsync"/> throws for failures.</summary>
/// <param name="Cancelled">True when the user closed the print dialog or backed out in the system's print window; nothing was printed.</param>
/// <param name="Pages">The number of pages handed to the printer (the user's page range applied); 0 when cancelled.</param>
/// <param name="Settings">What the user chose in the dialog, or null when cancelled.</param>
public sealed record PrintResult(bool Cancelled, int Pages, PrintSettings? Settings);

// Printing, as a browser's: the current page is laid out for paper with its @media print and @page rules (the paged layout ExportPdf uses), after the system's
// print dialog has said which paper and orientation.
public sealed partial class AppWindow
{
    private bool _printing;
    private bool _printShortcut = true;

    /// <summary>Whether Ctrl and P (Command and P on macOS) print the page, unless the page cancels the key. Default true; <see cref="AppOptions.PrintShortcut"/> sets it for new windows.</summary>
    public bool PrintShortcut
    {
        get => _printShortcut;
        set => _printShortcut = value;
    }

    /// <summary>
    /// Raised on the UI thread after the user accepted the print dialog and before the page is laid out for paper, so a handler can reveal or hide what should or
    /// should not print. The page's own <c>beforeprint</c> listeners on <c>window</c> run first. Always followed by <see cref="AfterPrint"/>.
    /// </summary>
    public event Action? BeforePrint;

    /// <summary>Raised on the UI thread when the print is over, whether it printed, was cancelled in the system's window or failed, so a handler can undo what <see cref="BeforePrint"/> did. The page's <c>afterprint</c> listeners run after it.</summary>
    public event Action? AfterPrint;

    /// <summary>Raised on the UI thread when a print the keyboard started (see <see cref="PrintShortcut"/>) ended, with how.</summary>
    public event Action<PrintResult>? PrintCompleted;

    /// <summary>Raised on the UI thread when a print the keyboard started failed, with the typed error <see cref="PrintAsync"/> would have thrown.</summary>
    public event Action<Exception>? PrintFailed;

    /// <summary>
    /// Prints the page: shows the system's print dialog, lays the page out for the paper and orientation chosen with its <c>@media print</c> and <c>@page</c> rules,
    /// and sends it to the printer (Linux through the Print portal, Windows through the print dialog and spooler, macOS through the print panel). The whole page prints,
    /// not only the part the window shows. See <c>docs/printing.md</c>.
    /// </summary>
    /// <param name="options">The job's name and the dialog's starting choices; null for the defaults.</param>
    /// <param name="cancellationToken">Closes the dialog where the system allows it (Linux) and stops waiting for the job.</param>
    /// <returns>How it ended: printed, or cancelled by the user. Cancelling is not an error.</returns>
    /// <exception cref="InvalidOperationException">The window is closed, the call is not on the thread that runs the host's loop (see <see cref="AppHost.Post"/>), or this window is already printing.</exception>
    /// <exception cref="OnePlatform.Shell.ShellUnavailableException">The system has no printing service (on Linux a missing Print portal says what to install; <see cref="OnePlatform.Shell.PortalUnavailableException"/>), or this is a phone.</exception>
    /// <exception cref="PrintException">The system refused or failed the job (<see cref="PrintFailure"/> says how).</exception>
    /// <exception cref="OneRender.Pdf.PdfRenderException">The page would need more than 100,000 sheets.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<PrintResult> PrintAsync(PrintOptions? options = null, CancellationToken cancellationToken = default)
    {
        ThrowIfCannotExport();
        if (_printing)
        {
            throw new InvalidOperationException("This window is already printing.");
        }

        _printing = true;
        try
        {
            var title = options?.Title ?? PageTitle() ?? _host.Options.Title;
            var dialog = new PrintDialogOptions
            {
                Title = title,
                // The platform layer names the parent in the form each system wants (exported toplevel, X11 id, Win32 handle), so the dialog is modal to this window.
                Window = Window,
                Initial = options?.Initial,
            };
            var target = await _host.Shell.ShowPrintDialogAsync(dialog, options?.ShowDialog ?? true, options?.OutputFile, cancellationToken).ConfigureAwait(true);
            if (target is null)
            {
                return new PrintResult(true, 0, null);
            }

            using (target)
            {
                return await PrintToAsync(target, title, cancellationToken).ConfigureAwait(true);
            }
        }
        finally
        {
            _printing = false;
        }
    }

    private async Task<PrintResult> PrintToAsync(IPrintTarget target, string title, CancellationToken cancellationToken)
    {
        // The page hears beforeprint when the person has chosen and the layout for paper is about to be made, and afterprint once it is over however it ended.
        _screen.DispatchWindowEvent("beforeprint");
        BeforePrint?.Invoke();
        var resolver = _screen.Options.Images;
        var rasterScale = resolver?.RasterScale ?? 1f;
        try
        {
            ThrowIfCannotExport();
            using var pdf = new MemoryStream();
            PagedDocument? paged = null;
            var result = ExportCore(default, pdf, new PdfExportOptions { Page = PageFor(target.Settings), Title = title, Tagged = true, PrintStyles = true }, doc => paged = doc);
            PrintPages? sheets = null;
            if (OperatingSystem.IsWindows() && paged is not null && resolver is not null)
            {
                // GDI prints bitmaps: the pages are drawn on request at the printer's resolution, and the vector images in them at that resolution too.
                sheets = new PrintPages(paged, resolver);
                resolver.RasterScale = 4f;
            }

            var document = new PrintDocument { Title = title, Pdf = pdf.ToArray(), PageCount = result.PageCount, RenderPage = sheets is null ? null : sheets.Render };
            var (cancelled, pages) = await target.PrintAsync(document, cancellationToken).ConfigureAwait(true);
            return new PrintResult(cancelled, pages, cancelled ? null : target.Settings);
        }
        finally
        {
            if (resolver is not null)
            {
                resolver.RasterScale = rasterScale;
            }

            AfterPrint?.Invoke();
            _screen.DispatchWindowEvent("afterprint");
        }
    }

    // The page title, or null when it has none.
    private string? PageTitle()
    {
        if (_screen.Interactive?.Page.Document.DocumentElement is not { IsNull: false } root)
        {
            return null;
        }

        var element = root.QuerySelector("title");
        var text = element.IsNull ? null : element.TextContent?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    // The paper from the dialog's choices: its size in CSS pixels (96 to the inch; settings are in points), turned to the orientation chosen, with the
    // usual half-inch margins unless the page's @page rules say otherwise. No size chosen leaves the culture's default paper.
    internal static PdfPageSetup PageFor(PrintSettings settings)
    {
        var basis = new PdfExportOptions().EffectivePage;
        if (settings.PaperWidthPoints <= 0 || settings.PaperHeightPoints <= 0)
        {
            return Rotate(basis, settings.Orientation);
        }

        var width = settings.PaperWidthPoints * 96 / 72;
        var height = settings.PaperHeightPoints * 96 / 72;
        var margin = Math.Min(48, Math.Min(width, height) / 4);
        return Rotate(new PdfPageSetup(width, height, margin, margin, margin, margin), settings.Orientation);
    }

    private static PdfPageSetup Rotate(PdfPageSetup page, PrintOrientation orientation)
    {
        var landscape = orientation is PrintOrientation.Landscape or PrintOrientation.ReverseLandscape;
        return landscape == page.Width > page.Height
            ? page
            : new PdfPageSetup(page.Height, page.Width, page.MarginLeft, page.MarginTop, page.MarginRight, page.MarginBottom);
    }

    // Ctrl and P (Command and P on macOS) alone, as browsers do. Starts a print that reports through PrintCompleted and PrintFailed.
    private bool TryPrintKey(in OnePlatform.PlatformEvent e, string domKey)
    {
        if (!_printShortcut || e.Kind != OnePlatform.PlatformEventKind.KeyDown || (e.Modifiers & OnePlatform.KeyModifiers.Shift) != 0 || !IsCommandChord(e.Modifiers) || !string.Equals(domKey, "p", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (_printing)
        {
            return true;
        }

        _ = PrintFromKeyAsync();
        return true;
    }

    private async Task PrintFromKeyAsync()
    {
        try
        {
            var result = await PrintAsync().ConfigureAwait(true);
            PrintCompleted?.Invoke(result);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            PrintFailed?.Invoke(ex);
        }
    }
}
