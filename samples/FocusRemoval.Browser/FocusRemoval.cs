using OneUI.Components;

namespace FocusRemovalSample;

/// <summary>An input inside a conditional block: hiding the block removes the focused element, which fires blur and focusout at it.</summary>
public partial class FocusRemoval
{
    [State]
    public partial bool Shown { get; set; }

    [State]
    public partial string Log { get; set; }

    public FocusRemoval()
    {
        Shown = true;
        Log = "";
    }

    private void Toggle() => Shown = !Shown;

    private void FieldBlur(FocusEvent e) => Log += "blur;";

    private void FieldFocusOut(FocusEvent e) => Log += "focusout;";

    private void BoxFocusOut(FocusEvent e) => Log += "box-focusout;";
}
