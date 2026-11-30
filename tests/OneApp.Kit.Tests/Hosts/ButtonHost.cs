using OneUI.Components;

namespace OneApp.Kit.Tests;

public partial class ButtonHost
{
    [State]
    public partial int Clicks { get; set; }

    [State]
    public partial bool Off { get; set; }
}
