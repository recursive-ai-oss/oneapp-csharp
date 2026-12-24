using OneApp.Media;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;

namespace OneApp.Rendering;

// Video and audio elements: the host plays them, and the page repaints when an element's picture or controls changed.
internal sealed partial class PageScreen
{
    private bool _mediaPending;

    /// <summary>What the app does with picture in picture, set by the window: null where it is not offered.</summary>
    internal OneApp.Media.PictureInPicture? PictureInPicture { get; set; }

    /// <summary>The window these pictures belong to, for asking whether a video of it can float.</summary>
    internal AppWindow? PictureInPictureWindow { get; set; }

    private ScreenMedia? _screenMedia;

    /// <summary>
    /// Asks the window to enter or leave fullscreen for an element's player; returns whether it will. Set by the window.
    /// </summary>
    internal Func<bool, bool>? FullscreenRequest { get; set; }

    /// <summary>The window's fullscreen state changed: tells the element that asked.</summary>
    internal void ReportFullscreen(bool on)
    {
        _screenMedia?.Report(on);
        Components?.WindowFullscreenChanged(on);
        Components?.Settle();
    }

    /// <summary>Floats or restores a video through the page's media host; false when the app declines.</summary>
    internal bool RequestPictureInPicture(Node element, bool enter) => _screenMedia?.Float(element, enter) ?? false;

    private void WatchMedia(InteractivePage page)
    {
        _screenMedia = new ScreenMedia(this);
        page.MediaHost = _options.Media is null ? null : _screenMedia;
        page.MediaPaintNeeded += _ =>
        {
            _mediaPending = true;
            _changed = true;
            _fullPaint = true;
        };
    }

    // The engine marks a media element's box dirty; the repaint is a page repaint, whose list diff leaves damage only in that box.
    private void TakeMediaPaint()
    {
        if (_mediaPending && Interactive is { NeedsMediaPaint: true } && Draw is not null)
        {
            _mediaPending = false;
            Apply(InputOutcome.Relaid);
        }
    }

    // The page's own view of the app's media host: it adds where video pictures go and what fullscreen means.
    private sealed class ScreenMedia(PageScreen owner) : IMediaHost, IVideoPresenter
    {
        private int _next;
        // Keyed the same way as _keys, for the same reason: the element's handle on a component page is not the one it was opened with.
        private readonly Dictionary<ulong, MediaSink> _sinks = [];

        // By the element's stable key in the document: a Node handle is not the same value on every read of a component page.
        private readonly Dictionary<ulong, int> _keys = [];

        private ulong KeyOf(Node element) => owner.Interactive is { } page ? page.MutableNodeOf(element).Key : 0;

        public MediaHostFeatures Features =>
            MediaHostFeatures.PlaybackRate
            | (owner.PictureInPicture is { } pip && owner.PictureInPictureWindow is { } w && pip.Offered(w) ? MediaHostFeatures.PictureInPicture : MediaHostFeatures.None);

        // The menu entry of the built-in controls (the engine calls this one).
        public bool SetPictureInPicture(Node element, bool enter)
        {
            // The entry asks to enter every time it is chosen; for a video that already floats a person means to bring it back.
            if (enter && owner.PictureInPicture is { } pip && owner.PictureInPictureWindow is { } w && owner.Interactive is { } page && pip.IsFloating(w, page.MutableNodeOf(element)))
            {
                return pip.Exit();
            }

            return Float(element, enter);
        }

        // The script and API path: entering a video that already floats changes nothing.
        public bool Float(Node element, bool enter)
        {
            if (owner.PictureInPicture is not { } pip || owner.PictureInPictureWindow is not { } w || !_keys.TryGetValue(KeyOf(element), out var key))
            {
                return false;
            }

            return pip.Request(w, element, key, enter);
        }

        public MediaCanPlay CanPlayType(string type) => owner._options.Media!.CanPlayType(type);

        public IMediaPlayer? Open(MediaPlayerRequest request)
        {
            if (owner._disposed)
            {
                return null;
            }

            _sinks[KeyOf(request.Element)] = request.Sink;
            var key = ++_next;
            if (request.Url == OneApp.Media.PictureInPicture.MirrorUrl && owner.PictureInPicture is { } pip)
            {
                return pip.OpenMirror(request, (w, h, rgba) => Present(key, w, h, rgba));
            }

            _keys[KeyOf(request.Element)] = key;
            if (owner._options.Media is not AppMediaHost host)
            {
                return owner._options.Media!.Open(request);
            }

            return host.Open(request, this, key, owner.Interactive is { } page ? page.MutableNodeOf(request.Element).Key : 0);
        }

        public bool SetFullscreen(Node element, bool enter)
        {
            if (owner.FullscreenRequest is not { } request)
            {
                return false;
            }

            // The window may report the new state before the request returns, so who asked is remembered first.
            var previous = _fullscreenSink;
            _fullscreenSink = _sinks.GetValueOrDefault(KeyOf(element));
            if (request(enter))
            {
                return true;
            }

            _fullscreenSink = previous;
            return false;
        }

        private MediaSink? _fullscreenSink;

        public void Report(bool on)
        {
            var sink = _fullscreenSink;
            if (!on)
            {
                _fullscreenSink = null;
            }

            sink?.FullscreenChanged(on);
        }

        public ImageHandle? Present(int key, int width, int height, byte[] rgba)
        {
            if (owner._options.Images is not { } images)
            {
                return null;
            }

            try
            {
                var handle = images.SetPixels(this, key, width, height, rgba);
                owner.PictureInPicture?.SourceFrame(owner, key, width, height, rgba);
                return handle;
            }
            catch (AtlasAssetException)
            {
                return null;
            }
        }
    }
}
