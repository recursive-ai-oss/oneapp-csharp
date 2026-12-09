using OneUI.Components;

namespace OneApp.Tests;

/// <summary>Two text fields and a button, to move focus through.</summary>
public partial class TabStops
{
    [State]
    public partial int Presses { get; set; }

    private void Bump() => Presses++;
}
