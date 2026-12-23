using OnePlatform;

namespace OneApp;

/// <summary>The window system cannot do what an <see cref="AppWindow"/> member asked for, here: it has no such operation, or not for this window.</summary>
public sealed class WindowOperationUnavailableException : InvalidOperationException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="operation">A short name for what was asked: <c>move</c>, <c>hide</c>, <c>place on a display</c>.</param>
    /// <param name="message">What cannot be done and why, and what to do instead.</param>
    public WindowOperationUnavailableException(string operation, string message)
        : base(message) => Operation = operation;

    /// <summary>The operation that is not available.</summary>
    public string Operation { get; }
}

public sealed partial class AppWindow
{
    // How the window's last known rectangle, state and focus looked, to tell what changed.
    private ScreenRect _lastBounds;
    private WindowState _lastState;
    private bool _lastMinimized;
    private bool _lastVisible = true;
    private bool _lastFocused;
    private bool _tracking;
    private bool _resizable = true;
    private WindowMemory? _memory;
    private string _placementId = "main";
    private bool _filled;

    /// <summary>Normal, maximized or fullscreen. Minimizing is separate: see <see cref="IsMinimized"/>.</summary>
    public WindowState State => Window.State;

    /// <summary>Whether the window fills its display's work area with a frame. False while fullscreen.</summary>
    public bool IsMaximized => Window.IsMaximized;

    /// <summary>Whether the window covers its whole display.</summary>
    public bool IsFullscreen => Window.IsFullscreen;

    /// <summary>Whether the window is minimized (iconified to the taskbar or dock).</summary>
    public bool IsMinimized => Window.IsMinimized;

    /// <summary>Whether the window has the keyboard focus.</summary>
    public bool IsFocused => Window.IsFocused;

    /// <summary>False after <see cref="Hide"/> until <see cref="Show"/>. A window is visible when it opens.</summary>
    public bool IsVisible => Window.IsVisible;

    /// <summary>Whether this window can be placed by the program: true on Windows, X11 and headless; false on Wayland (the compositor places windows), macOS, phones and browsers.</summary>
    public bool CanPlace => Window.CanPlace;

    /// <summary>Whether <see cref="Minimize"/> works for this window. False where the window system offers no minimizing (a Wayland compositor without the capability); a custom title bar should then leave its minimize button out.</summary>
    public bool CanMinimize => Window.CanMinimize;

    /// <summary>Whether <see cref="Hide"/> works for this window: the platform layer can take it off the screen and bring it back (not a phone's or a browser's).</summary>
    public bool CanHide => Window.CanHide;

    /// <summary>The window's current client rectangle in screen pixels: the corner is (0, 0) where <see cref="CanPlace"/> is false. Maximized and fullscreen windows report the rectangle they have now; <see cref="Placement"/> keeps the one to restore to.</summary>
    public ScreenRect Bounds => new(Window.X, Window.Y, Window.Width, Window.Height);

    /// <summary>
    /// Where the window is and how it is shown, as a value an app can keep: the rectangle to restore to (also while maximized or fullscreen), and the state.
    /// <see cref="WindowPlacement.HasPosition"/> is false where <see cref="CanPlace"/> is.
    /// </summary>
    public WindowPlacement Placement => Window.Placement;

    /// <summary>The window's scale: device pixels per logical unit. All sizes and positions of this API are in device pixels.</summary>
    public float Scale => Window.Scale > 0 ? Window.Scale : 1f;

    /// <summary>
    /// Raised when the window's <see cref="Scale"/> changes: the person changed the display scale, or the window moved to a display with another one.
    /// The argument is the new scale. The page has been laid out at it already, and the window keeps its size in logical units, so
    /// <see cref="Bounds"/> (device pixels) changes with it. Raised on the UI thread.
    /// </summary>
    public event Action<float>? ScaleChanged;

    /// <summary>The display most of the window is on, or null when the window system gives no display list (<see cref="AppHost.Displays"/> is empty) or the window's place is unknown (<see cref="CanPlace"/> is false).</summary>
    public AppDisplay? Display
    {
        get
        {
            var displays = _host.Displays;
            if (displays.Count == 0 || !CanPlace)
            {
                return null;
            }

            var b = Bounds;
            AppDisplay? best = null;
            long bestArea = -1;
            foreach (var d in displays)
            {
                long w = Math.Min(b.Right, d.Bounds.Right) - Math.Max(b.X, d.Bounds.X);
                long h = Math.Min(b.Bottom, d.Bounds.Bottom) - Math.Max(b.Y, d.Bounds.Y);
                var area = w > 0 && h > 0 ? w * h : 0;
                if (area > bestArea)
                {
                    best = d;
                    bestArea = area;
                }
            }

            return best;
        }
    }

    /// <summary>Raised when <see cref="State"/> changes: the window was maximized, restored or made fullscreen, by the program, the person or the window system. The new state is the argument.</summary>
    public event Action<WindowState>? StateChanged;

    /// <summary>Raised when the window is minimized or brought back. The argument is the new <see cref="IsMinimized"/>.</summary>
    public event Action<bool>? MinimizedChanged;

    /// <summary>Raised when the window's size or place changed, with the new <see cref="Bounds"/>. While the person drags an edge it comes once per resize the window system reports.</summary>
    public event Action<ScreenRect>? BoundsChanged;

    /// <summary>Raised when the window gains or loses the keyboard focus. The argument is the new <see cref="IsFocused"/>.</summary>
    public event Action<bool>? FocusChanged;

    /// <summary>
    /// Maximizes the window to its display's work area. It is a request: the window system answers with a resize, and <see cref="State"/> and
    /// <see cref="StateChanged"/> follow. Does nothing where the system has no maximized state (phones, browsers).
    /// </summary>
    /// <exception cref="ObjectDisposedException">The window is closed.</exception>
    public void Maximize()
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);
        Window.Maximize();
        FillHeadlessDisplay();
        DrawPending = true;
    }

    /// <summary>Minimizes the window. Which window comes forward instead is the window system's call.</summary>
    /// <exception cref="WindowOperationUnavailableException">The window system cannot minimize this window (<see cref="CanMinimize"/> is false): on Wayland a compositor that leaves minimize out of its capabilities.</exception>
    /// <exception cref="ObjectDisposedException">The window is closed.</exception>
    public void Minimize()
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);
        try
        {
            Window.Minimize();
        }
        catch (MinimizeUnavailableException ex)
        {
            throw new WindowOperationUnavailableException("minimize", ex.Message + " Check CanMinimize first and hide the control when it is false.");
        }
    }

    /// <summary>
    /// Leaves maximized, fullscreen or minimized and returns to the normal window. Where the window system lets a program raise a minimized window
    /// only with proof of a user action (Wayland), a minimized window is asked to come forward and the compositor decides.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The window is closed.</exception>
    public void Restore()
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);
        Window.Restore();
        FillHeadlessDisplay();
        if (Window.IsMinimized)
        {
            try
            {
                Window.Activate();
            }
            catch (ActivationUnavailableException)
            {
                // Nothing more can be asked of this window system.
            }
        }

        DrawPending = true;
    }

    /// <summary>Whether the window is fullscreen. Setting it enters or leaves fullscreen as a request; <see cref="StateChanged"/> follows when the window system agrees.</summary>
    /// <exception cref="ObjectDisposedException">Setting: the window is closed.</exception>
    public bool Fullscreen
    {
        get => Window.IsFullscreen;
        set
        {
            ObjectDisposedException.ThrowIf(IsClosed, this);
            if (value != Window.IsFullscreen)
            {
                Window.SetFullscreen(value);
                DrawPending = true;
            }
        }
    }

    /// <summary>Gives the window the keyboard focus and brings it forward, un-minimizing it; see <see cref="OnePlatform.Window.Activate"/> for what each window system requires.</summary>
    /// <param name="activationToken">The token or startup id that came with the request, or null.</param>
    /// <exception cref="ActivationUnavailableException">The window system has no way to do it for this window.</exception>
    /// <exception cref="ObjectDisposedException">The window is closed.</exception>
    public void Focus(string? activationToken = null) => Window.Activate(activationToken);

    /// <summary>Asks for a new client size in device pixels. It takes effect when the window system agrees, which raises <see cref="BoundsChanged"/>; a size outside the limits is clamped by the window system.</summary>
    /// <param name="width">Client width in pixels, at least 1.</param>
    /// <param name="height">Client height in pixels, at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">A size is below 1.</exception>
    /// <exception cref="ObjectDisposedException">The window is closed.</exception>
    public void Resize(int width, int height)
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        Window.RequestSize(width, height);
    }

    /// <summary>Sets the smallest and largest client size in device pixels the person can resize to; 0 means no limit on that axis.</summary>
    /// <param name="minWidth">Smallest width.</param>
    /// <param name="minHeight">Smallest height.</param>
    /// <param name="maxWidth">Largest width.</param>
    /// <param name="maxHeight">Largest height.</param>
    /// <exception cref="ArgumentOutOfRangeException">A limit is negative.</exception>
    /// <exception cref="ObjectDisposedException">The window is closed.</exception>
    public void SetSizeLimits(int minWidth, int minHeight, int maxWidth, int maxHeight)
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(minWidth);
        ArgumentOutOfRangeException.ThrowIfNegative(minHeight);
        ArgumentOutOfRangeException.ThrowIfNegative(maxWidth);
        ArgumentOutOfRangeException.ThrowIfNegative(maxHeight);
        Window.SetSizeLimits(minWidth, minHeight, maxWidth, maxHeight);
    }

    /// <summary>Moves the window's client area to a position in screen pixels (the space <see cref="AppHost.Displays"/> uses).</summary>
    /// <param name="x">Left edge.</param>
    /// <param name="y">Top edge.</param>
    /// <exception cref="WindowOperationUnavailableException">The window system does not let a program place windows (<see cref="CanPlace"/> is false).</exception>
    /// <exception cref="ObjectDisposedException">The window is closed.</exception>
    public void MoveTo(int x, int y)
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);
        if (!CanPlace)
        {
            throw new WindowOperationUnavailableException("move", "This window system places windows itself (" + _host.Platform.Backend + "), so a program cannot move one. Check CanPlace first; the person moves the window, or an AppWindowOptions.RememberPlacement restore asks the system for the old place where it listens.");
        }

        Window.MoveTo(x, y);
    }

    /// <summary>Puts the window in the middle of a display's work area, keeping its size (reduced to fit if it is larger).</summary>
    /// <param name="display">The display, from <see cref="AppHost.Displays"/>; null for the one the window is on now, else the primary one.</param>
    /// <exception cref="WindowOperationUnavailableException">The window cannot be placed (<see cref="CanPlace"/> is false), or the window system gives no display list.</exception>
    /// <exception cref="ObjectDisposedException">The window is closed.</exception>
    public void Center(AppDisplay? display = null)
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);
        if (!CanPlace)
        {
            throw new WindowOperationUnavailableException("center", "This window system places windows itself (" + _host.Platform.Backend + "), so a program cannot center one. Check CanPlace first.");
        }

        var target = display ?? Display ?? (_host.Displays.Count > 0 ? _host.Displays[0] : null)
            ?? throw new WindowOperationUnavailableException("center", "The window system gives a program no display list, so there is nothing to center on. Check AppHost.Displays first.");
        var area = target.WorkArea;
        var width = Math.Min(Window.Width, area.Width);
        var height = Math.Min(Window.Height, area.Height);
        if (width != Window.Width || height != Window.Height)
        {
            Window.RequestSize(width, height);
        }

        Window.MoveTo(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2);
    }

    /// <summary>Moves the window onto a display, centered in its work area; see <see cref="Center"/>.</summary>
    /// <param name="display">A display from <see cref="AppHost.Displays"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="display"/> is null.</exception>
    /// <exception cref="WindowOperationUnavailableException">The window cannot be placed (<see cref="CanPlace"/> is false).</exception>
    /// <exception cref="ObjectDisposedException">The window is closed.</exception>
    public void MoveToDisplay(AppDisplay display)
    {
        ArgumentNullException.ThrowIfNull(display);
        Center(display);
    }

    /// <summary>
    /// Hides the window: it leaves the screen and the taskbar but stays open, with its page and state, until <see cref="Show"/>. For an app that lives in
    /// the tray.
    /// </summary>
    /// <exception cref="WindowOperationUnavailableException">The platform layer has no hide for this window (<see cref="CanHide"/> is false).</exception>
    /// <exception cref="ObjectDisposedException">The window is closed.</exception>
    public void Hide()
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);
        try
        {
            Window.Hide();
        }
        catch (WindowHideUnavailableException ex)
        {
            throw new WindowOperationUnavailableException("hide", ex.Message + " Minimize it, or close it and open a new one when it is wanted again. Check CanHide first.");
        }
    }

    /// <summary>Shows a window hidden by <see cref="Hide"/>, and brings it forward where the window system allows. Does nothing for a visible window.</summary>
    /// <exception cref="ObjectDisposedException">The window is closed.</exception>
    public void Show()
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);
        if (!Window.IsVisible)
        {
            Window.Show();
            DrawPending = true;
        }
    }

    // A headless window has no window system to size it, so where displays are described (ONEAPP_DISPLAYS) maximizing fills the work area
    // here, and leaving the maximized state puts the window back.
    private void FillHeadlessDisplay()
    {
        if (_host.Platform.Backend != PlatformBackendKind.Headless || Window.IsClosed || Window.IsMaximized == _filled)
        {
            return;
        }

        if (Window.IsMaximized)
        {
            if (Display?.WorkArea is not { } area)
            {
                return;
            }

            _filled = true;
            Window.RequestSize(area.Width, area.Height);
            Window.MoveTo(area.X, area.Y);
        }
        else
        {
            _filled = false;
            var normal = Window.Placement;
            Window.RequestSize(normal.Width, normal.Height);
            Window.MoveTo(normal.X, normal.Y);
        }
    }

    // ---- start, track, remember -----------------------------------------------------------------------------------------------------

    // Applies what AppWindowOptions asked for beyond what the platform window is created with.
    internal void StartPlacement(AppWindowOptions options, bool restored, WindowMemory? memory)
    {
        _resizable = options.Resizable;
        _memory = memory;
        _placementId = options.PlacementId;
        if (!restored)
        {
            if (options.State == WindowState.Maximized)
            {
                Window.Maximize();
            }

            if (options.X is { } x && options.Y is { } y && Window.CanPlace)
            {
                Window.MoveTo(x, y);
            }
            else if (options.Center && Window.CanPlace && (_host.Displays.Count > 0 ? _host.Displays[0] : null) is { } primary)
            {
                Center(primary);
            }
        }

        FillHeadlessDisplay();
        _lastBounds = Bounds;
        _lastState = Window.State;
        _lastMinimized = Window.IsMinimized;
        _lastVisible = Window.IsVisible;
        _lastFocused = Window.IsFocused;
        _tracking = true;
    }

    // Raises the change events for whatever differs from the last look. Cheap enough to run after every event and frame: it reads a few fields.
    private void TrackChanges()
    {
        if (!_tracking || Window.IsClosed)
        {
            return;
        }

        // The window can be maximized without this class: a double click on a frameless title bar, a restored placement.
        FillHeadlessDisplay();

        var state = Window.State;
        var minimized = Window.IsMinimized;
        var focused = Window.IsFocused;
        var visible = Window.IsVisible;
        var bounds = Bounds;
        var moved = bounds != _lastBounds;
        if (!moved && state == _lastState && minimized == _lastMinimized && focused == _lastFocused && visible == _lastVisible)
        {
            return;
        }

        var wasFullscreen = _lastState == WindowState.Fullscreen;
        var wasHidden = _lastMinimized || !_lastVisible;
        var visibleChanged = visible != _lastVisible;
        _lastVisible = visible;

        _lastBounds = bounds;
        var stateChanged = state != _lastState;
        _lastState = state;
        var minimizedChanged = minimized != _lastMinimized;
        _lastMinimized = minimized;
        var focusChanged = focused != _lastFocused;
        _lastFocused = focused;
        if (moved || focusChanged)
        {
            // A move can put the window on another screen, and a focus change is when a screen that came or went is most likely to be noticed.
            _host.RecheckDisplays();
        }

        if (_memory is not null && (moved || stateChanged) && double.IsPositiveInfinity(_saveAt))
        {
            // A program that is killed or loses power never closes its windows: the place is written a second after it last changed, not only at close.
            _saveAt = _host.Now + SaveDelayMilliseconds;
        }

        if (stateChanged)
        {
            if (state != WindowState.Fullscreen)
            {
                _elementFullscreen = false;
            }

            _screen.ReportFullscreen(state == WindowState.Fullscreen);
            StateChanged?.Invoke(state);
            if (wasFullscreen != (state == WindowState.Fullscreen))
            {
                // Fullscreen API: the document hears fullscreenchange when the window enters or leaves fullscreen.
                _screen.DispatchDocumentEvent("fullscreenchange");
            }
        }

        if (minimizedChanged)
        {
            MinimizedChanged?.Invoke(minimized);
        }

        var hidden = minimized || !visible;
        if (hidden != wasHidden)
        {
            // Page Visibility: a minimized or hidden window is not visible to the person. Where the window system tells a program nothing
            // about being covered by another window, that case is not reported.
            _screen.PageHidden = hidden;
            _screen.DispatchDocumentEvent("visibilitychange");
        }

        if (visibleChanged)
        {
            // Hide and Show take the window off the screen and back with its page kept, which is what pagehide and pageshow report for a page that stays alive.
            _screen.DispatchWindowEvent(visible ? "pageshow" : "pagehide");
        }

        if (moved)
        {
            BoundsChanged?.Invoke(bounds);
        }

        if (focusChanged)
        {
            FocusChanged?.Invoke(focused);
        }

    }

    private const double SaveDelayMilliseconds = 1000;
    private double _saveAt = double.PositiveInfinity;

    // The time of the next write of a changed placement, or infinity when nothing waits.
    internal double NextPlacementSave => _saveAt;

    internal void SavePlacementIfDue(double now)
    {
        if (now >= _saveAt)
        {
            _saveAt = double.PositiveInfinity;
            RememberPlacement();
        }
    }

    // Writes the window's rectangle and state to the app's state file when the window asked to be remembered.
    internal void RememberPlacement()
    {
        if (_memory is { } memory)
        {
            _saveAt = double.PositiveInfinity;
            memory.Save(_placementId, Window.Placement);
        }
    }
}
