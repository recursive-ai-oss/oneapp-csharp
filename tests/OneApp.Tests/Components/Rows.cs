using OneUI.Components;

namespace OneApp.Tests;

public partial class Rows
{
    [State]
    public partial int[] Items { get; set; }

    [State]
    public partial bool IsReady { get; set; }

    public Rows() => Items = [];
}
