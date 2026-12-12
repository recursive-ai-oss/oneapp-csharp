using OneUI.Components;

namespace OneApp.Kit.Tests;

public partial class ForwardHost
{
    [State]
    public partial int Clicks { get; set; }

    [State]
    public partial int Keys { get; set; }

    [State]
    public partial int Dbl { get; set; }

    [State]
    public partial string Text { get; set; }

    public TabsModel TabsModel { get; } = new("a");

    public ForwardHost() => Text = "";
}
