using OneUI.Components;

namespace Relay;

/// <summary>One screen on its own, inside the theme, for a page that wants a single panel (the browser build registers each as a custom element).</summary>
public partial class ScreenElement
{
    /// <summary>Which screen: overview, deployments, services or settings.</summary>
    [Param]
    public partial string Which { get; set; }

    /// <summary>Whether the dark tokens are on.</summary>
    [Param]
    public partial bool Dark { get; set; }

    /// <summary>The deployments the panel shows.</summary>
    public DeploymentStore Store { get; } = new();

    /// <summary>Creates the overview.</summary>
    public ScreenElement()
    {
        Which = "overview";
    }
}
