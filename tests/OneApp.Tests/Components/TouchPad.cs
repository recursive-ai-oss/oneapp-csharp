using OneUI.Components;

namespace OneApp.Tests;

public partial class TouchPad
{
    [State]
    public partial string Log { get; set; }

    public TouchPad() => Log = "";

    private void Seen(TouchEvent e) => Log += $"{e.Type} ";

    private void Clicked() => Log += "click ";
}
