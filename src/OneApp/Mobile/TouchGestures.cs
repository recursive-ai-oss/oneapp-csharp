using OneRender.Interaction;

namespace OneApp.Mobile;

/// <summary>What a finger may do to the page itself at a point, as the CSS <c>touch-action</c> property leaves it.</summary>
[Flags]
internal enum TouchPans
{
    None = 0,
    Left = 1,
    Right = 2,
    Up = 4,
    Down = 8,
    Pinch = 16,
    All = Left | Right | Up | Down | Pinch,
}

/// <summary>What a touch gesture needs from the page it drives. Positions and deltas are in CSS pixels.</summary>
internal interface ITouchSurface
{
    /// <summary>Sends a touch pointer event (<c>pointerType</c> <c>touch</c>) at a position.</summary>
    void Pointer(PointerAction action, int pointerId, double x, double y);

    /// <summary>The gestures <c>touch-action</c> allows at a point.</summary>
    TouchPans Allowed(double x, double y) => TouchPans.All;

    /// <summary>A finger that was the page's own to drag lifts: the page sees it end, and no tap or click.</summary>
    void Lift(int pointerId, double x, double y) => Pointer(PointerAction.Up, pointerId, x, y);

    /// <summary>Scrolls whatever scrolls under a position by a delta (positive moves the content's end into view). True when something moved.</summary>
    bool Scroll(double x, double y, double dx, double dy);

    /// <summary>
    /// A finger has rested in one place for the long-press delay. Returns true when the page took it (it selected a word, say), in which case the
    /// page's own pointer is cancelled and the rest of the touch belongs to the long press.
    /// </summary>
    bool LongPress(double x, double y) => false;

    /// <summary>The finger that began a long press lifted: the place to show a menu for what it selected.</summary>
    void LongPressEnded(double x, double y)
    {
    }

    /// <summary>Whether a selection handle is under a point, so that a finger landing there drags the handle instead of pressing the page.</summary>
    bool HandleAt(double x, double y) => false;

    /// <summary>
    /// Whether a finger at a point takes a resize handle (a text area's or a <c>resize</c> box's corner), which a finger finds in a larger square
    /// than a pointer does. Such a touch is a drag of the handle, not a scroll, however far it moves.
    /// </summary>
    bool ResizeHandleAt(double x, double y) => false;

    /// <summary>A finger landed on a selection handle: whatever hangs off the selection (its menu) steps aside.</summary>
    void HandleGrabbed()
    {
    }

    /// <summary>A finger moved a selection handle to a point (CSS pixels); <paramref name="done"/> is true when it lifted.</summary>
    void HandleDrag(double x, double y, bool done)
    {
    }
}

/// <summary>
/// Turns raw finger input into what a touch browser does with it: a short press that stays put is a pointer press and release (the page's
/// <c>click</c> follows from those), a press that moves past the touch slop becomes a scroll (the page's pointer is cancelled, as browsers do),
/// and lifting a moving finger starts a fling that decays until it stops or reaches the end of the box. The box that scrolls is the one under the finger where it touched down, however far the finger travels, as in a browser. A finger that lands during a fling
/// stops it and does nothing else. Only the first finger acts; a second one cancels what the first began.
/// </summary>
/// <remarks>Not thread-safe: the UI thread only.</remarks>
internal sealed class TouchGestures
{
    /// <summary>Movement, in CSS pixels, before a press becomes a scroll (Android's touch slop is 8 dp).</summary>
    internal const double Slop = 8;

    /// <summary>A fling slower than this (CSS pixels per millisecond) does not start; Android's minimum is 50 dp/s.</summary>
    internal const double MinFlingVelocity = 0.05;

    /// <summary>The fastest fling (Android's maximum is 8000 dp/s).</summary>
    internal const double MaxFlingVelocity = 8;

    /// <summary>The time constant, in milliseconds, of the velocity's exponential decay.</summary>
    internal const double DecayMilliseconds = 325;

    private const double StopVelocity = 0.02;
    private const double SampleWindow = 100;

    private enum Phase { Idle, Pending, Scrolling, Ignored, LongPressed, Handle, Resizing, Page }

    private readonly ITouchSurface _surface;
    private readonly (double T, double X, double Y)[] _samples = new (double, double, double)[16];
    private int _sampleCount;
    private int _sampleHead;
    private Phase _phase;
    private int _id;
    private TouchPans _allowed;
    private readonly List<int> _pageFingers = [];
    private double _startX, _startY, _lastX, _lastY;
    private bool _flinging;
    private double _flingX, _flingY, _vx, _vy, _flingTime;
    private double _longPressAt = double.PositiveInfinity;

    public TouchGestures(ITouchSurface surface) => _surface = surface;

    /// <summary>How long a finger must rest before it is a long press, in milliseconds; the system's own delay is given by the host (500 where it has no setting).</summary>
    public double LongPressMilliseconds { get; set; } = 500;

    /// <summary>True while a fling is running and needs frames.</summary>
    public bool IsFlinging => _flinging;

    /// <summary>A finger touched down.</summary>
    // The page keeps these fingers: no scroll and no fling, and it sees every move until the last one lifts.
    private void GiveToPage(int id)
    {
        _phase = Phase.Page;
        _longPressAt = double.PositiveInfinity;
        _pageFingers.Add(id);
    }

    public void Down(int id, double x, double y, double now)
    {
        if (_phase is Phase.Page)
        {
            _pageFingers.Add(id);
            _surface.Pointer(PointerAction.Down, id, x, y);
            return;
        }

        if (_phase is Phase.Pending)
        {
            if ((_allowed & _surface.Allowed(x, y) & TouchPans.Pinch) == 0)
            {
                GiveToPage(_id);
                _pageFingers.Add(id);
                _surface.Pointer(PointerAction.Down, id, x, y);
                return;
            }

            // A second finger: the page's pointer is cancelled and the gesture is over until all fingers lift.
            _surface.Pointer(PointerAction.Cancel, _id, _lastX, _lastY);
            _surface.Pointer(PointerAction.Leave, _id, _lastX, _lastY);
            _phase = Phase.Ignored;
            return;
        }

        if (_phase is not Phase.Idle)
        {
            return;
        }

        _id = id;
        _startX = _lastX = x;
        _startY = _lastY = y;
        _sampleCount = _sampleHead = 0;
        Sample(now, x, y);
        if (_flinging)
        {
            _flinging = false;
            _phase = Phase.Ignored;
            return;
        }

        if (_surface.HandleAt(x, y))
        {
            // A selection handle takes the finger: the page never sees this touch.
            _phase = Phase.Handle;
            _surface.HandleGrabbed();
            return;
        }

        if (_surface.ResizeHandleAt(x, y))
        {
            // The page's own resize takes every pointer move until the lift (as in a browser), so the finger's travel never turns into a scroll.
            _phase = Phase.Resizing;
            _surface.Pointer(PointerAction.Down, id, x, y);
            return;
        }

        _allowed = _surface.Allowed(x, y);
        _phase = Phase.Pending;
        _longPressAt = now + LongPressMilliseconds;
        // The press alone: OneRender takes a touch contact that moves past the touch slop as a pan of its own, measured from where its last press
        // began, so a move reported before this press (a finger that is not down yet) would be taken for the end of the previous contact's pan.
        _surface.Pointer(PointerAction.Down, id, x, y);
    }

    /// <summary>A finger moved.</summary>
    public void Move(int id, double x, double y, double now)
    {
        if (_phase is Phase.Page)
        {
            if (_pageFingers.Contains(id))
            {
                _surface.Pointer(PointerAction.Move, id, x, y);
            }

            return;
        }

        if (id != _id)
        {
            return;
        }

        switch (_phase)
        {
            case Phase.Pending:
                var (dx, dy) = (x - _startX, y - _startY);
                var pan = Math.Abs(dx) >= Math.Abs(dy) ? (dx < 0 ? TouchPans.Left : TouchPans.Right) : (dy < 0 ? TouchPans.Up : TouchPans.Down);
                if ((Math.Abs(dx) > Slop || Math.Abs(dy) > Slop) && (_allowed & pan) == 0)
                {
                    GiveToPage(id);
                    _surface.Pointer(PointerAction.Move, id, x, y);
                }
                else if (Math.Abs(dx) > Slop || Math.Abs(dy) > Slop)
                {
                    _surface.Pointer(PointerAction.Cancel, id, _lastX, _lastY);
                    _surface.Pointer(PointerAction.Leave, id, _lastX, _lastY);
                    _longPressAt = double.PositiveInfinity;
                    _phase = Phase.Scrolling;
                    Sample(now, x, y);
                    _surface.Scroll(_startX, _startY, _startX - x, _startY - y);
                    _lastX = x;
                    _lastY = y;
                }
                else
                {
                    _lastX = x;
                    _lastY = y;
                    _surface.Pointer(PointerAction.Move, id, x, y);
                }

                break;
            case Phase.Scrolling:
                Sample(now, x, y);
                _surface.Scroll(_startX, _startY, _lastX - x, _lastY - y);
                _lastX = x;
                _lastY = y;
                break;
            case Phase.Handle:
                _lastX = x;
                _lastY = y;
                _surface.HandleDrag(x, y, done: false);
                break;
            case Phase.Resizing:
                _lastX = x;
                _lastY = y;
                _surface.Pointer(PointerAction.Move, id, x, y);
                break;
        }
    }

    /// <summary>A finger lifted.</summary>
    public void Up(int id, double x, double y, double now)
    {
        if (_phase is Phase.Page)
        {
            if (_pageFingers.Remove(id))
            {
                _surface.Lift(id, x, y);
                _surface.Pointer(PointerAction.Leave, id, x, y);
                _phase = _pageFingers.Count == 0 ? Phase.Idle : Phase.Page;
            }

            return;
        }

        if (id != _id)
        {
            return;
        }

        var phase = _phase;
        _phase = Phase.Idle;
        _longPressAt = double.PositiveInfinity;
        switch (phase)
        {
            case Phase.Handle:
                _surface.HandleDrag(x, y, done: true);
                break;
            case Phase.LongPressed:
                _surface.LongPressEnded(x, y);
                break;
            case Phase.Resizing:
                _surface.Pointer(PointerAction.Up, id, x, y);
                _surface.Pointer(PointerAction.Leave, id, x, y);
                break;
            case Phase.Pending:
                _surface.Pointer(PointerAction.Up, id, x, y);
                _surface.Pointer(PointerAction.Leave, id, x, y);
                break;
            case Phase.Scrolling:
                Sample(now, x, y);
                StartFling(x, y, now);
                break;
        }
    }

    /// <summary>The system took the touch away (a gesture of its own, or the window lost the finger).</summary>
    public void Cancel(int id)
    {
        if (_phase is Phase.Page)
        {
            if (_pageFingers.Remove(id))
            {
                _surface.Pointer(PointerAction.Cancel, id, _lastX, _lastY);
                _surface.Pointer(PointerAction.Leave, id, _lastX, _lastY);
                _phase = _pageFingers.Count == 0 ? Phase.Idle : Phase.Page;
            }

            return;
        }

        if (id != _id)
        {
            return;
        }

        if (_phase is Phase.Pending)
        {
            _surface.Pointer(PointerAction.Cancel, id, _lastX, _lastY);
            _surface.Pointer(PointerAction.Leave, id, _lastX, _lastY);
        }
        else if (_phase is Phase.Handle)
        {
            _surface.HandleDrag(_lastX, _lastY, done: true);
        }
        else if (_phase is Phase.Resizing)
        {
            _surface.Pointer(PointerAction.Cancel, id, _lastX, _lastY);
            _surface.Pointer(PointerAction.Leave, id, _lastX, _lastY);
        }

        _phase = Phase.Idle;
        _longPressAt = double.PositiveInfinity;
    }

    /// <summary>Stops a running fling (the page changed under it, or the window went away).</summary>
    public void StopFling() => _flinging = false;

    /// <summary>Steps a fling to <paramref name="now"/> (milliseconds on the host's clock).</summary>
    public void Advance(double now)
    {
        if (_phase is Phase.Pending && now >= _longPressAt)
        {
            _longPressAt = double.PositiveInfinity;
            if (_surface.LongPress(_startX, _startY))
            {
                // The long press is the page's now: what the finger started as a press is cancelled, as a browser's pointer is.
                _surface.Pointer(PointerAction.Cancel, _id, _lastX, _lastY);
                _surface.Pointer(PointerAction.Leave, _id, _lastX, _lastY);
                _phase = Phase.LongPressed;
            }
        }

        if (!_flinging)
        {
            return;
        }

        var dt = now - _flingTime;
        if (dt <= 0)
        {
            return;
        }

        _flingTime = now;
        // Integral of v0 * exp(-t / tau) over the step: the distance the content travelled, independent of the frame rate.
        var decay = Math.Exp(-dt / DecayMilliseconds);
        var travel = DecayMilliseconds * (1 - decay);
        var dx = _vx * travel;
        var dy = _vy * travel;
        _vx *= decay;
        _vy *= decay;
        var moved = _surface.Scroll(_flingX, _flingY, dx, dy);
        if (!moved || Math.Sqrt(_vx * _vx + _vy * _vy) < StopVelocity)
        {
            // The end of the box stops the fling: no overscroll glow or bounce, as a plain scroller behaves.
            _flinging = false;
        }
    }

    /// <summary>When the next fling step or long-press deadline is due, or infinity when none is pending.</summary>
    public double NextWake(double now) => _flinging ? now + 16 : _phase is Phase.Pending && double.IsFinite(_longPressAt) ? Math.Max(now, _longPressAt) : double.PositiveInfinity;

    private void Sample(double t, double x, double y)
    {
        _samples[_sampleHead] = (t, x, y);
        _sampleHead = (_sampleHead + 1) % _samples.Length;
        if (_sampleCount < _samples.Length)
        {
            _sampleCount++;
        }
    }

    private void StartFling(double x, double y, double now)
    {
        // Velocity over the last 100 ms of movement; a finger that rested before lifting has none.
        var newest = _samples[(_sampleHead + _samples.Length - 1) % _samples.Length];
        var oldest = newest;
        for (var i = 1; i < _sampleCount; i++)
        {
            var s = _samples[(_sampleHead + _samples.Length - 1 - i) % _samples.Length];
            if (newest.T - s.T > SampleWindow)
            {
                break;
            }

            oldest = s;
        }

        var span = newest.T - oldest.T;
        if (span <= 0 || now - newest.T > 50)
        {
            return;
        }

        // The content follows the finger, so the scroll delta is the opposite of the finger's velocity.
        var vx = Math.Clamp((oldest.X - newest.X) / span, -MaxFlingVelocity, MaxFlingVelocity);
        var vy = Math.Clamp((oldest.Y - newest.Y) / span, -MaxFlingVelocity, MaxFlingVelocity);
        if (Math.Sqrt(vx * vx + vy * vy) < MinFlingVelocity)
        {
            return;
        }

        (_vx, _vy, _flingX, _flingY, _flingTime, _flinging) = (vx, vy, _startX, _startY, now, true);
    }
}
