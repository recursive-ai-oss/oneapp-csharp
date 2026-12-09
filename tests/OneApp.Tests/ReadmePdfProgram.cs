namespace OneApp.Tests;

/// <summary>The programs the PDF documentation shows. They are compiled so the text stays true; the tests run the same components headlessly.</summary>
internal static class ReadmePdfProgram
{
    public static void Run()
    {
        // snippet:begin
        var report = new Inspection();
        using var host = AppHost.Create(new AppOptions(report) { Title = "Inspection", AppId = "org.example.Inspection" });
        report.ExportRequested = () => host.MainWindow.ExportPdf("inspection.pdf");
        host.Run();
        // snippet:end
    }

    public static void RunLedger()
    {
        // ledger:begin
        using var host = AppHost.Create(new AppOptions(new TableReport()) { Title = "Parts ledger", AppId = "org.example.Ledger" });
        host.MainWindow.ExportPdf("ledger.pdf", new PdfExportOptions { StyleSheet = TableReport.PrintStyles });
        // ledger:end
    }
}
