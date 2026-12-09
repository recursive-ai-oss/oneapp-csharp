using OneUI.Components;

namespace OneApp.Tests;

/// <summary>An app-shaped page: a fixed-height shell whose middle scrolls, for the PDF export tests.</summary>
public partial class ScrollShell
{
    [State]
    public partial List<string> Lines { get; set; }

    public ScrollShell() => Lines = [.. Enumerable.Range(1, 120).Select(i => $"Scrolled line {i:000}")];
}
