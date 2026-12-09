using OneApp;
using InspectionApp;
using OnePlatform;

// A report form whose filled values end up in a PDF: type into the fields, tick the box, press Export PDF.
//
//   Inspection                 open the window; the button writes inspection.pdf next to where it runs
//   Inspection --self-check F  headless: fill the form, export to the file F, print the page count (no GPU or display needed)
if (args is ["--self-check", var file])
{
    var form = new Inspection();
    using var headless = AppHost.Create(new AppOptions(form) { Title = "Inspection", Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 700, Height = 500 });
    headless.Step(0);
    form.Site = "North pier";
    form.Notes = "Rust on rail";
    form.Passed = true;
    headless.Step(0);
    var result = headless.ExportPdf(file);
    Console.WriteLine($"pages={result.PageCount} diagnostics={result.Diagnostics.Count}");
    return 0;
}

var report = new Inspection();
using var host = AppHost.Create(new AppOptions(report) { Title = "Inspection", AppId = "org.example.Inspection" });
report.ExportRequested = () => host.MainWindow.ExportPdf("inspection.pdf");
host.Run();
return 0;
