using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A component with a video, a details element, a popover and a dialog, and handlers that write the order their events arrive in.</summary>
public partial class ElementEventsStage
{
    [State]
    public partial string Src { get; set; }

    [State]
    public partial string Log { get; set; }

    public ElementEventsStage()
    {
        Src = "";
        Log = "";
    }

    public ElementRef Clip { get; } = new();

    /// <summary>Whether the next <c>cancel</c> is cancelled.</summary>
    public bool KeepOpen { get; set; }

    /// <summary>Whether the next <c>beforetoggle</c> is cancelled.</summary>
    public bool RefuseTip { get; set; }

    public bool? PipAnswer { get; private set; }

    private void Entered() => Log += "enter-pip;";

    private void Left() => Log += "leave-pip;";

    private void TogglePip()
    {
        var media = Clip.Media;
        PipAnswer = media.PictureInPicture ? media.ExitPictureInPicture() : media.RequestPictureInPicture();
    }

    private void Toggled() => Log += "toggle;";

    private void BeforeTip(DomEvent e)
    {
        Log += "beforetoggle;";
        if (RefuseTip)
        {
            e.PreventDefault();
        }
    }

    private void TipToggled() => Log += "tip-toggle;";

    private void Cancelled(DomEvent e)
    {
        Log += "cancel;";
        if (KeepOpen)
        {
            e.PreventDefault();
        }
    }

    private void Closed() => Log += "close;";
}
