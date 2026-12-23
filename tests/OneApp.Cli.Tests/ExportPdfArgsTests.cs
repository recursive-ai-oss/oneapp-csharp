namespace OneApp.Cli.Tests;

public sealed class ExportPdfArgsTests
{
    [Fact]
    public void ExportPdfSwitchesTakeNoValue()
    {
        var args = new CliArgs(["export-pdf", "--no-print-styles", "--title", "Cli title", "--untagged"]);
        var (_, json) = Verbs.Translate("export-pdf", args);
        Assert.Contains("\"printStyles\":false", json);
        Assert.Contains("\"tagged\":false", json);
        Assert.Contains("\"title\":\"Cli title\"", json);
    }
}
