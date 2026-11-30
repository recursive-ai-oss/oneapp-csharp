using OneUI.Components;

namespace OneApp.Kit.Tests;

public partial class ChecksHost
{
    [State]
    public partial bool Agree { get; set; }

    [State]
    public partial bool On { get; set; }

    [State]
    public partial int Fired { get; set; }

    [State]
    public partial bool Locked { get; set; }

    [State]
    public partial int Refused { get; set; }
}
