using OneApp.Media;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;

namespace OneApp.Rendering;

// Video and audio elements: the host plays them, and the page repaints when an element's picture or controls changed.
internal sealed partial class PageScreen
{
    private bool _mediaPending;
    private ScreenMedia? _screenMedia;

    /// <summary>
    /// Asks the window to enter or leave fullscreen for an element's player; returns whether it will. Set by the window.
    /// </summary>
    internal Func<bool, bool>? FullscreenRequest { get; set; }

    /// <summary>The window's fullscreen state changed: tells the element that asked.</summary>
    internal void ReportFullscreen(bool on) => _screenMedia?.Report(on);

    private void WatchMedia(InteractivePage page)
    {
        _screenMedia = new ScreenMedia(this);
        page.MediaHost = _options.Media is null ? null : _screenMedia;
        page.MediaPaintNeeded += _ =>
        {
            _mediaPending = true;
            _changed = true;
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
        private readonly Dictionary<Node, MediaSink> _sinks = [];

        public MediaCanPlay CanPlayType(string type) => owner._options.Media!.CanPlayType(type);

        public IMediaPlayer? Open(MediaPlayerRequest request)
        {
            _sinks[request.Element] = request.Sink;
            var key = ++_next;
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
            _fullscreenSink = _sinks.GetValueOrDefault(element);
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
                return images.SetPixels(this, key, width, height, rgba);
            }
            catch (AtlasAssetException)
            {
                return null;
            }
        }
    }
}
