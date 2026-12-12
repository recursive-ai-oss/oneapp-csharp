using OneUI.Components;

namespace OneApp.Tests;

/// <summary>The kit's turning spinner and sweeping progress bar on a page that has transform and opacity animations of its own and a few hundred other elements.</summary>
public partial class KitAnimations
{
    public IReadOnlyList<int> Filler { get; } = [.. Enumerable.Range(0, 120)];
}
