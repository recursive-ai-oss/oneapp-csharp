# RecursiveAI.OneApp.Pdf

Shows PDF documents in a OneApp window's `iframe`, `object` and `embed` elements, drawn by OneImage's PDF renderer. Without it such an element stays an empty box; with it the element shows the document's pages one under the other, scrollable, at the element's width.

```csharp
using OneApp;
using OneApp.Pdf;

var options = new AppOptions(new MainPage())
{
    DocumentConverters = [new PdfDocumentConverter()],
    // Files outside the page's own folder and network addresses are the app's choice, as for any document in a frame.
    Documents = request => request.Address.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? DocumentAnswer.Allow : DocumentAnswer.Default,
};
```

```html
<embed src="report.pdf" type="application/pdf" style="width: 100%; height: 480px">
<object data="report.pdf#page=2" type="application/pdf" style="width: 100%; height: 480px"></object>
```

`#page=N` scrolls to a page. Pages are pictures drawn by `RecursiveAI.OneImage.Pdf` (safe C#, no native code), so their text cannot be selected and links inside the PDF do nothing. The package is separate so apps that show no PDFs do not carry the PDF engine. Native windows only; in the browser the page's own `embed` shows the PDF with the browser's viewer.

Source and issues: <https://github.com/recursive-ai-oss/oneapp-csharp>. Licensed under MIT OR Apache-2.0.
