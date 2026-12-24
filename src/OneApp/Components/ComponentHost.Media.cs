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
        var extras = Extras(node);
        var buffered = m.Buffered.Select(r => new TimeRange(r.Start, r.End)).ToArray();
        // Local files are read from disk, so whatever has a duration can be sought anywhere. Played is the stretch from the start to the
        // position, which is exact until the person seeks.
        TimeRange[] seekable = duration > 0 ? [new TimeRange(0, duration)] : [];
        TimeRange[] played = m.CurrentTime > 0 ? [new TimeRange(0, m.CurrentTime)] : [];
        return new MediaState(
            m.CurrentTime, duration, m.Paused, m.Ended, m.Seeking, m.Volume, m.Muted, m.PlaybackRate, m.Loop, (int)m.ReadyState, m.VideoWidth, m.VideoHeight,
            (MediaErrorKind)(byte)m.Error, m.Fullscreen, IsInPictureInPicture(node), extras.DefaultRate, extras.PreservesPitch, extras.DisablePictureInPicture,
            (int)m.NetworkState, m.CurrentSrc, buffered, seekable, played);
    }

    /// <inheritdoc/>
    public string CanPlayType(int node, string type) =>
        TryMedia(node, out var m)
            ? m.CanPlayType(type) switch
            {
                MediaCanPlay.Probably => "probably",
                MediaCanPlay.Maybe => "maybe",
                _ => "",
            }
            : "";

    // What HTML keeps on a media element that the engine's element has no member for.
    private sealed class MediaExtras
    {
        public double DefaultRate = 1;
        public bool PreservesPitch = true;
        public bool DisablePictureInPicture;
    }

    private readonly Dictionary<int, MediaExtras> _mediaExtras = [];

    private MediaExtras Extras(int node)
    {
        if (!_mediaExtras.TryGetValue(node, out var e))
        {
            _mediaExtras[node] = e = new MediaExtras();
        }

        return e;
    }

    private bool IsInPictureInPicture(int node) =>
        _screen?.PictureInPicture is { } pip && _screen.PictureInPictureWindow is { } w && TryNode(node, out var m) && pip.IsFloating(w, m);

    // A media event the engine does not raise for a host-side change, queued like the HTML media element task source does.
    private void RaiseMediaEvent(int node, string type)
    {
        if (_page is { } page && TryNode(node, out var m))
        {
            page.Events.Dispatch(new OneRender.Interaction.DomEvent(type, bubbles: false), EventTarget.Of(page.NodeOf(m)));
        }
    }

    /// <inheritdoc/>
    public bool Control(int node, MediaCommand command, double value = 0)
    {
        if (!TryMedia(node, out var m) || !TryElement(node, out var el, out var page))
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
                // HTML, the load algorithm: playbackRate becomes defaultPlaybackRate again. The engine keeps no default, so it is restored here.
                m.PlaybackRate = Extras(node).DefaultRate;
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
            case MediaCommand.FastSeek:
                // Every position is as cheap as any other for a player that reads a file, so a fast seek is a seek.
                m.CurrentTime = value;
                break;
            case MediaCommand.SetDefaultPlaybackRate:
                // HTML: defaultPlaybackRate is read when a source loads; changing it raises ratechange and leaves playbackRate alone.
                if (!(value > 0) || double.IsInfinity(value))
                {
                    return false;
                }

                if (Extras(node).DefaultRate != value)
                {
                    Extras(node).DefaultRate = value;
                    RaiseMediaEvent(node, "ratechange");
                }

                break;
            case MediaCommand.SetPreservesPitch:
                Extras(node).PreservesPitch = value != 0;
                break;
            case MediaCommand.SetDisablePictureInPicture:
                Extras(node).DisablePictureInPicture = value != 0;
                if (value != 0 && IsInPictureInPicture(node))
                {
                    _screen?.PictureInPicture?.Exit();
                }

                break;
            case MediaCommand.RequestPictureInPicture:
                // The Picture-in-Picture specification rejects for a disabled element, an audio element, a video whose metadata has not loaded
                // (readyState HAVE_NOTHING) and a system with no small window.
                return !Extras(node).DisablePictureInPicture && m.IsVideo && m.ReadyState != MediaReadyState.Nothing && _screen is { } screen && screen.RequestPictureInPicture(page.NodeOf(el), true);
            case MediaCommand.ExitPictureInPicture:
                return IsInPictureInPicture(node) && _screen!.PictureInPicture!.Exit();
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
