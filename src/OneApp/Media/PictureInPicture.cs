using OneApp.Rendering;
using OnePlatform;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp.Media;

/// <summary>
/// The Picture-in-Picture state of an app: at most one video floats in a small window that stays above the others. The window shows the pictures
/// the element's own player decodes (there is one decoder, not two), and the element goes on playing, pausing and seeking as it did: a click on the
/// small window plays or pauses it, and closing the window leaves the element playing where it was. A window system that cannot keep a window
/// above the others offers none of this.
/// </summary>
internal sealed class PictureInPicture(AppHost host)
{
    /// <summary>The address the small window's video element plays; no resource is behind it, the pictures are pushed in.</summary>
    internal const string MirrorUrl = "oneapp-pip:mirror";

    // The close control shows while the pointer is over the window, as the small windows of browsers do. It is a page element so it works the same
    // where the window system draws no title bar (the window is not decorated everywhere).
    private const string MirrorPage = "<html><head><title>Picture in picture</title><style>"
        + "#pip-close{position:absolute;top:6px;right:6px;width:28px;height:28px;border:0;border-radius:14px;padding:0;background:rgba(0,0,0,.6);color:#fff;"
        + "font:18px/28px sans-serif;text-align:center;opacity:0;cursor:default}"
        + "body:hover #pip-close{opacity:1}</style></head><body style=\"margin:0;background:#000;overflow:hidden\">"
        + "<video id=\"pip\" src=\"" + MirrorUrl + "\" muted style=\"display:block;width:100vw;height:100vh;object-fit:contain\"></video>"
        + "<button id=\"pip-close\" aria-label=\"Back to tab\" title=\"Back to tab\">\u00d7</button></body></html>";

    // How far the pointer goes with the button down before the press is a drag of the window and no longer a click (CSS pixels).
    private const double DragDistance = 4;

    private readonly Dictionary<AppWindow, bool> _offered = [];
    private readonly Dictionary<(PageScreen, int), (int W, int H, byte[] Rgba)> _last = [];
    private AppWindow? _source;
    // The element as the document's own handle: a Node read from a component page does not stay valid when the page is made again.
    private MutableNode _element;
    private int _key;
    private AppWindow? _window;
    private Action<int, int, byte[], double>? _show;

    /// <summary>The small window, or null when no video floats.</summary>
    internal AppWindow? Window => _window is { IsClosed: false } ? _window : null;

    /// <summary>The window and the element's <c>id</c> of the video that floats, or null.</summary>
    internal (AppWindow Window, string Id)? Source =>
        Window is not null && _source is { IsClosed: false } w && w.Page is { } p && _element.Key != 0 ? (w, p.GetAttribute(p.NodeOf(_element), "id") ?? "") : null;

    /// <summary>Whether the element (the document's own node) of <paramref name="window"/> is the video that floats.</summary>
    internal bool IsFloating(AppWindow window, MutableNode element) =>
        Window is not null && ReferenceEquals(_source, window) && !element.IsNull && _element.Key == element.Key;

    /// <summary>Replaces the question of whether a window can be kept above the others, for tests of a window system that cannot.</summary>
    internal Func<AppWindow, bool>? KeepAboveProbe
    {
        get => _keepAboveProbe;
        set
        {
            // The page's controls ask while they are painted, so an answer from before the probe may be held already.
            _keepAboveProbe = value;
            _offered.Clear();
        }
    }

    private Func<AppWindow, bool>? _keepAboveProbe;

    /// <summary>Whether a video of <paramref name="window"/> can float: the window system can keep a window above the others.</summary>
    internal bool Offered(AppWindow window)
    {
        if (window.IsClosed || ReferenceEquals(window, _window))
        {
            return false;
        }

        // On Wayland the answer comes from the session bus, so it is asked once per window.
        if (!_offered.TryGetValue(window, out var can))
        {
            try
            {
                can = KeepAboveProbe is { } probe ? probe(window) : window.CanKeepAbove;
            }
            catch (PlatformException)
            {
                can = false;
            }

            _offered[window] = can;
        }

        return can;
    }

    /// <summary>Floats the video, or brings it back when <paramref name="enter"/> is false.</summary>
    internal bool Request(AppWindow source, Node element, int key, bool enter)
    {
        if (!enter)
        {
            return Exit();
        }

        if (Window is not null && ReferenceEquals(_source, source) && source.Page is { } pg && _element.Key == pg.MutableNodeOf(element).Key)
        {
            return true;
        }

        if (!Offered(source) || source.Page is not { } page || page.GetMedia(element) is not { IsVideo: true })
        {
            return false;
        }

        Exit();
        _sized = false;
        _source = source;
        _element = page.MutableNodeOf(element);
        _key = key;
        AppWindow window;
        try
        {
            window = host.OpenWindow(new AppWindowOptions(MirrorPage)
            {
                Title = "Picture in picture",
                Width = 320,
                Height = 180,
                MinWidth = 160,
                MinHeight = 90,
                KeepAbove = true,
                IsMain = false,
                // Keep-above under KWin on Wayland applies to every window of an app id; with its own id the main window does not float too.
                PlatformAppId = host.Options.AppId + ".pip",
                Setup = SetUpWindow,
            });
        }
        catch (PlatformException)
        {
            _source = null;
            return false;
        }

        _window = window;
        window.Closed += () => OnWindowClosed(window);
        source.Closed += () =>
        {
            if (ReferenceEquals(_source, source))
            {
                Exit();
            }
        };
        Fire("enterpictureinpicture");
        return true;
    }

    private bool _pressed;
    private bool _dragged;
    private double _pressX;
    private double _pressY;

    // A press and a short click on the picture play or pause; a press that travels moves the window (xdg-shell's move request needs the press
    // that is still down, so it starts once the pointer has left the click's slop); the close control brings the video back.
    private void SetUpWindow(InteractivePage p)
    {
        p.Events.AddEventListener(p.DocumentTarget, "mousedown", e =>
        {
            if (e is MouseEvent { Button: 0 } m)
            {
                _pressed = true;
                _dragged = false;
                _pressX = m.ClientX;
                _pressY = m.ClientY;
            }
        });
        p.Events.AddEventListener(p.DocumentTarget, "mousemove", e =>
        {
            if (!_pressed || _dragged || e is not MouseEvent m)
            {
                return;
            }

            if ((m.Buttons & MouseButtons.Primary) == 0)
            {
                _pressed = false;
                return;
            }

            if (Math.Abs(m.ClientX - _pressX) > DragDistance || Math.Abs(m.ClientY - _pressY) > DragDistance)
            {
                _dragged = true;
                if (Window is { } w)
                {
                    w.Window.StartMove();
                }
            }
        });
        p.Events.AddEventListener(p.DocumentTarget, "mouseup", _ => _pressed = false);
        p.Events.AddEventListener(p.DocumentTarget, "click", e =>
        {
            if (_dragged)
            {
                _dragged = false;
                return;
            }

            var close = p.FindElement("pip-close");
            if (!close.IsNull && e.Target == EventTarget.Of(close))
            {
                // Leaving closes the window this handler runs in, so it waits for the handler to return.
                host.Post(() => Exit());
                return;
            }

            TogglePlayback();
        });
    }

    /// <summary>Closes the small window and tells the element.</summary>
    internal bool Exit()
    {
        if (_window is not { } window)
        {
            return false;
        }

        _window = null;
        _show = null;
        if (!window.IsClosed)
        {
            window.Close();
        }

        Fire("leavepictureinpicture");
        _source = null;
        _element = default;
        return true;
    }

    private void OnWindowClosed(AppWindow window)
    {
        if (ReferenceEquals(_window, window))
        {
            Exit();
        }
    }

    private void Fire(string type)
    {
        if (_source is { IsClosed: false } s && s.Page is { } page && _element.Key != 0)
        {
            page.Events.Dispatch(new DomEvent(type, bubbles: true), EventTarget.Of(page.NodeOf(_element)));
            s.Invalidate();
        }
    }

    private void TogglePlayback()
    {
        if (_source is { IsClosed: false } s && s.Page is { } page && page.GetMedia(page.NodeOf(_element)) is { } media)
        {
            if (media.Paused)
            {
                media.Play();
            }
            else
            {
                media.Pause();
            }
        }
    }

    /// <summary>The small window's video element asks for its player: the mirror that shows what the source's player decodes.</summary>
    internal IMediaPlayer OpenMirror(MediaPlayerRequest request, Func<int, int, byte[], ImageHandle?> present)
    {
        var mirror = new Mirror(request.Sink, present);
        _show = mirror.Show;
        if (_source is { } s && _last.TryGetValue((s.Screen, _key), out var pic))
        {
            host.Post(() => _show?.Invoke(pic.W, pic.H, pic.Rgba, Duration()));
        }

        return mirror;
    }

    /// <summary>Notes a picture the player of <paramref name="screen"/> showed for the element under <paramref name="key"/>, and forwards it when that element floats.</summary>
    internal void SourceFrame(PageScreen screen, int key, int width, int height, byte[] rgba)
    {
        _last[(screen, key)] = (width, height, rgba);
        if (_show is not null && _source is { } s && ReferenceEquals(s.Screen, screen) && key == _key)
        {
            _show(width, height, rgba, Duration());
            if (!_sized && _window is { IsClosed: false } w)
            {
                _sized = true;
                w.Resize(320, Math.Max(90, 320 * height / Math.Max(1, width)));
            }
        }
    }

    private bool _sized;

    private double Duration() => _source?.Page is { } p && p.GetMedia(p.NodeOf(_element)) is { } m && double.IsFinite(m.Duration) ? m.Duration : 0;

    /// <summary>Forgets what a closed window showed.</summary>
    internal void Forget(PageScreen screen)
    {
        foreach (var k in _last.Keys.Where(k => ReferenceEquals(k.Item1, screen)).ToList())
        {
            _last.Remove(k);
        }
    }

    // The player of the small window's element: it decodes nothing, the pictures come from the source's player.
    private sealed class Mirror(MediaSink sink, Func<int, int, byte[], ImageHandle?> present) : IMediaPlayer
    {
        private bool _opened;

        public void Show(int width, int height, byte[] rgba, double duration)
        {
            if (present(width, height, rgba) is not { } handle)
            {
                return;
            }

            if (!_opened)
            {
                _opened = true;
                sink.Metadata(duration, width, height);
                sink.Ready(MediaReadyState.EnoughData);
            }

            sink.Frame(handle);
        }

        public void Play()
        {
        }

        public void Pause()
        {
        }

        public void Seek(double seconds)
        {
        }

        public void SetVolume(double volume)
        {
        }

        public void SetMuted(bool muted)
        {
        }

        public void SetPlaybackRate(double rate)
        {
        }

        public void Dispose()
        {
        }
    }
}
