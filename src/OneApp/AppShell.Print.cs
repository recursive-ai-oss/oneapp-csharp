using OnePlatform.Printing;

namespace OneApp;

// The print dialog and the print job, through OnePlatform's print service, or the stand-in when the app runs headless.
public sealed partial class AppShell
{
    private PrintService? _print;

    private PrintService Printing => _print ??= new PrintService(_host.Post, OperatingSystem.IsLinux() ? SessionBus : null);

    // Shows the system's print dialog, or with dialog false (Windows and macOS) opens the printer the settings name. Null when the user cancelled the dialog.
    // Runs on the UI thread and completes there.
    internal Task<IPrintTarget?> ShowPrintDialogAsync(PrintDialogOptions options, bool dialog, string? outputFile, CancellationToken cancellationToken) =>
        OnUi<IPrintTarget?>(async ct =>
        {
            if (IsSimulated)
            {
                return Simulation.Printer.Ask(options);
            }

            if (!dialog)
            {
                return new SystemPrintTarget(Printing.OpenSession(options.Initial ?? new PrintSettings()), outputFile);
            }

            var result = await Printing.ShowDialogAsync(options, ct).ConfigureAwait(false);
            return result.Session is { } session ? new SystemPrintTarget(session, outputFile) : null;
        }, cancellationToken, discard: target => target?.Dispose(), caller: "Print");
}

/// <summary>Where a laid-out document goes after the dialog: the system's print session, or the stand-in a headless app has.</summary>
internal interface IPrintTarget : IDisposable
{
    PrintSettings Settings { get; }

    Task<(bool Cancelled, int Pages)> PrintAsync(PrintDocument document, CancellationToken cancellationToken);
}

internal sealed class SystemPrintTarget(PrintSession session, string? outputFile) : IPrintTarget
{
    public PrintSettings Settings => session.Settings;

    public async Task<(bool Cancelled, int Pages)> PrintAsync(PrintDocument document, CancellationToken cancellationToken)
    {
        var job = await session.PrintAsync(document, outputFile is null ? null : new PrintJobOptions { OutputFile = outputFile }, cancellationToken).ConfigureAwait(false);
        // The Linux portal counts the pages itself and does not say how many: the pages the person's range names out of the document are what it prints.
        return (job.Cancelled, job.Cancelled || job.PagesSent > 0 ? job.PagesSent : PagesIn(session.Settings.PageRanges, document.PageCount));
    }

    /// <summary>How many pages a range list names out of a document of <paramref name="pageCount"/> pages; all of them when there is no list. Overlapping ranges count a page once.</summary>
    internal static int PagesIn(IReadOnlyList<PageRange>? ranges, int pageCount)
    {
        if (ranges is not { Count: > 0 })
        {
            return pageCount;
        }

        var wanted = new bool[Math.Max(pageCount, 0) + 1];
        foreach (var r in ranges)
        {
            for (var page = Math.Max(r.First, 1); page <= Math.Min(r.Last, pageCount); page++)
            {
                wanted[page] = true;
            }
        }

        return wanted.Count(w => w);
    }

    public void Dispose() => session.Dispose();
}
