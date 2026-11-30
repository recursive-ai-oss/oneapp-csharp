using OneUI.Components;

namespace OneApp.Kit.Tests;

public partial class DataHost
{
    [State]
    public partial bool Picked { get; set; }

    [State]
    public partial ScrollDirection Direction { get; set; }

    [State]
    public partial string? Label { get; set; }
}
