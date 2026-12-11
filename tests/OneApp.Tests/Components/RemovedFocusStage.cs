using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A page whose input sits inside a conditional block, so a state change can remove the focused element.</summary>
public partial class RemovedFocusStage
{
    [State]
    public partial bool Shown { get; set; }

    [State]
    public partial string Log { get; set; }

    public RemovedFocusStage()
    {
        Shown = true;
        Log = "";
    }

    private void Toggle() => Shown = !Shown;

    private void FieldBlur(FocusEvent e) => Log += "blur:" + (e.RelatedTarget == 0 ? "null" : "set") + ";";

    private void FieldFocusOut(FocusEvent e) => Log += "focusout:" + (e.RelatedTarget == 0 ? "null" : "set") + ";";

    private void BoxFocusOut(FocusEvent e) => Log += "boxfocusout;";

    public void Hide() => Shown = false;
}
