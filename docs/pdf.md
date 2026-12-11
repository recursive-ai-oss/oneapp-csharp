# Exporting a window or an element to PDF

`AppWindow.ExportPdf` writes the page a window shows, or one element of it, to a PDF **as it is now**: the same document the window draws, with the values people typed or chose, not the template it started from. The report on screen is the PDF you get. It is written with `RecursiveAI.OneRender.Pdf`: a tagged PDF with real text (selectable, searchable, readable by screen readers), vector shapes and subsetted fonts.

This is native only. A component running in the browser (`RecursiveAI.OneApp.Browser`) is printed to PDF by the browser itself.

## Example

A small report form whose filled values end up in the file. The button is part of the page, so it is in the PDF too; export an element with `ref` to leave such controls out.

`Inspection.html`

```html
<main>
  <h1>Inspection report</h1>
  <p><label for="site">Site</label> <input id="site" type="text" bind:value="Site" /></p>
  <p><label for="notes">Notes</label> <textarea id="notes" bind:value="Notes"></textarea></p>
  <p><label><input id="passed" type="checkbox" bind:checked="Passed" /> Passed</label></p>
  <button id="export" on:click="Export">Export PDF</button>
</main>
```

`Inspection.cs`

```csharp
using OneUI.Components;

public partial class Inspection
{
    [State]
    public partial string Site { get; set; }

    [State]
    public partial string Notes { get; set; }

    [State]
    public partial bool Passed { get; set; }

    public Action? ExportRequested { get; set; }

    public Inspection()
    {
        Site = "";
        Notes = "";
    }

    private void Export() => ExportRequested?.Invoke();
}
```

`Program.cs`

```csharp
using OneApp;

var report = new Inspection();
using var host = AppHost.Create(new AppOptions(report) { Title = "Inspection", AppId = "org.example.Inspection" });
report.ExportRequested = () => host.MainWindow.ExportPdf("inspection.pdf");
host.Run();

```

`ExportPdf` runs on the thread of the host's loop, which is where an event handler runs. From another thread call `host.Post(() => ...)`.

## A multi-page report: table, header, footer, page numbers

A long table breaks between rows, never inside one, and its `thead` (and `tfoot`) repeat on every page. A running header and a "Page X of Y" footer are `@page` margin boxes with `counter(page)` and `counter(pages)`. A component stylesheet cannot hold `@page` rules, so they go in `PdfExportOptions.StyleSheet`, CSS added after the page's own for this export only. `break-before: page` starts a new page, and `@media print` rules in the component's stylesheet apply to the export (see below).

`TableReport.html`

```html
<main class="report">
  <h1>Parts ledger</h1>
  <table>
    <thead>
      <tr><th>No.</th><th>Part</th><th>Qty</th></tr>
    </thead>
    <tbody>
      <template each="{Rows}" item="r" key="{r}">
        <tr><td>{r}</td><td>Part {r}</td><td>{r}</td></tr>
      </template>
    </tbody>
    <tfoot>
      <tr><td colspan="3">End of ledger</td></tr>
    </tfoot>
  </table>
  <h2 class="appendix">Appendix</h2>
  <p>Appendix text starts a new page.</p>
</main>
```

`TableReport.css`

```css
.report { font: 12px sans-serif; }
table { width: 100%; border-collapse: collapse; }
th, td { border-bottom: 1px solid #ccc; padding: 3px 6px; text-align: left; }
.appendix { break-before: page; }
```

`TableReport.cs`

```csharp
using OneUI.Components;

public partial class TableReport
{
    /// <summary>Page size and margins, a running header and a "Page X of Y" footer: rules for the PDF only.</summary>
    public const string PrintStyles = """
        @page {
          size: A4;
          margin: 25mm 20mm;
          @top-left { content: "Parts ledger"; }
          @bottom-right { content: "Page " counter(page) " of " counter(pages); }
        }
        """;

    [State]
    public partial List<int> Rows { get; set; }

    public TableReport() => Rows = [.. Enumerable.Range(1, 130)];
}
```

`Program.cs`

```csharp
using OneApp;

using var host = AppHost.Create(new AppOptions(new TableReport()) { Title = "Parts ledger", AppId = "org.example.Ledger" });
host.MainWindow.ExportPdf("ledger.pdf", new PdfExportOptions { StyleSheet = TableReport.PrintStyles });

```

`pdfinfo ledger.pdf` reports 5 pages; `pdftotext -layout` shows "Parts ledger" at the top of every page, the column titles `No. Part Qty` again at the top of each page of the table, whole rows only, and "Page 1 of 5" through "Page 5 of 5" at the bottom, with the appendix alone on the last page.

## The API

All members are on `AppWindow` and run on the UI thread. `AppHost` has the same `ExportPdf(Stream)`, `ExportPdf(string)` and `ExportPdfBytes()` for its first window.

| Call | Exports |
|---|---|
| `ExportPdf(Stream output, PdfExportOptions? options = null)` | the window's page; the stream is left open and not rewound |
| `ExportPdf(string path, PdfExportOptions? options = null)` | the window's page to a file, creating its folder; the file appears only when the export succeeded |
| `ExportPdfBytes(PdfExportOptions? options = null)` | the window's page as bytes |
| `ExportPdf(ElementRef element, Stream\|string, options)` and `ExportPdfBytes(ElementRef, options)` | one element and everything inside it |

They return a `PdfExportResult(PageCount, Diagnostics)`: the number of pages and one line for each thing the engine approximated or left out (a CSS feature a PDF cannot express, an image it did not find). `ExportPdfBytes` returns the bytes only; to have the diagnostics too, export to a `MemoryStream`.

An export throws `InvalidOperationException` when the window is closed, when called from another thread, or when an `ElementRef` is not bound to an element of this window (not mounted yet, removed, or from another window). It throws `ArgumentOutOfRangeException` for a page size or margins that leave no room, and `OneRender.Pdf.PdfRenderException` for a document of more than 100,000 pages.

### Options (`PdfExportOptions`)

| Option | Default | |
|---|---|---|
| `Page` | Letter where the current culture's region uses it (the United States, Canada, Mexico and a few others), otherwise A4 | `PdfPageSetup` (OneRender.Pdf): size and margins in CSS pixels, 96 per inch; `PdfPageSetup.A4` and `.Letter` have 48 px margins. An `@page { size; margin }` rule wins when `PrintStyles` is on |
| `StyleSheet` | none | CSS added after the page's styles for the export only: `@page` rules with page-margin boxes (running header, footer, `counter(page)`, `counter(pages)`), named pages, print-only tweaks |
| `Tagged` | true | write the structure tree: headings, paragraphs, lists, tables, links, form controls |
| `Title`, `Language` | the page's `<title>` and the root element's `lang` | document metadata |
| `PrintStyles` | true | apply `@media print` and `@page` rules, page-margin boxes, forced breaks and `break-inside`, as a browser does when it prints. False uses the screen's style rules and cuts the content into pages of `Page` |

## What goes in

The export starts from the window's live document and writes it out again with the state that does not live in attributes put back:

- **Form controls.** Text, number, search, email, url, tel and password fields and text areas hold what was typed or set, whether or not a binding carries it. Checkboxes and radio buttons are drawn checked or not as they are, a `<select>` shows its chosen option, and a range shows its value. A `contenteditable` element's text is in the document already.
- **What the page shows.** Conditionals and lists as they are rendered now, component styles (scoped sheets), linked sheets the app supplies, the theme: custom properties set on the root and a theme class such as the kit's dark mode, `light-dark()` and `color-scheme`.
- **Fonts and images.** The fonts the app registered, images registered with the app, `data:` images and the host image source. Vector images (SVG) are written as vectors where the PDF can express them and as 192 dpi pictures otherwise.
- **The whole page.** Not the scrolled viewport. A box that scrolls on screen (`overflow: auto` or `scroll` with more content than it shows) is written at its full height, and so are the boxes around it that were given a fixed height, such as an app shell of `height: 100vh` whose middle scrolls. A box that clips on purpose (`overflow: hidden`, `line-clamp`, an ellipsis) is left as it is.

A password field is written as the bullets the window shows, and its text is not in the file.

### One element

`ExportPdf(element, ...)` writes the element on its own, with the document's styles. Its ancestors are kept as bare boxes with their classes and attributes, so a rule such as `.dark .card`, inherited text properties and custom properties still apply, but their own padding, width, background and borders are not drawn. The element is laid out at the width of the page's content area, not at the width it has on screen.

## Layout, pages and print rules

The content is laid out at the page's content width (the page minus margins), so a responsive page is laid out for paper, and `vh`, `vw` and media queries see the page area. Pages break between blocks, between lines and between table rows; a table's header rows repeat. With `PrintStyles` on, a page can add `@media print` rules to hide controls (`.no-print { display: none }`), `@page` rules for size and margins, and running headers and page numbers in page-margin boxes. The window is not changed.

## From tests and tools

The harness verb `export_pdf` and the command `oneapp export-pdf` do the same on a running app, headless or not, after the harness has clicked and typed (see [harness.md](harness.md)):

```
oneapp type "North pier" --into "#site"
oneapp export-pdf --out report.pdf
oneapp export-pdf --selector "#summary" --page letter --margin 24 --out summary.pdf
```

The file is written where the app runs, which is on the device for an app on a phone.

## Limits

- Not a form: the fields are drawn, not written as fillable AcroForm fields.
- Not drawn: the caret, the text selection and focus rings; hover and pressed states; open popups (a dropdown's list, a tooltip); the content of a `canvas` the app draws on (it is a blank box of its size) and of a host image source that gives no pixels.
- `<input type="date">`, `time` and the other date and time types are drawn as the window draws them, as a small collapsed box without their value, because the engine has no widget for them yet. Show the value in text where it must appear in print.
- A PDF cannot hold what a blurred shadow, a filter or an inline SVG draws as vectors; those are written as pictures, and the diagnostics name each one.
- Layout is OneRender's, as in the window. A difference from a browser's print layout is a OneRender difference.
- Content in a shadow root, `iframe` content and `<template>` content are not written.
- Printing uses the same layout through the system's dialog: [printing.md](printing.md).

## Signing the file

A saved export can be signed with OnePdf (`PdfDocument.Open(bytes, new PdfOpenOptions { AllowEditing = true }).Sign(...)`) and its signatures checked with `VerifySignatures`. On Android the runtime's X.509 and RSA/ECDSA classes are not usable, so OneApp gives OnePdf the platform's own signatures: sign with `PdfSigningCredential.FromPkcs8(certificateDer, privateKeyPkcs8)` (RSA with PKCS#1 or PSS, or EC P-256), and a checked file reports its chain as `Unknown`. `samples/Network` does this on a phone; details in [mobile.md](mobile.md#network-and-cryptography-on-android).
