using OneUI.Components;

namespace OneApp.Kit.Tests;

public partial class VerticalTabsHost
{
    public TabsModel Model { get; } = new("a") { Orientation = Orientation.Vertical };
}
