using OneUI.Components;

namespace OneApp.Tests;

public partial class ColorStage
{
    public List<string> Heard { get; } = [];

    [State]
    public partial string Log { get; set; }

    public ColorStage() => Log = "";

    private void Picked(InputEvent e)
    {
        Heard.Add("input " + e.Value);
        Log = string.Join(",", Heard);
    }

    private void Settled(InputEvent e)
    {
        Heard.Add("change " + e.Value);
        Log = string.Join(",", Heard);
    }
}
