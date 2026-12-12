using OneUI.Components;

namespace OneApp.Kit.Tests;

public partial class ResizableHost
{
    [Param]
    public partial ResizableModel Model { get; set; }

    public ResizableHost() => Model = new ResizableModel();
}
