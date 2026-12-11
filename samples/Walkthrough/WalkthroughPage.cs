using OneUI.Components;

namespace WalkthroughApp;

/// <summary>A page with one of each thing a person checks in a window by hand; what happens is written to the log line.</summary>
public partial class WalkthroughPage
{
    [State]
    public partial string VideoSrc { get; set; }

    [State]
    public partial string AudioSrc { get; set; }

    [State]
    public partial string Log { get; set; }

    [State]
    public partial int Clicks { get; set; }

    public ElementRef Stage { get; } = new();

    public ElementRef Dlg { get; } = new();

    /// <summary>Creates the page for a video and an audio address (empty leaves that element without a source).</summary>
    /// <param name="videoSrc">The video's address.</param>
    /// <param name="audioSrc">The audio's address.</param>
    public WalkthroughPage(string videoSrc, string audioSrc)
    {
        VideoSrc = videoSrc;
        AudioSrc = audioSrc;
        Log = "";
    }

    private void Note(string what) => Log += what + "; ";

    private void Click() => Clicks++;
}
