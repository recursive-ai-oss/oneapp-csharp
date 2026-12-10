using System.Globalization;
using OneUI.Components;

namespace MediaSample;

/// <summary>A video with picture-in-picture, default playback rate and canPlayType, beside a details element, a popover and a dialog whose events are logged in the order they arrive.</summary>
public partial class ElementsDemo
{
    [State]
    public partial string VideoSrc { get; set; }

    [State]
    public partial string State { get; set; }

    [State]
    public partial string Log { get; set; }

    public ElementRef Video { get; } = new();

    public ElementRef Dlg { get; } = new();

    public ElementRef Menu { get; } = new();

    /// <summary>Creates the demo for a video address.</summary>
    /// <param name="videoSrc">The video's address.</param>
    public ElementsDemo(string videoSrc)
    {
        VideoSrc = videoSrc;
        State = "loading";
        Log = "";
    }

    private void Note(string what) => Log += what + ";";

    private void Refresh()
    {
        var s = Video.Media.State;
        State = string.Create(CultureInfo.InvariantCulture, $"pip={s.PictureInPicture} default={s.DefaultPlaybackRate} pitch={s.PreservesPitch} network={s.NetworkState} src={(s.CurrentSrc.Length > 0 ? "set" : "none")} buffered={s.Buffered?.Length ?? 0}");
    }

    private void TogglePip()
    {
        var media = Video.Media;
        var asked = media.PictureInPicture ? media.ExitPictureInPicture() : media.RequestPictureInPicture();
        Note("pip-request=" + (asked ? "accepted" : "refused"));
        Refresh();
    }

    private void FasterByDefault()
    {
        Video.Media.DefaultPlaybackRate = 1.5;
        Refresh();
    }

    private void Probe()
    {
        var media = Video.Media;
        Note("canPlayType(video/mp4)=" + (media.CanPlayType("video/mp4").Length > 0 ? "yes" : "no") + ",(video/x-none)=" + (media.CanPlayType("video/x-none").Length > 0 ? "yes" : "no"));
    }
}
