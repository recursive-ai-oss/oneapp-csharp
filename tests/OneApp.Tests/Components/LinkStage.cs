using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A link whose own click listener takes it out of the page.</summary>
public partial class LinkStage
{
    [State]
    public partial bool Gone { get; set; }

    private void Leave() => Gone = true;
}
