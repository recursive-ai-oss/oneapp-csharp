using System.Globalization;
using OneUI.Components;

namespace MediaSample;

/// <summary>A video and an audio element with buttons that drive them from C#; the same component runs natively and in the browser.</summary>
public partial class MediaDemo
{
    [State]
    public partial string VideoSrc { get; set; }

    [State]
    public partial string AudioSrc { get; set; }

    [State]
    public partial string Status { get; set; }

    [State]
    public partial bool Paused { get; set; }

    [State]
    public partial bool Muted { get; set; }

    public ElementRef Video { get; } = new();

    public ElementRef Audio { get; } = new();

    /// <summary>Creates the demo for a video address, an audio address, or both (an empty one leaves that element out).</summary>
    /// <param name="videoSrc">The video's address.</param>
    /// <param name="audioSrc">The audio's address.</param>
    public MediaDemo(string videoSrc, string audioSrc)
    {
        VideoSrc = videoSrc;
        AudioSrc = audioSrc;
        Status = "loading";
        Paused = true;
    }

    // The element the buttons act on: the video when there is one.
    private ElementRef Active => VideoSrc.Length > 0 ? Video : Audio;

    private void Toggle()
    {
        var m = Active.Media;
        if (m.Paused)
        {
            m.Play();
        }
        else
        {
            m.Pause();
        }
    }

    private void Rewind() => Active.Media.CurrentTime = 0;

    private void ToggleMute() => Active.Media.Muted = !Active.Media.Muted;

    private void Fullscreen()
    {
        var m = Active.Media;
        _ = m.State.Fullscreen ? m.ExitFullscreen() : m.EnterFullscreen();
    }

    private void Refresh()
    {
        if (!Active.IsBound)
        {
            return;
        }

        var s = Active.Media.State;
        Paused = s.Paused;
        Muted = s.Muted;
        Status = string.Create(CultureInfo.InvariantCulture, $"{(s.Ended ? "ended" : s.Paused ? "paused" : "playing")} {s.CurrentTime:0.0} / {s.Duration:0.0} s{(s.VideoWidth > 0 ? $", {s.VideoWidth}x{s.VideoHeight}" : "")}{(s.Error != OneUI.Media.MediaErrorKind.None ? ", error " + s.Error : "")}");
    }
}
