using OneUI.Components;

namespace OneApp.Kit.Tests;

public partial class QueryHost
{
    public QueryHost() => Messages = new ToastModel();

    [Param]
    public partial OverlaySide Side { get; set; }

    [Param]
    public partial OverlayAlign Align { get; set; }

    public ToastModel Messages { get; }
}
