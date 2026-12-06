using OneRender.Interaction;

namespace OneApp.Mobile;

/// <summary>What a touch gesture needs from the page it drives. Positions and deltas are in CSS pixels.</summary>
internal interface ITouchSurface
{
    /// <summary>Sends a touch pointer event (<c>pointerType</c> <c>touch</c>) at a position.</summary>
    void Pointer(PointerAction action, int pointerId, double x, double y);

    /// <summary>Scrolls whatever scrolls under a position by a delta (positive moves the content's end into view). True when something moved.</summary>
    bool Scroll(double x, double y, double dx, double dy);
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

    private enum Phase { Idle, Pending, Scrolling, Ignored }

    private readonly ITouchSurface _surface;
    private readonly (double T, double X, double Y)[] _samples = new (double, double, double)[16];
    private int _sampleCount;
    private int _sampleHead;
    private Phase _phase;
    private int _id;
    private double _startX, _startY, _lastX, _lastY;
    private bool _flinging;
    private double _flingX, _flingY, _vx, _vy, _flingTime;

    public TouchGestures(ITouchSurface surface) => _surface = surface;

    /// <summary>True while a fling is running and needs frames.</summary>
    public bool IsFlinging => _flinging;

    /// <summary>A finger touched down.</summary>
    public void Down(int id, double x, double y, double now)
    {
        if (_phase is Phase.Pending)
        {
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

        _phase = Phase.Pending;
        // The press alone: OneRender takes a touch contact that moves past the touch slop as a pan of its own, measured from where its last press
        // began, so a move reported before this press (a finger that is not down yet) would be taken for the end of the previous contact's pan.
        _surface.Pointer(PointerAction.Down, id, x, y);
    }

    /// <summary>A finger moved.</summary>
    public void Move(int id, double x, double y, double now)
    {
        if (id != _id)
        {
            return;
        }

        switch (_phase)
        {
            case Phase.Pending:
                if (Math.Abs(x - _startX) > Slop || Math.Abs(y - _startY) > Slop)
                {
                    _surface.Pointer(PointerAction.Cancel, id, _lastX, _lastY);
                    _surface.Pointer(PointerAction.Leave, id, _lastX, _lastY);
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
        }
    }

    /// <summary>A finger lifted.</summary>
    public void Up(int id, double x, double y, double now)
    {
        if (id != _id)
        {
            return;
        }

        var phase = _phase;
        _phase = Phase.Idle;
        switch (phase)
        {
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
        if (id != _id)
        {
            return;
        }

        if (_phase is Phase.Pending)
        {
            _surface.Pointer(PointerAction.Cancel, id, _lastX, _lastY);
            _surface.Pointer(PointerAction.Leave, id, _lastX, _lastY);
        }

        _phase = Phase.Idle;
    }

    /// <summary>Stops a running fling (the page changed under it, or the window went away).</summary>
    public void StopFling() => _flinging = false;

    /// <summary>Steps a fling to <paramref name="now"/> (milliseconds on the host's clock).</summary>
    public void Advance(double now)
    {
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

    /// <summary>When the next fling step is due, or infinity when none runs.</summary>
    public double NextWake(double now) => _flinging ? now + 16 : double.PositiveInfinity;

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
