# Printing

`AppWindow.PrintAsync` prints the window's page the way a browser's Ctrl+P does: it shows the system's print dialog, lays the whole page out for the paper and orientation the person chose, with the page's `@media print` and `@page` rules, and sends it to the printer. Ctrl and P (Command and P on macOS) call it; `AppOptions.PrintShortcut`, `AppWindowOptions.PrintShortcut` and `AppWindow.PrintShortcut` turn the key off for an app that prints from its own menu. A page that cancels the key keeps it.

```csharp
var result = await window.PrintAsync(new PrintOptions { Title = "Quarterly report" });
if (result.Cancelled) return;           // the person closed the dialog: not an error
Console.WriteLine($"{result.Pages} pages sent");
```

## What happens

1. The system's dialog opens through OnePlatform's print service: the XDG Print portal on Linux, the common print dialog and the spooler on Windows, the print panel on macOS. Nothing is laid out yet.
2. When the person accepts, the page hears `beforeprint` (on `window`) and `AppWindow.BeforePrint` runs, so a handler can reveal or hide what should or should not print.
3. The page is laid out with print rules on the paper size and orientation from the dialog (half-inch margins unless `@page` says otherwise; the culture's paper when the dialog names none) and written as a PDF, the same paged layout `ExportPdf` uses.
4. The document goes to the system: Linux and macOS take the PDF; Windows prints bitmaps, so the pages are drawn at the printer's resolution (up to 300 dpi) and centered, unstretched, on the sheet. The person's page range and copies apply in the system layer.
5. `AppWindow.AfterPrint` runs and the page hears `afterprint`, however the print ended.

## Results and errors

- `PrintResult.Cancelled` is true when the person closes the dialog or backs out in the system's own print window. `Pages` is what went to the printer: the pages of the document the person's range names (all of them without one). Windows and macOS count the copies they print themselves; on Linux the portal makes the copies, so they are not in the count.
- A missing printing service is `ShellUnavailableException` (on Linux `PortalUnavailableException`, which says what to install); a job the system refuses is `PrintException` with `PrintFailure.JobFailed`, `InvalidDocument` or `InvalidSettings`. A phone throws `ShellUnavailableException`.
- A print started by the keyboard reports through `AppWindow.PrintCompleted` and `PrintFailed`.
- One print at a time per window; a second call throws `InvalidOperationException`. Call on the UI thread.

A page prints on as many sheets as a browser's print of it makes. A box that is `min-height: 100vh` plus padding is taller than the sheet (in print `vh` is the sheet's height), so it takes a second sheet as it does in Chrome; use `box-sizing: border-box` on it.

## Without the dialog

`PrintOptions.ShowDialog = false` prints at once with `PrintOptions.Initial` (printer name, paper, copies) on Windows and macOS; `OutputFile` writes the job to a file instead of a printer (on Windows the "Microsoft Print to PDF" printer then asks for no name). Linux supports neither: the Print portal prints only with choices one of its dialogs returned.

## Headless and tests

A headless app's dialog and printer are stand-ins (`AppShell.IsSimulated`). The harness `print` verb answers the dialog (paper, orientation, or cancel) and keeps the printed PDF; `path` saves it. See [harness.md](harness.md).

## Browser

`BrowserHost.Print()` calls `window.print()`: the browser's dialog, its own print layout, its own `beforeprint` and `afterprint`.

## Not covered

- Page ranges and copies on macOS follow the print system's own rules.
- A component cannot bind `beforeprint` in markup yet (window-level events have no element to attach to); use `AppWindow.BeforePrint` and `AfterPrint`.
- Windows prints a bitmap per page, so text is not selectable in the printed output.
- The Windows dialog takes the printer's own paper; a document laid out for another size is fitted to the sheet.
