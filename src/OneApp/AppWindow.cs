using System.Diagnostics;
using OneApp.Editing;
using OnePlatform;
using OneApp.Rendering;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneGpu;
using EventKind = OnePlatform.PlatformEventKind;
using DomModifiers = OneRender.Interaction.KeyModifiers;

namespace OneApp;

/// <summary>
/// One window of an <see cref="AppHost"/>: an operating-system window showing one HTML page. Windows share the host's GPU device, fonts and
/// atlases, and each draws only when its own page changed.
/// </summary>
/// <remarks>All members must be called on the host's UI thread.</remarks>
public sealed partial class AppWindow
{
    // Window presents that hit a compositor which is not drawing the window are retried this often (milliseconds).
    internal const int ThrottledRetryMilliseconds = 8;

    private readonly AppHost _host;
    private readonly PageScreen _screen;
    private GpuSwapchain? _swapchain;
    // True while the window is fullscreen because an element asked, which is when Escape leaves it.
    private bool _elementFullscreen;
    private bool _throttled;
    private int _touchesDown;
    private int _layoutKeyboardHeight;
    private bool _keyboardWasUp;
    private bool _textInputWanted;
    private TextInputOptions _textInputOptions = new();
    private PlatformEvent? _heldKey;
    private (int X, int Y, int W, int H) _textInputArea;

    internal AppWindow(AppHost host, Window window, PageScreen screen, bool isMain, AppWindow? parent)
    {
        _host = host;
        Window = window;
        _screen = screen;
        IsMain = isMain;
        Parent = parent;
        DrawPending = true;
        AttachLinks();
        AttachDragAndDrop();
        AttachForms();
        AttachAutofill();
        AttachSpelling();
        screen.PictureInPicture = host.PictureInPictureState;
        screen.PictureInPictureWindow = this;
        Closed += () => host.PictureInPictureState.Forget(screen);
        if (window.IsTransparent && window.CanPresentPixels)
        {
            // A GPU swapchain does not carry alpha to the compositor on every system, so a see-through window is drawn on the CPU where the window can take pixels (macOS draws it with Metal, on a non-opaque layer).
            _fallback = new PresenterStatus(window.CanPresentPixels ? PresenterKind.Cpu : PresenterKind.None, PresenterReason.Transparent);
        }
        // An element's fullscreen button or requestFullscreen takes the whole window, as there is no browser around it to hold the element.
        screen.FullscreenRequest = on =>
        {
            if (IsClosed)
            {
                return false;
            }

            Fullscreen = on;
            _elementFullscreen = on;
            // Where the window system sends no notice (no window manager running), the state the window now has is what the element hears.
            _host.Post(() =>
            {
                if (!IsClosed && Window.IsFullscreen == on)
                {
                    _screen.ReportFullscreen(on);
                }
            });
            return true;
        };
        if (screen.Components is { } components)
        {
            // A commit made outside input handling (a posted action, a timer) wakes the loop to draw it.
            components.Changed += () => DrawPending = true;
            components.PageListenerAdded += _host.WatchSystemEvent;
        }
    }

    /// <summary>The operating-system window: size, scale, focus, decorations, title.</summary>
    public Window Window { get; }

    /// <summary>The window this one belongs to (a dialog's or popup's parent), or null.</summary>
    public AppWindow? Parent { get; }

    /// <summary>
    /// True for a window that keeps the app alive: the app ends when its last main window closes (unless <see cref="AppOptions.Exit"/> says
    /// otherwise). Dialogs, overlays and popups are not main windows by default.
    /// </summary>
    public bool IsMain { get; }

    /// <summary>
    /// The page, or null until the first <see cref="AppHost.Step"/> has laid it out. Every page, whether the window shows HTML or a component tree,
    /// is made over a <see cref="InteractivePage.MutableDocument"/>, which is the supported way to reach the window's document: edit it, then
    /// call <see cref="Invalidate"/> when the edit did not come from input handling. Read it on the UI thread.
    /// </summary>
    public InteractivePage? Page
    {
        get
        {
            var page = _screen.Interactive;
            // A page shows edits to its document at the next flush; whoever reads the page sees them now.
            page?.Flush();
            return page;
        }
    }

    /// <summary>The component context of a window that shows a OneUI component tree (batch state changes, read state by path); null for an HTML window.</summary>
    public OneUI.Components.UiContext? Components => _screen.Components?.Context;

    /// <summary>The top-level component of a window that shows a OneUI component tree; null for an HTML window.</summary>
    public OneUI.Components.Component? Root => _screen.Components?.Root;

    /// <summary>True once the window was closed, by the program, the user or the window system.</summary>
    public bool IsClosed => Window.IsClosed;

    /// <summary>
    /// The page text the user has selected with the pointer, as Ctrl+C (Cmd+C on macOS) would copy it: white space collapsed as the page shows it,
    /// a line break between blocks, and text that is not selectable (<c>user-select: none</c>) left out. Empty when nothing is selected. A text
    /// field's own selection is not included; read that from the field. Call it on the UI thread.
    /// </summary>
    public string SelectedText => _screen.SelectedText();

    /// <summary>How many frames were presented to this window.</summary>
    public int PresentedFrames { get; private set; }

    /// <summary>
    /// Raised when the user asks to close the window (the close button, Alt+F4). With no handler the window closes; with one, the app decides
    /// and calls <see cref="Close"/> (or does not, to keep the window, say after asking "save changes?").
    /// </summary>
    public event Action? CloseRequested;

    /// <summary>
    /// Called, on the UI thread, when the person uses the system's back gesture or button (Android). Return true when the app handled it.
    /// When this is null or returns false, an open dialog, menu or list box closes; when none is open, the window closes, which for the last
    /// main window ends the app. Other platforms never raise it.
    /// </summary>
    public Func<bool>? BackHandler { get; set; }

    /// <summary>Raised once, after the window is closed, by whatever means.</summary>
    public event Action? Closed;

    /// <summary>The text of an element by <c>id</c> (or a text control's value), or null when there is none.</summary>
    /// <param name="id">The element's id.</param>
    /// <returns>The text.</returns>
    public string? TextOf(string id) => _screen.TextOf(id);

    /// <summary>The box of an element by <c>id</c> in device pixels (X, Y, width, height), or null when there is none.</summary>
    /// <param name="id">The element's id.</param>
    /// <returns>The box.</returns>
    public (float X, float Y, float W, float H)? BoundsOf(string id) => _screen.BoundsOf(id);

    /// <summary>
    /// Whether the window is kept above ordinary windows (a "keep on top" toggle); see <see cref="OnePlatform.Window.SetKeepAbove"/> for what
    /// each window system does. Setting it before the window is shown works: on Wayland the compositor only knows a window after its first
    /// frame, so the request is held and applied then (retried for a couple of seconds), and a failure is reported through
    /// <see cref="KeepAboveFailed"/> and <see cref="KeepAboveFailure"/> instead of an exception. While a request is held the getter returns it.
    /// </summary>
    /// <remarks>
    /// Under KWin on Wayland every window of the app's app id changes together, and a window opened later does not inherit the state: give it
    /// <see cref="AppWindowOptions.KeepAbove"/> so it asks again when it is shown.
    /// </remarks>
    /// <exception cref="KeepAboveUnavailableException">Setting: the window system cannot do it for this window now (<see cref="CanKeepAbove"/> says so beforehand).</exception>
    /// <exception cref="ObjectDisposedException">Setting: the window is closed.</exception>
    public bool KeepAbove
    {
        get => _pendingKeepAbove ?? Window.KeepAbove;
        set
        {
            ObjectDisposedException.ThrowIf(IsClosed, this);
            if (_host.Platform.Backend == PlatformBackendKind.Wayland && PresentedFrames == 0)
            {
                _pendingKeepAbove = value;
                _keepTries = 0;
                _keepRetryAt = 0;
                KeepAboveFailure = null;
                return;
            }

            _pendingKeepAbove = null;
            KeepAboveFailure = null;
            Window.SetKeepAbove(value);
        }
    }

    /// <summary>Whether <see cref="KeepAbove"/> can work for this window right now. On Wayland it asks the session bus, so don't poll it.</summary>
    public bool CanKeepAbove => !IsClosed && Window.CanKeepAbove;

    /// <summary>Raised when a <see cref="KeepAbove"/> request that had to wait for the window to be shown (or came from <see cref="AppWindowOptions.KeepAbove"/>) could not be applied.</summary>
    public event Action<KeepAboveUnavailableException>? KeepAboveFailed;

    /// <summary>Why the latest held <see cref="KeepAbove"/> request failed, or null.</summary>
    public KeepAboveUnavailableException? KeepAboveFailure { get; private set; }

    internal bool KeepAbovePending => _pendingKeepAbove is not null;

    private bool? _pendingKeepAbove;
    private double _keepRetryAt;
    private int _keepTries;

    // A request made for the window's options: it never throws, since there is no caller to catch it.
    internal void RequestKeepAbove(bool value)
    {
        try
        {
            KeepAbove = value;
        }
        catch (KeepAboveUnavailableException ex)
        {
            KeepAboveFailure = ex;
            KeepAboveFailed?.Invoke(ex);
        }
    }

    // Applies a held request once the window has been shown. KWin learns of a window a moment after its first frame, so "no such window"
    // is retried every 50 ms for two seconds; any other failure is final.
    private void ApplyPendingKeepAbove(double now)
    {
        if (_pendingKeepAbove is not { } want)
        {
            return;
        }

        if (IsClosed)
        {
            _pendingKeepAbove = null;
            return;
        }

        if (PresentedFrames == 0 || now < _keepRetryAt)
        {
            return;
        }

        try
        {
            Window.SetKeepAbove(want);
            _pendingKeepAbove = null;
        }
        catch (KeepAboveUnavailableException ex) when (ex.Requirement == "KWin window" && ++_keepTries < 40)
        {
            _keepRetryAt = now + 50;
        }
        catch (KeepAboveUnavailableException ex)
        {
            _pendingKeepAbove = null;
            KeepAboveFailure = ex;
            KeepAboveFailed?.Invoke(ex);
        }
    }

    /// <summary>Sets the window's title.</summary>
    /// <param name="title">The new title.</param>
    public void SetTitle(string title) => Window.SetTitle(title);

    /// <summary>
    /// Raised on the UI thread once per frame this window draws, after the window is ready to show it and before the page is painted into it:
    /// the place to run work that belongs to a frame (a script runtime's rendering opportunity, animation callbacks). Edits the handler makes to
    /// <see cref="Page"/>'s document show in that frame. A frame happens only when something changed or <see cref="Invalidate"/> was called, so an
    /// idle window raises nothing; a handler that wants another frame (an animation still running) calls <see cref="Invalidate"/>, which
    /// schedules the next one rather than recursing, and the frame rate is then the window system's. It is also raised for
    /// <see cref="CaptureWindow"/> and, with <see cref="AppHost.PresentedFrames"/> unchanged, by a window with no surface to show (a headless one); a
    /// minimized window draws nothing and raises nothing. The rasterizer and GPU captures draw offscreen and do not raise it.
    /// </summary>
    public event Action? BeforeFrame;

    /// <summary>
    /// Tells the host the page's document was changed outside input handling (from a timer, a task or a script runtime, say): it picks the change up
    /// and draws it in the next frame. Call it on the UI thread; from another thread post the call with <see cref="AppHost.Post"/>.
    /// </summary>
    public void Invalidate()
    {
        _screen.Sync();
        if (_inFrame)
        {
            _again = true;
        }
        else
        {
            DrawPending = true;
        }

        _host.NoteAccessibilityChange();
    }

    /// <summary>
    /// Tells the window that the pixels behind a handle of its host image source (<see cref="AppOptions.ImageSource"/>) changed and kept their size, such as a
    /// canvas the script drew into: it asks the source's <c>IImageResolver</c> for them again and draws them in the next frame. Nothing is laid out again. A new
    /// size, or another canvas for an element, needs the page rebuilt (change the document, or <see cref="Invalidate"/> after the source answers differently).
    /// A handle the page does not show is ignored. UI thread only.
    /// </summary>
    /// <param name="image">The source's own handle, as <c>TryGetCanvas</c> or <c>TryGetImage</c> returned it.</param>
    public void InvalidateImage(ImageHandle image)
    {
        _screen.InvalidateImage(image);
        DrawPending = true;
    }

    private bool _inFrame;
    private bool _again;

    // The frame is being made now: the handler's edits join it, and a request it makes starts the next one.
    private void RaiseBeforeFrame()
    {
        if (BeforeFrame is not { } handler || _screen.Interactive is null)
        {
            return;
        }

        _inFrame = true;
        try
        {
            handler();
            // The handler may have closed the window or disposed the host, which leaves no page to bring up to date.
            if (!Window.IsClosed)
            {
                _screen.Sync();
                // What the handler changed is drawn by this frame, so it must not ask for another.
                _screen.TakeChanged();
            }
        }
        finally
        {
            _inFrame = false;
        }
    }

    private void FrameDone()
    {
        DrawPending = _again;
        _again = false;
    }

    /// <summary>Closes the window. Closing a window leaves the others open. Does nothing when it is already closed.</summary>
    public void Close()
    {
        if (!Window.IsClosed)
        {
            RememberPlacement();
            // The swapchain has to go before the surface it draws to.
            DropSwapchain();
            DrawPending = false;
            Window.Close();
        }

        _host.Reap();
    }

    /// <summary>Paints the page with OneRender's rasterizer at the window's current size and scale. Needs no GPU.</summary>
    /// <returns>The frame.</returns>
    public CapturedFrame CaptureRasterized()
    {
        EnsurePage();
        var scale = _screen.Size.Scale;
        var (w, h) = _screen.FrameSize;
        return PageDrawer.Rasterize(_screen, w, h, scale, Window.IsTransparent);
    }

    /// <summary>Draws the page on the GPU into an offscreen image at the window's current size and scale and reads it back.</summary>
    /// <returns>The frame.</returns>
    /// <exception cref="InvalidOperationException">There is no GPU (<see cref="AppHost.GpuUnavailable"/>).</exception>
    public CapturedFrame CaptureGpu()
    {
        EnsurePage();
        var scale = _screen.Size.Scale;
        var (w, h) = _screen.FrameSize;
        return _host.Drawer.CaptureGpu(_screen, w, h, scale);
    }

    /// <summary>Draws the page to the window and returns the image that was presented, read from the window's own back buffer.</summary>
    /// <returns>The frame.</returns>
    /// <exception cref="InvalidOperationException">The window cannot present: it is headless, minimized, or has no GPU.</exception>
    public CapturedFrame CaptureWindow()
    {
        EnsurePage();
        CapturedFrame? grabbed = null;
        Present(grab: f => grabbed = f);
        return grabbed ?? throw new InvalidOperationException("No frame could be presented to the window" + (_host.GpuUnavailable is null ? "." : ": " + _host.GpuUnavailable));
    }

    internal PageScreen Screen => _screen;

    /// <summary>True for a menu popup (a window the host made for <see cref="AppHost.ShowMenu"/>).</summary>
    internal bool IsPopup { get; set; }

    internal bool DrawPending { get; set; }

    internal int PageCreations => _screen.Creations;

    internal bool Throttled => _throttled;

    // The finger is up: a keyboard change that arrived meanwhile takes effect now.
    private void TouchEnded()
    {
        _touchesDown = Math.Max(0, _touchesDown - 1);
        if (_touchesDown == 0 && _layoutKeyboardHeight != Window.KeyboardHeight)
        {
            EnsurePage();
            _screen.KeepFocusVisible();
            DrawPending = true;
        }
    }

    internal void EnsurePage()
    {
        if (Window.Width > 0 && Window.Height > 0)
        {
            // A soft keyboard covers the bottom of the window without resizing it (the activity is set to adjustNothing), so the page lays out
            // in what is left above it, as a mobile browser's visual viewport does, and the focused field stays reachable.
            // While a finger is down the keyboard's height is held: a tap that blurs the field hides the keyboard, and a page that re-laid itself
            // out before the finger lifted would put the button somewhere else than where the finger touched it, as a mobile browser never does.
            if (_touchesDown == 0)
            {
                _layoutKeyboardHeight = Window.KeyboardHeight;
            }

            // The keyboard sits where the navigation bar was, so the page ends at the keyboard's edge and keeps no bottom inset above it.
            var safe = Window.SafeArea;
            if (_layoutKeyboardHeight > 0)
            {
                safe = safe with { Bottom = 0 };
            }

            // viewport-fit=auto: the page is laid out in what the bars and cut-outs leave, and the canvas colour shows behind them. cover: the page
            // fills the window and reads the insets itself. Desktop windows have no insets, so both come out the same there.
            var cover = _screen.ViewportFitIsCover(ViewportFit == ViewportFit.Cover);
            var inner = cover ? default : safe;
            var left = Math.Clamp(inner.Left, 0, Window.Width);
            var top = Math.Clamp(inner.Top, 0, Window.Height);
            var right = Math.Clamp(inner.Right, 0, Window.Width - left);
            var bottom = Math.Clamp(inner.Bottom, 0, Math.Max(0, Window.Height - _layoutKeyboardHeight - top));
            var width = Math.Max(1, Window.Width - left - right);
            var height = Math.Max(1, Window.Height - _layoutKeyboardHeight - top - bottom);
            // The system's text size scales the page like a zoom: the page lays out in fewer, bigger CSS pixels of the same window.
            _screen.Prepare(width, height, (Window.Scale > 0 ? Window.Scale : 1f) * (float)_textZoom * (float)_zoom, _host.Now);
            _screen.SetFrame(left, top, left + width + right, top + height + bottom);
            _screen.SetSafeArea(cover ? safe : default);
            RefreshFindBar();
        }
    }

    internal void ImagesArrived() => _screen.ImagesArrived();

    internal double NextWake(double now)
    {
        var next = Math.Min(_screen.NextWake(now), NextPlacementSave);
        return _pendingKeepAbove is null ? next : Math.Min(next, PresentedFrames == 0 ? now + 10 : Math.Max(_keepRetryAt, now + 1));
    }

    private bool _pageShown;

    // Raises a window event the system gave the app (a network change, a language change) at this window's page.
    internal void RaiseWindowEvent(string type) => _screen.DispatchWindowEvent(type);

    internal void Advance(double now)
    {
        if (!_pageShown && _screen.Interactive is not null)
        {
            // HTML: pageshow fires once the page has loaded, with persisted false.
            _pageShown = true;
            _screen.DispatchWindowEvent("pageshow");
        }

        ApplyPendingKeepAbove(now);
        TrackChanges();
        SavePlacementIfDue(now);
        _screen.Advance(now);
        SyncTouchMenu();
        if (_screen.TakeChanged())
        {
            DrawPending = true;
            // Layout, scroll, a class or style edit or a transition can put different content under a pointer that did not move, and what a
            // screen reader describes. A caret blink changes none of that, and on a page of tens of thousands of elements the hit test and the
            // accessibility tree's rebuild each cost more than the blink itself. A running animation of transforms and opacities (a spinner,
            // possibly scrolled out of view) steps every frame and leaves the tree as it was; it can move a box under the pointer, which a
            // browser notices on a timer, not on every frame.
            if (!_screen.CaretOnlyFrame)
            {
                var animationOnly = _screen.AnimationOnlyFrame;
                if (!animationOnly)
                {
                    _host.NoteAccessibilityChange();
                }

                if (!animationOnly || now - _cursorCheckedAt >= CursorRecheckMilliseconds)
                {
                    _cursorCheckedAt = now;
                    UpdateCursor();
                }
            }
        }
    }

    // ---- cursor ---------------------------------------------------------------------------------------------------------------------

    private const double CursorRecheckMilliseconds = 100;

    private double _cursorCheckedAt = double.NegativeInfinity;

    /// <summary>How many times the page was asked what cursor is under the pointer; a test reads it to see that a caret blink does not ask.</summary>
    internal int CursorHitTests { get; private set; }

    /// <summary>How many times the page's document was searched for its viewport tag; a test reads it to see that a caret blink does not search.</summary>
    internal int ViewportFitScans => _screen.ViewportFitScans;

    private float _pointerX;
    private float _pointerY;
    private bool _pointerKnown;
    private bool _cursorHiddenByPage;

    /// <summary>True while the page's <c>cursor: none</c> under the pointer keeps the cursor hidden.</summary>
    internal bool CursorHiddenByPage => _cursorHiddenByPage;

    private void NotePointer(float x, float y)
    {
        _pointerX = x;
        _pointerY = y;
        _pointerKnown = true;
    }

    // Shows the used cursor of the element under the pointer. The page answers from its hit test; the window sends nothing to the system when
    // the shape is unchanged, so this is one hit test per pointer event or changed frame and nothing while idle. A url() cursor shows its
    // fallback keyword. cursor: none hides the cursor only as long as the page asks, and never undoes a hide the app made itself.
    private void UpdateCursor()
    {
        if (!_pointerKnown || Window.IsClosed || _edge != ResizeEdge.None)
        {
            return;
        }

        CursorHitTests++;
        if (_screen.CursorKindAt(_pointerX, _pointerY) is not { } kind)
        {
            return;
        }

        var hide = kind == OneRender.Style.CursorKind.None;
        if (hide != _cursorHiddenByPage)
        {
            if (hide)
            {
                if (!Window.CursorHidden)
                {
                    Window.SetCursorHidden(true);
                    _cursorHiddenByPage = true;
                }
            }
            else
            {
                Window.SetCursorHidden(false);
                _cursorHiddenByPage = false;
            }
        }

        if (!hide)
        {
            Window.SetCursor(CursorMapping.From(kind));
        }
    }

    internal void RaiseClosed() => Closed?.Invoke();

    internal void Handle(in PlatformEvent e)
    {
        if (AppTrace.Input && e.Kind is not (EventKind.PointerMoved or EventKind.PointerWheel))
        {
            AppTrace.Write("input", $"{e.Kind} x={e.X:0} y={e.Y:0} touch={e.TouchId} key={e.Key} focused={e.Focused} windowFocused={Window.IsFocused} keyboard={Window.KeyboardHeight} textLength={e.Text?.Length ?? 0}");
        }

        if (_findOpen && FindInput(e))
        {
            return;
        }

        if (e.Kind is not (EventKind.TextInput or EventKind.TextComposition))
        {
            // An input method that cleared its preedit and sent no text after it cancelled the composition.
            _screen.EndPendingComposition();
        }

        if (_heldKey is { } held && e.Kind != EventKind.TextInput)
        {
            // No text came with the key (a synthetic key press, a layout with no text for it): the key is all there is. A key that an input
            // method turned into a preedit update (the key that starts a composition, on Windows) was the input method's: the page sees it
            // as a composing key and it types nothing.
            _heldKey = null;
            KeyEvent(held, composing: e.Kind == EventKind.TextComposition);
        }

        switch (e.Kind)
        {
            case EventKind.WindowCloseRequested:
                if (CloseRequested is { } handler)
                {
                    handler();
                }
                else
                {
                    Close();
                }

                break;
            case EventKind.WindowResized:
                ResizeSwapchain(e.Width, e.Height);
                EnsurePage();
                // A soft keyboard that opened shrank the window: the field being typed in must stay in view.
                _screen.KeepFocusVisible();
                DrawPending = true;
                break;
            case EventKind.KeyboardChanged:
                // The system hid the keyboard while a field still had focus (Back, or the keyboard's hide key): the page lets go of the field,
                // so the next Back reaches the dialog or screen behind it instead of the keyboard coming up again.
                if (_keyboardWasUp && Window.KeyboardHeight == 0)
                {
                    _screen.BlurTextField();
                }

                _keyboardWasUp = Window.KeyboardHeight > 0;
                EnsurePage();
                _screen.KeepFocusVisible();
                DrawPending = true;
                break;
            case EventKind.SafeAreaChanged:
            case EventKind.OrientationChanged:
                EnsurePage();
                _screen.KeepFocusVisible();
                DrawPending = true;
                break;
            case EventKind.WindowScaleChanged:
                // The page is laid out at the new scale before an app hears of it, so a handler reading bounds or sizes sees the new ones.
                EnsurePage();
                DrawPending = true;
                ScaleChanged?.Invoke(Scale);
                break;
            case EventKind.SurfaceCreated:
                EnsurePage();
                DrawPending = true;
                break;
            case EventKind.SurfaceLost:
                DropSwapchain();
                break;
            case EventKind.PointerMoved:
                NotePointer(e.X, e.Y);
                if (FramelessMove(e.X, e.Y))
                {
                    break;
                }

                _screen.Pointer(PointerAction.Move, e.X, e.Y, 0, DomModifiersOf(e.Modifiers));
                break;
            case EventKind.PointerInside when !e.Focused:
                _screen.PointerLeft();
                break;
            case EventKind.DragEnter or EventKind.DragOver when e.Drag is { } offer:
                _screen.DragOver(offer, e.X, e.Y, DomModifiersOf(e.Modifiers));
                break;
            case EventKind.DragLeave when e.Drag is { } gone:
                _screen.DragLeft(gone);
                break;
            case EventKind.Drop when e.Drag is { } dropped:
                _ = _screen.DropAsync(dropped, e.X, e.Y, DomModifiersOf(e.Modifiers));
                break;
            case EventKind.PointerButtonDown or EventKind.PointerButtonUp when e.Button is MouseButton.Back or MouseButton.Forward && _host.Router is { } history:
                // The mouse's side buttons are the system's history buttons, as in a browser; the page does not see them.
                if (e.Kind == EventKind.PointerButtonDown)
                {
                    _ = e.Button == MouseButton.Back ? history.Back() : history.Forward();
                }

                break;
            case EventKind.PointerButtonDown:
                NotePointer(e.X, e.Y);
                if (FramelessDown(e))
                {
                    break;
                }

                _screen.Pointer(PointerAction.Down, e.X, e.Y, DomButton(e.Button), DomModifiersOf(e.Modifiers));
                break;
            case EventKind.PointerButtonUp:
                NotePointer(e.X, e.Y);
                _screen.Pointer(PointerAction.Up, e.X, e.Y, DomButton(e.Button), DomModifiersOf(e.Modifiers));
                break;
            case EventKind.TouchpadGesture:
                TouchpadGesture(e);
                break;
            case EventKind.TouchDown:
                _touchesDown++;
                if (PinchApplies(e.PointerType) && _screen.AllowsPinch(e.X, e.Y))
                {
                    PinchDown(e.TouchId, e.X, e.Y);
                }

                _screen.TouchDown(e.TouchId, e.X, e.Y, e.Pressure, e.PointerType);
                break;
            case EventKind.TouchMove:
                if (PinchApplies(e.PointerType))
                {
                    PinchMove(e.TouchId, e.X, e.Y);
                }

                _screen.TouchMove(e.TouchId, e.X, e.Y, e.Pressure, e.PointerType);
                break;
            case EventKind.TouchUp:
                _pinch.Up(e.TouchId);
                _screen.TouchUp(e.TouchId, e.X, e.Y);
                TouchEnded();
                break;
            case EventKind.TouchCancel:
                _pinch.Up(e.TouchId);
                _screen.TouchCancel(e.TouchId);
                TouchEnded();
                break;
            case EventKind.ContextMenuRequested:
                OpenContextMenu(e);
                break;
            case EventKind.BackRequested:
                if (BackHandler?.Invoke() != true && !_screen.Back() && _host.Router?.Back() != true)
                {
                    // Nothing of the app's was open: the back gesture leaves the app, as it does on a phone.
                    if (CloseRequested is { } leave)
                    {
                        leave();
                    }
                    else
                    {
                        Close();
                    }
                }

                break;
            case EventKind.PointerWheel:
                // Wheel steps are lines; the page scrolls by CSS pixels, and DOM wheel deltas grow downwards.
                if (_zoomShortcuts && IsCommandChord(e.Modifiers) && e.DeltaY != 0)
                {
                    // The zoom modifier with the wheel zooms unless the page cancelled the step, as in a browser. Up is in.
                    if (_screen.WheelForZoom(e.X, e.Y, -e.DeltaX * 48f, -e.DeltaY * 48f, DomModifiersOf(e.Modifiers)))
                    {
                        ZoomWheel(e.DeltaY);
                    }

                    break;
                }

                _screen.Wheel(e.X, e.Y, -e.DeltaX * 48f, -e.DeltaY * 48f, DomModifiersOf(e.Modifiers));
                break;
            case EventKind.KeyDown when IsTypedCharacter(e):
                _heldKey = e;
                break;
            case EventKind.KeyDown or EventKind.KeyUp:
                KeyEvent(e, composing: false);
                break;
            case EventKind.TextInput when !string.IsNullOrEmpty(e.Text):
                if (_heldKey is { } key)
                {
                    // A keystroke that types a character arrives as a key and as the text it produced. The page gets the key for its
                    // listeners and the text for the field, and the key does not type a second copy.
                    _heldKey = null;
                    // The key that types text is an ordinary key: UI Events sets isComposing only while an input method composes.
                    if (KeyEvent(key, composing: false, typesText: true))
                    {
                        break;
                    }
                }

                _screen.Text(e.Text);
                break;
            case EventKind.TextComposition:
                _screen.Compose(e.Text ?? "", e.CursorStart, e.CursorEnd);
                break;
            case EventKind.AutofillFill when e.Text is { } filled:
                _screen.AutofillFillField(e.FieldId, filled);
                break;
        }

        TrackChanges();
        var changed = _screen.TakeChanged();
        if (changed)
        {
            DrawPending = true;
        }

        if (e.Kind is EventKind.KeyDown or EventKind.KeyUp or EventKind.TextInput or EventKind.TextComposition or EventKind.PointerButtonDown
            or EventKind.PointerButtonUp or EventKind.AutofillFill or EventKind.WindowFocusChanged)
        {
            // A focus change that draws nothing (a button focused by a click) still moves the person to another field of the form.
            SyncAutofill();
        }

        SyncTouchMenu();
        if (changed || e.Kind is EventKind.PointerMoved or EventKind.PointerButtonDown or EventKind.PointerButtonUp)
        {
            UpdateCursor();
        }

        // Pointer moves and wheel steps that change nothing the page shows cannot change what assistive technology sees.
        if (changed || e.Kind is EventKind.KeyDown or EventKind.KeyUp or EventKind.TextInput or EventKind.TextComposition
            or EventKind.PointerButtonDown or EventKind.PointerButtonUp or EventKind.WindowFocusChanged)
        {
            _host.NoteAccessibilityChange();
        }
    }

    /// <summary>Feeds a key to the page.</summary>
    // A plain printable key pressed while a text field has focus: the character comes in a text event right after it.
    private bool IsTypedCharacter(in PlatformEvent e) =>
        (e.Modifiers & (OnePlatform.KeyModifiers.Control | OnePlatform.KeyModifiers.Alt | OnePlatform.KeyModifiers.Meta)) == 0
        && KeyNames.ToDomKey(e.Key, (e.Modifiers & OnePlatform.KeyModifiers.Shift) != 0).Length == 1
        && _screen.TextCaretArea() is not null;

    /// <summary>Gives the page a key that was held back to see whether text followed it, and ends a composition whose cleared preedit was followed by no text.</summary>
    internal void FlushHeldKey()
    {
        _screen.EndPendingComposition(force: false);
        if (_screen.TakeChanged())
        {
            DrawPending = true;
        }

        if (_heldKey is { } held)
        {
            _heldKey = null;
            KeyEvent(held, composing: false);
            if (_screen.TakeChanged())
            {
                DrawPending = true;
            }
        }
    }

    // The platform's modifier flags as the page's DOM events carry them.
    private static DomModifiers DomModifiersOf(OnePlatform.KeyModifiers held)
    {
        var modifiers = DomModifiers.None;
        if ((held & OnePlatform.KeyModifiers.Shift) != 0)
        {
            modifiers |= DomModifiers.Shift;
        }

        if ((held & OnePlatform.KeyModifiers.Control) != 0)
        {
            modifiers |= DomModifiers.Control;
        }

        if ((held & OnePlatform.KeyModifiers.Alt) != 0)
        {
            modifiers |= DomModifiers.Alt;
        }

        if ((held & OnePlatform.KeyModifiers.Meta) != 0)
        {
            modifiers |= DomModifiers.Meta;
        }

        return modifiers;
    }

    // Returns true when a key hook took the key before the page saw it, so the character it types (if any) is not typed either.
    internal bool KeyEvent(in PlatformEvent e, bool composing, bool typesText = false)
    {
        var shift = (e.Modifiers & OnePlatform.KeyModifiers.Shift) != 0;
        var modifiers = DomModifiersOf(e.Modifiers);
        var domKey = KeyNames.ToDomKey(e.Key, shift);
        var domCode = KeyNames.ToDomCode(e.Key);
        var down = e.Kind == EventKind.KeyDown;

        if (RaiseKey(PreviewKey, e, domKey, domCode, down))
        {
            return true;
        }

        // Asked before the page sees the key: a field that has an edit to undo takes the chord itself (the engine does it), and the app's history waits.
        var undoChord = down ? UndoChordOf(e, domKey) : UndoShortcut.None;
        var fieldUndoes = undoChord != UndoShortcut.None && _screen.TextHistoryAvailable(undoChord == UndoShortcut.Redo);

        // Keys pressed during a composition belong to the input method (UI Events: isComposing), and the page must not also act on them as it would on a
        // plain key: Enter that commits is not a new line, Backspace that edits the preedit does not delete committed text.
        _screen.Key(domKey, domCode, down, modifiers, composing || _screen.IsComposing, typesText);
        // A focused field consumes Ctrl+Z whether or not it had an edit to undo, which reads as "prevented"; with nothing of its own to undo the
        // chord goes on to the app's history. A page listener that cancels the key keeps it (outside fields, where nothing else would have taken it).
        var appUndo = undoChord != UndoShortcut.None && !fieldUndoes;
        if (_screen.LastKeyPrevented && !(appUndo && _screen.EditableFocused))
        {
            return false;
        }

        if (down && ((appUndo && ApplyUndoChord(undoChord)) || TryHistoryKey(e) || TryZoomKey(e, domKey, domCode) || TryPrintKey(e, domKey) || TryFindKey(e, domKey) || TryFullscreenKey(e)))
        {
            return false;
        }

        if (!RaiseKey(KeyUnhandled, e, domKey, domCode, down) && down && IsAccessKeyChord(e.Modifiers, OperatingSystem.IsMacOS()) && domKey.Length == 1)
        {
            _screen.RunAccessKey(domKey);
        }

        return false;
    }

    // Fullscreen API: the user agent gives the person a way out, and Escape is it. Only a fullscreen an element asked for ends this way; a window the
    // program put into fullscreen itself keeps the program's own exit. A page that handles Escape (a dialog, a popover) has already taken the key.
    private bool TryFullscreenKey(in PlatformEvent e)
    {
        if (!_elementFullscreen || e.Key != OnePlatform.Key.Escape || e.Modifiers != OnePlatform.KeyModifiers.None)
        {
            return false;
        }

        Fullscreen = false;
        return true;
    }

    private bool RaiseKey(Action<WindowKey>? hook, in PlatformEvent e, string domKey, string domCode, bool down)
    {
        if (hook is null)
        {
            return false;
        }

        var args = new WindowKey(this, e.Key, domKey, domCode, down, e.Modifiers);
        hook(args);
        return args.Handled;
    }

    // HTML §6.7.3 leaves the chord to the user agent. Alt on Windows and Linux, Control+Option on macOS; Shift may be added on either, as browsers allow.
    internal static bool IsAccessKeyChord(OnePlatform.KeyModifiers modifiers, bool mac)
    {
        var rest = modifiers & ~OnePlatform.KeyModifiers.Shift;
        return mac ? rest == (OnePlatform.KeyModifiers.Control | OnePlatform.KeyModifiers.Alt) : rest == OnePlatform.KeyModifiers.Alt;
    }

    /// <summary>
    /// How this window is presented and why it is not on the GPU. A window moves from the GPU to the CPU at most once (when the GPU fails for it) and
    /// never back, so it cannot flap.
    /// </summary>
    public PresenterStatus Presenter => PresenterStatus.For(_host.Device is not null, _host.PresenterReason, _host.PresenterDetail, Window.CanPresentPixels, _fallback);

    /// <summary>
    /// The GPU device this window draws with, or null when it is drawn on the CPU (no device could be made, <see cref="AppOptions.UseGpu"/> is false, or the GPU failed for this
    /// window). The device is shared by the app's windows. It is for diagnostics and tests, such as <c>GpuDevice.SimulateLoss()</c> to see the window fall back to the CPU
    /// presenter (<see cref="Presenter"/> then reports <see cref="PresenterReason.GpuFailed"/>); do not dispose it. Read it on the UI thread.
    /// </summary>
    public GpuDevice? GpuDevice => _fallback is null ? _host.Device : null;

    private PresenterStatus? _fallback;

    // Called for a window made without a GPU device: if it is a real window that cannot show CPU pixels, nothing can ever draw it.
    internal void RequireCpuPresenter()
    {
        if (Window.NativeHandle.Kind != NativeWindowKind.None && !Window.CanPresentPixels)
        {
            var status = Presenter;
            throw new PresenterUnavailableException(status,
                "No presenter can draw this window: the GPU is not used (" + status.Reason + (status.Detail is null ? "" : ": " + status.Detail) + ") and the " + _host.Platform.Backend +
                " backend cannot show CPU pixels (Window.CanPresentPixels is false). Expected a working GPU device, or a backend with CPU presentation (Windows, X11, Wayland, Android, iOS).");
        }
    }

    // Draws the page to the window, and hands the presented pixels to grab when asked.
    /// <summary>The status bar icon colour this window was given; <c>Auto</c> picks it from the page.</summary>
    internal SystemBarStyle SystemBarStyle { get; set; }

    /// <summary>The window's <see cref="AppWindowOptions.ViewportFit"/>, used when the document has no viewport tag.</summary>
    internal ViewportFit ViewportFit { get; set; }

    // The status bar is the system's, drawn over the top edge of the page: its icons need the colour that contrasts with what the page shows there.
    private void FollowPageForSystemBars()
    {
        if (!RunningOn.Phone || Window.IsClosed)
        {
            return;
        }

        var style = SystemBarStyle;
        if (style == SystemBarStyle.Auto)
        {
            style = _screen.TopEdgeIsLight() switch
            {
                true => SystemBarStyle.DarkContent,
                false => SystemBarStyle.LightContent,
                null => SystemBarStyle.Auto,
            };
        }

        Window.SetSystemBarStyle(style);
    }

    internal void Present(Action<CapturedFrame>? grab)
    {
        FollowPageForSystemBars();
        var device = _fallback is null ? _host.Device : null;
        if (device is null && !Window.IsClosed && !Window.IsMinimized && Window.CanPresentPixels)
        {
            PresentRasterized(grab);
            return;
        }

        if (device is null || Window.IsClosed || Window.NativeHandle.Kind == NativeWindowKind.None || Window.IsMinimized)
        {
            // Nothing to show it on: the change stays recorded as drawn, since the next window or capture draws the page afresh.
            // A window with no surface (headless) still runs its frame hook, so a headless run does what a shown window does; a minimized one does not.
            if (!Window.IsClosed && !Window.IsMinimized)
            {
                RaiseBeforeFrame();
                // The system still hears of the form (the headless backend stands for one), as it would after a shown frame.
                if (!Window.IsClosed)
                {
                    SyncAutofill();
                }
            }

            FrameDone();
            return;
        }

        try
        {
            PresentGpu(device, grab);
        }
        catch (GpuSurfaceLostException)
        {
            // The system took the surface before its event reached us; the event follows and a new surface gets a new swapchain.
            DropSwapchain();
        }
        catch (Exception ex) when (ex is GpuException or DllNotFoundException or EntryPointNotFoundException)
        {
            FallBackToCpu(ex);
        }
    }

    private void PresentGpu(GpuDevice device, Action<CapturedFrame>? grab)
    {
        var swapchain = EnsureSwapchain(device);
        if (grab is null && Window.PresentWouldBlock(strict: true))
        {
            _throttled = true;
            DrawPending = true;
            return;
        }

        _throttled = false;
        swapchain.AcquireTimeout = TimeSpan.FromMilliseconds(100);
        if (swapchain.TryAcquire(out var backbuffer) != AcquireStatus.Ready)
        {
            DrawPending = true;
            _throttled = true;
            return;
        }

        RaiseBeforeFrame();
        // Closing the window from the handler, or from an event the page raised there, has destroyed the swapchain and its acquired image.
        if (Window.IsClosed)
        {
            return;
        }

        // A capture in the handler that failed replaces the swapchain or the presenter and leaves the window open. What the handler changed
        // already counts as taken, so it takes another frame to show it.
        if (!ReferenceEquals(swapchain, _swapchain))
        {
            DrawPending = true;
            return;
        }

        Window.OnPresenting();
        var drawer = _host.Drawer;
        var damage = DrawGpuFrame(device, swapchain, backbuffer, grab is not null);
        GpuAfterDraw?.Invoke(device, backbuffer);
        if (grab is not null)
        {
            grab(new CapturedFrame((int)backbuffer.Width, (int)backbuffer.Height, drawer.Read(backbuffer), "window: " + device.Adapter.Name));
        }

        GpuSupportsDamage = swapchain.SupportsDamage;
        var presentStart = Stopwatch.GetTimestamp();
        if (damage.Length > 0 && swapchain.SupportsDamage)
        {
            swapchain.Present(damage);
        }
        else
        {
            swapchain.Present();
        }

        GpuLastPresentMs = Stopwatch.GetElapsedTime(presentStart).TotalMilliseconds;

        if (grab is not null)
        {
            // A readback leaves a staging block the size of the window mapped; an app that only looks once should not keep it.
            device.TrimMemory();
        }

        PresentedFrames++;
        FrameDone();
        SyncTextInput();
    }

    // The GPU failed for this window (swapchain, draw or present). Once is enough: the window draws on the CPU from now on.
    private void FallBackToCpu(Exception ex)
    {
        var status = new PresenterStatus(Window.CanPresentPixels ? PresenterKind.Cpu : PresenterKind.None, PresenterReason.GpuFailed, ex.Message);
        DropSwapchain(redraw: false);
        if (!Window.CanPresentPixels)
        {
            throw new PresenterUnavailableException(status,
                "The GPU failed for this window (" + ex.Message + ") and the " + _host.Platform.Backend +
                " backend cannot show CPU pixels (Window.CanPresentPixels is false). Expected a working GPU swapchain, or a backend with CPU presentation (Windows, X11, Wayland, Android, iOS).", ex);
        }

        _fallback = status;
        DrawPending = true;
        _throttled = false;
        Console.Error.WriteLine("oneapp: GPU presentation failed for window " + Window.Id + " (" + ex.Message + "); drawing it on the CPU instead.");
    }

    // No GPU device (a virtual machine, a remote session): OneRender's rasterizer paints the same display list on the CPU and the window shows the
    // pixels. Only called when the page changed, and the window repaints from its own copy when the system uncovers it, so idle costs nothing.
    private void PresentRasterized(Action<CapturedFrame>? grab)
    {
        var scale = _screen.Size.Scale;
        var (w, h) = _screen.FrameSize;
        if (w <= 0 || h <= 0)
        {
            // Nothing to draw at this size; a resize marks the page changed again. Staying pending would spin the loop.
            DrawPending = false;
            return;
        }

        RaiseBeforeFrame();
        if (Window.IsClosed)
        {
            return;
        }

        var transparent = Window.IsTransparent;
        _screen.Trimmed ??= ReleaseCpuSurface;
        // A change that touched only part of the page (a caret's blink, a hover, a typed letter) redraws that part of the kept surface; anything
        // else, a capture, a see-through window or a size change draws the window whole.
        var partial = _screen.TakePaintRegions(_paintRegions, out var copy) && grab is null && !transparent && _cpuSurface is { } kept
            && kept.Width == w && kept.Height == h && _cpuScale == scale && _cpuBgra is not null;
        var bgra = _cpuBgra;
        if (partial)
        {
            // Only the redrawn rectangles go to the window system: everything outside them is what the window already shows.
            Span<PixelRect> dirty = stackalloc PixelRect[DisplayListLimits.MaxDamageRects + 1];
            var dirtyCount = PageDrawer.PaintRegions(_screen, _cpuSurface!, bgra!, _paintRegions, copy, scale, dirty);

            Window.OnPresenting();
            Window.PresentPixels(bgra!, w, h, dirty[..dirtyCount]);
            PresentedFrames++;
            FrameDone();
            _throttled = false;
            SyncTextInput();
            return;
        }
        else
        {
            var frame = PageDrawer.Rasterize(_screen, w, h, scale, transparent);
            var rgba = frame.Pixels;
            if (bgra is null || bgra.Length != rgba.Length)
            {
                bgra = new byte[rgba.Length];
            }

            PageDrawer.ToWindowPixels(rgba, bgra, w, h, new RectI(0, 0, w, h), transparent);
            if (grab is null && !transparent)
            {
                // The next change redraws into this frame: it is the window's own copy from now on.
                _cpuSurface = new RgbaImage(w, h, rgba);
                _cpuScale = scale;
            }
            else
            {
                // The capture keeps the frame, and a see-through window needs premultiplied pixels every time.
                _cpuSurface = null;
            }

            _cpuBgra = bgra;
            if (grab is not null)
            {
                Window.OnPresenting();
                Window.PresentPixels(bgra, w, h);
                grab(new CapturedFrame(w, h, rgba, "window: cpu rasterizer"));
                PresentedFrames++;
                FrameDone();
                _throttled = false;
                SyncTextInput();
                return;
            }
        }

        Window.OnPresenting();
        Window.PresentPixels(bgra!, w, h);
        PresentedFrames++;
        FrameDone();
        _throttled = false;
        SyncTextInput();
    }

    // The CPU presenter's kept frame (the page's pixels, and the same pixels in the window's byte order): two window-sized arrays an idle app gives back.
    private readonly List<RectI> _paintRegions = [];
    private RgbaImage? _cpuSurface;
    private byte[]? _cpuBgra;
    private float _cpuScale;

    private void ReleaseCpuSurface()
    {
        _cpuSurface = null;
        _cpuBgra = null;
        _screen.RequestFullPaint();
    }

    internal void ReleaseGpu() => DropSwapchain(redraw: false);

    private static int DomButton(MouseButton b) => b switch
    {
        MouseButton.Left => 0,
        MouseButton.Middle => 1,
        MouseButton.Right => 2,
        _ => 3,
    };

    // The device is shared, so another window's failure can have lost it before this window next drew. Resizing then throws; the swapchain is
    // dropped instead and the next draw makes a new one, which fails the same way inside Present and puts the window on the CPU presenter.
    private void ResizeSwapchain(int width, int height)
    {
        try
        {
            _swapchain?.Resize((uint)Math.Max(1, width), (uint)Math.Max(1, height));
        }
        catch (GpuException)
        {
            DropSwapchain();
        }
    }

    private void DropSwapchain(bool redraw = true)
    {
        _swapchain?.Dispose();
        _swapchain = null;
        if (redraw)
        {
            DrawPending = true;
        }
    }

    private GpuSwapchain EnsureSwapchain(GpuDevice device)
    {
        if (_swapchain is not null)
        {
            return _swapchain;
        }

        var h = Window.NativeHandle;
        var source = h.Kind switch
        {
            NativeWindowKind.X11 => SurfaceSource.X11(h.Display, h.Window),
            NativeWindowKind.Wayland => SurfaceSource.Wayland(h.Display, h.Window),
            NativeWindowKind.Browser => SurfaceSource.Canvas("oneapp-canvas"),
            NativeWindowKind.Cocoa or NativeWindowKind.MetalLayer => SurfaceSource.MetalLayer(h.Window),
            NativeWindowKind.Android => SurfaceSource.Android(h.Window),
            _ => SurfaceSource.Win32(h.Display, h.Window),
        };

        // Wayland's own vsync (FIFO) waits inside the present for a frame callback that a covered or minimized window never gets, which
        // would park the loop. Presenting without waiting, and pacing by the window's frame callbacks instead, never blocks.
        var mode = GpuPresentModeOverride ?? (h.Kind == NativeWindowKind.Wayland ? PresentMode.LowLatency : PresentMode.Vsync);
        return _swapchain = device.CreateSwapchain(source, new SwapchainDesc((uint)Window.Width, (uint)Window.Height) { Srgb = true, PresentMode = mode, ImageCount = _host.Options.GpuSwapchainImages, PreserveContents = true, ExtraUsage = TextureUsage.CopyDestination });
    }

    // Tells the window system whether a text field has focus and where its caret is, so input methods can place their popup.
    private void SyncTextInput()
    {
        SyncAutofill();
        var area = _findOpen ? FindInputArea() : _screen.TextCaretArea();
        var wanted = area is not null;
        var rect = area ?? default;
        var options = wanted && !_findOpen ? _screen.TextInputOptions() : new TextInputOptions();
        if (wanted == _textInputWanted && options == _textInputOptions && rect == _textInputArea)
        {
            return;
        }

        _textInputWanted = wanted;
        _textInputArea = rect;
        _textInputOptions = options;
        Window.SetTextInput(wanted, options, rect.X, rect.Y, rect.W, rect.H);
    }
}
