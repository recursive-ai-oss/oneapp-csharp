using OneRender.Interaction;
using OneUI.Media;

namespace OneApp.Components;

// What components ask of their audio and video elements (OneUI's IMediaHost), answered by the page's media elements.
internal sealed partial class ComponentHost
{
    /// <inheritdoc/>
    public MediaState? GetMediaState(int node)
    {
        if (!TryMedia(node, out var m))
        {
            return null;
        }

        var duration = double.IsFinite(m.Duration) ? m.Duration : 0;
        return new MediaState(m.CurrentTime, duration, m.Paused, m.Ended, m.Seeking, m.Volume, m.Muted, m.PlaybackRate, m.Loop, (int)m.ReadyState, m.VideoWidth, m.VideoHeight, (MediaErrorKind)(byte)m.Error, m.Fullscreen);
    }

    /// <inheritdoc/>
    public bool Control(int node, MediaCommand command, double value = 0)
    {
        if (!TryMedia(node, out var m))
        {
            return false;
        }

        switch (command)
        {
            case MediaCommand.Play:
                m.Play();
                break;
            case MediaCommand.Pause:
                m.Pause();
                break;
            case MediaCommand.Load:
                m.Load();
                break;
            case MediaCommand.SetCurrentTime:
                m.CurrentTime = value;
                break;
            case MediaCommand.SetVolume:
                m.Volume = value;
                break;
            case MediaCommand.SetMuted:
                m.Muted = value != 0;
                break;
            case MediaCommand.SetPlaybackRate:
                m.PlaybackRate = value;
                break;
            case MediaCommand.SetLoop:
                m.Loop = value != 0;
                break;
            case MediaCommand.EnterFullscreen:
                return m.SetFullscreen(true);
            case MediaCommand.ExitFullscreen:
                return m.SetFullscreen(false);
            default:
                return false;
        }

        // The engine marks the element's box for repaint, and a state change made outside input handling is shown by the next frame.
        Changed?.Invoke();
        return true;
    }

    private bool TryMedia(int node, out HtmlMediaElement media)
    {
        media = null!;
        if (!TryElement(node, out var m, out var page))
        {
            return false;
        }

        media = page.GetMedia(page.NodeOf(m))!;
        return media is not null;
    }
}
