using OneUI.Components;

namespace OneApp.Tests;

public partial class LimitsStage
{
    public LimitsStage()
    {
        Body = "short";
        Blob = "small";
        Later = "first";
    }

    [State]
    public partial string Body { get; set; }

    [State]
    public partial string Blob { get; set; }

    [State]
    public partial string Later { get; set; }
}
