using OneUI.Components;

namespace OneApp.Tests;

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
