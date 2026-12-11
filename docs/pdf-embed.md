# PDF documents in `iframe`, `object` and `embed`

An `iframe`, `object` or `embed` shows HTML documents. A PDF needs a converter, in the separate package `RecursiveAI.OneApp.Pdf`, so apps that show no PDFs do not carry the PDF engine. Register it once:

```csharp
using OneApp;
using OneApp.Pdf;

var options = new AppOptions(new MainPage())
{
    DocumentConverters = [new PdfDocumentConverter(new PdfDocumentOptions { Dpi = 144, MaxPages = 100 })],
    // The usual rule for frames applies to the address: files in the page's folder are read, anything else is the app's choice.
    Documents = r => r.Address.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? DocumentAnswer.Allow : DocumentAnswer.Default,
};
```

```html
<embed src="report.pdf" type="application/pdf" style="width: 100%; height: 480px">
<object data="report.pdf#page=2" type="application/pdf" style="width: 100%; height: 480px"></object>
```

The element shows the pages one under the other on a grey ground, each at most the element's width, with the element's own scrollbar. `#page=N` opens at that page. The sources are those of any frame document: a file or bundled resource the rule lets through, or an `http:` or `https:` address the app allowed (fetched and drawn in the background; the frame fills in when it is ready). Pages are drawn by `RecursiveAI.OneImage.Pdf` in safe C#.

## Limits and what is not there

- Pages are pictures: text in them cannot be selected or searched, and links inside the PDF do nothing.
- `PdfDocumentOptions`: `Dpi` (default 144), `MaxPages` (100; later pages are left out), `MaxBytes` (64 MiB), `Background`, `Password`. A file that is encrypted without the password, damaged or not a PDF leaves the box empty.
- A file or `file:` address is drawn on the UI thread while the page is laid out, so a large PDF pauses the first frame that shows it; a network document is drawn in the background.
- A `data:` address with a PDF is not supported (the page engine accepts only HTML in `data:` frames).
- `IDocumentConverter` is the general hook (`AppOptions.DocumentConverters`, per window `AppWindowOptions.DocumentConverters`): any converter can turn another kind of document into HTML. A converter that returns null passes the document on to the next one and finally to the HTML reader.
- Native windows only. In the browser the real `embed` shows the PDF itself.
