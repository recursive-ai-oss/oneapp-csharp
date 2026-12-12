using OneUI.Components;

namespace OneApp.Kit.Tests;

public partial class NativeSelectHost
{
    [State]
    public partial string Plan { get; set; }

    public NativeSelectHost() => Plan = "free";
}
