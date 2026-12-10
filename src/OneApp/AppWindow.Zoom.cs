using System.Collections.ObjectModel;

namespace OneApp;

// Page zoom, as a browser's: one factor per window that multiplies the display's scale, so the page lays out in fewer, bigger CSS pixels of the same
// window, devicePixelRatio and the resolution media queries follow, and text is rasterized at the zoomed size instead of being stretched.
public sealed partial class AppWindow
{
    private const double MinZoom = 0.25;
    private const double MaxZoom = 5;

    private double _zoom = 1;
    private bool _zoomShortcuts = true;
    private double _zoomWheel;
    private readonly OneApp.Mobile.PinchTracker _pinch = new();
    private double _pinchZoom = 1;

    /// <summary>
    /// The zoom steps Ctrl and +, Ctrl and -, and Ctrl with the mouse wheel move through (1 is 100%): 25%, 33%, 50%, 67%, 75%, 80%, 90%, 100%, 110%, 125%, 150%,
    /// 175%, 200%, 250%, 300%, 400% and 500%, the levels browsers use.
    /// </summary>
    public static IReadOnlyList<double> ZoomLevels { get; } = new ReadOnlyCollection<double>(
        [0.25, 0.33, 0.5, 0.67, 0.75, 0.8, 0.9, 1, 1.1, 1.25, 1.5, 1.75, 2, 2.5, 3, 4, 5]);

    /// <summary>
    /// The page zoom of this window: 1 is 100%, 2 doubles every length in the page, from 0.25 to 5. It multiplies the display's scale and the system's text size, so the page
    /// lays out at the window's width divided by the zoom, <c>devicePixelRatio</c> and the <c>resolution</c> media queries follow, text stays sharp, and pointer positions,
    /// the accessibility tree's bounds, input method rectangles and captures all follow. Setting it re-lays the page out now and raises <see cref="ZoomChanged"/>
    /// when the value changed. Call on the UI thread.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a number from 0.25 to 5.</exception>
    public double Zoom
    {
        get => _zoom;
        set
        {
            if (!(value >= MinZoom && value <= MaxZoom))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The zoom is a factor from 0.25 to 5.");
            }

            if (value == _zoom)
            {
                return;
            }

            _zoom = value;
            if (_screen.Interactive is not null)
            {
                EnsurePage();
                _screen.KeepFocusVisible();
            }

            DrawPending = true;
            ZoomChanged?.Invoke(value);
        }
    }

    /// <summary>Raised on the UI thread with the new zoom after <see cref="Zoom"/> changed, however it was changed: the shortcuts, the wheel, the API or the harness.</summary>
    public event Action<double>? ZoomChanged;

    /// <summary>
    /// Whether Ctrl and +, -, 0 (Command on macOS), the same with the keypad, Ctrl with the mouse wheel, and a two-finger pinch on a touch screen (not on phones) zoom this window. They act only when the page left the key or
    /// wheel step alone: a listener that calls <c>preventDefault()</c> keeps it, as in a browser. The default follows <see cref="AppOptions.ZoomShortcuts"/>.
    /// </summary>
    public bool ZoomShortcuts
    {
        get => _zoomShortcuts;
        set => _zoomShortcuts = value;
    }

    /// <summary>Moves <see cref="Zoom"/> to the next level of <see cref="ZoomLevels"/> above it, if there is one.</summary>
    /// <returns>The zoom after the step.</returns>
    public double ZoomIn()
    {
        foreach (var level in ZoomLevels)
        {
            if (level > _zoom + 1e-9)
            {
                Zoom = level;
                break;
            }
        }

        return _zoom;
    }

    /// <summary>Moves <see cref="Zoom"/> to the next level of <see cref="ZoomLevels"/> below it, if there is one.</summary>
    /// <returns>The zoom after the step.</returns>
    public double ZoomOut()
    {
        for (var i = ZoomLevels.Count - 1; i >= 0; i--)
        {
            if (ZoomLevels[i] < _zoom - 1e-9)
            {
                Zoom = ZoomLevels[i];
                break;
            }
        }

        return _zoom;
    }

    // Two fingers on a touch screen zoom the page as a pinch does in a browser: the zoom the window had when the second finger landed, times how
    // much the fingers spread or closed. It follows <see cref="ZoomShortcuts"/>: a page that handles zoom itself turns it off.
    // Phones keep their own gestures; a pen or a mouse never pinches.
    private bool PinchApplies(OnePlatform.PointerKind kind) =>
        _zoomShortcuts && kind == OnePlatform.PointerKind.Touch && !OperatingSystem.IsAndroid() && !OperatingSystem.IsIOS();

    private void PinchDown(int id, float x, float y)
    {
        _pinch.Down(id, x, y);
        if (_pinch.Active)
        {
            _pinchZoom = _zoom;
        }
    }

    private void PinchMove(int id, float x, float y)
    {
        if (_pinch.Move(id, x, y) is { } ratio)
        {
            Zoom = Math.Clamp(_pinchZoom * ratio, MinZoom, MaxZoom);
        }
    }

    // A touchpad pinch zooms like two fingers on a screen, from the zoom the window had when it began; a pinch the system takes back restores that zoom.
    // A two-finger double tap (smart magnify on macOS) toggles: it zooms in a step, and the next one goes back to the zoom the window had.
    private void TouchpadGesture(in OnePlatform.PlatformEvent e)
    {
        if (!_zoomShortcuts)
        {
            return;
        }

        switch (e.Gesture)
        {
            case OnePlatform.GestureKind.Pinch:
                switch (e.GesturePhase)
                {
                    case OnePlatform.GesturePhase.Begin:
                        _pinch.GestureBegin();
                        _pinchZoom = _zoom;
                        break;
                    case OnePlatform.GesturePhase.Update:
                        if (_pinch.GestureUpdate(e.GestureScale) is { } ratio)
                        {
                            Zoom = Math.Clamp(_pinchZoom * ratio, MinZoom, MaxZoom);
                        }

                        break;
                    case OnePlatform.GesturePhase.Cancel:
                        if (_pinch.Active)
                        {
                            Zoom = _pinchZoom;
                        }

                        _pinch.GestureEnd();
                        break;
                    default:
                        _pinch.GestureEnd();
                        break;
                }

                break;
            case OnePlatform.GestureKind.SmartMagnify:
                if (_smartZoomBefore is { } before && Math.Abs(_zoom - _smartZoomTarget) < 1e-9)
                {
                    _smartZoomBefore = null;
                    Zoom = before;
                }
                else
                {
                    var from = _zoom;
                    var target = Math.Clamp(from * SmartZoomFactor, MinZoom, MaxZoom);
                    if (Math.Abs(target - from) > 1e-9)
                    {
                        _smartZoomBefore = from;
                        _smartZoomTarget = target;
                        Zoom = target;
                    }
                }

                break;
        }
    }

    private const double SmartZoomFactor = 2;
    private double? _smartZoomBefore;
    private double _smartZoomTarget;

    /// <summary>Sets <see cref="Zoom"/> back to 100%.</summary>
    public void ResetZoom() => Zoom = 1;

    // A new window takes its options' choices before its first page exists, so the first layout is already zoomed.
    internal void StartZoom(double zoom, bool shortcuts)
    {
        _zoomShortcuts = shortcuts;
        _zoom = Math.Clamp(double.IsNaN(zoom) ? 1 : zoom, MinZoom, MaxZoom);
        if (_screen.Interactive is not null)
        {
            EnsurePage();
        }
    }

    // The zoom keys are Control and +, -, 0 (Command on macOS), on the main row or the keypad; Shift is allowed because + is Shift and = on most layouts.
    // Returns true when the key was a zoom key and the window zoomed.
    private bool TryZoomKey(in OnePlatform.PlatformEvent e, string domKey, string domCode)
    {
        if (!_zoomShortcuts || e.Kind != OnePlatform.PlatformEventKind.KeyDown || !IsCommandChord(e.Modifiers))
        {
            return false;
        }

        if (domKey is "=" or "+" || domCode is "Equal" or "NumpadAdd")
        {
            ZoomIn();
            return true;
        }

        if (domKey is "-" or "_" || domCode is "Minus" or "NumpadSubtract")
        {
            ZoomOut();
            return true;
        }

        if (domKey == "0" || domCode is "Digit0" or "Numpad0")
        {
            ResetZoom();
            return true;
        }

        return false;
    }

    // The platform's command modifier alone (Shift allowed): Control on Windows and Linux, Command on macOS.
    internal static bool IsCommandChord(OnePlatform.KeyModifiers modifiers)
    {
        var rest = modifiers & ~OnePlatform.KeyModifiers.Shift;
        return rest == (OperatingSystem.IsMacOS() ? OnePlatform.KeyModifiers.Meta : OnePlatform.KeyModifiers.Control);
    }

    // Ctrl and the wheel: a notch zooms one level, a touchpad's small steps add up to one. Up is in.
    private void ZoomWheel(double deltaLines)
    {
        _zoomWheel += deltaLines;
        while (_zoomWheel >= 1)
        {
            _zoomWheel -= 1;
            ZoomIn();
        }

        while (_zoomWheel <= -1)
        {
            _zoomWheel += 1;
            ZoomOut();
        }
    }
}
