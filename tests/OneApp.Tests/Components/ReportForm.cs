using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A form with each kind of control, for the PDF export tests.</summary>
public partial class ReportForm
{
    [State]
    public partial string Name { get; set; }

    [State]
    public partial bool Urgent { get; set; }

    [State]
    public partial List<string> Findings { get; set; }

    /// <summary>The component's root element.</summary>
    public ElementRef Root { get; } = new();

    /// <summary>The findings list.</summary>
    public ElementRef List { get; } = new();

    public ReportForm()
    {
        Name = "";
        Findings = [];
    }
}
