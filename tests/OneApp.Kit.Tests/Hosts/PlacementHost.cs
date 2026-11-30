using OneUI.Components;

namespace OneApp.Kit.Tests;

public partial class PlacementHost
{
    [Param]
    public partial OverlaySide Side { get; set; }

    [Param]
    public partial OverlayAlign Align { get; set; }
}
