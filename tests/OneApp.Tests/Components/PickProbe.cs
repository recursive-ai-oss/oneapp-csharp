using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A component with a select bound to a state property.</summary>
public partial class PickProbe
{
    [State]
    public partial string Plan { get; set; }

    public PickProbe() => Plan = "free";
}
