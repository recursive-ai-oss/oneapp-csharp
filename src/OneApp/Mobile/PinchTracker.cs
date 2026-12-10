namespace OneApp.Mobile;

/// <summary>
/// Follows the fingers on a touch screen and reports a pinch: two fingers moving apart or together. The ratio is the distance between the two
/// first fingers now over the distance when the second one landed, so a gesture that spreads the fingers to twice their distance reports 2 however it got there.
/// </summary>
/// <remarks>Positions are in any one unit (the ratio does not depend on it). Not thread-safe: the UI thread only.</remarks>
internal sealed class PinchTracker
{
    private const double MinStartDistance = 8;

    private int _a = -1, _b = -1;
    private double _ax, _ay, _bx, _by;
    private double _startDistance;
    private int _down;
    private bool _spent;
    private bool _gesture;

    /// <summary>True while two fingers are down and the distance between them at the start was large enough to measure, or a touchpad pinch is under way.</summary>
    public bool Active => _gesture || _startDistance > 0;

    /// <summary>A touchpad pinch began. The system already reports its size against the start, so <see cref="GestureUpdate"/> passes it through.</summary>
    public void GestureBegin() => _gesture = true;

    /// <summary>A touchpad pinch moved.</summary>
    /// <param name="scale">The size relative to the begin event, 1 at the start, as the system reports it.</param>
    /// <returns>The ratio, or null when no touchpad pinch is under way or the number is not a positive finite one.</returns>
    public double? GestureUpdate(double scale) => _gesture && double.IsFinite(scale) && scale > 0 ? scale : null;

    /// <summary>A touchpad pinch ended or was taken back.</summary>
    public void GestureEnd() => _gesture = false;

    /// <summary>A finger landed. The first two fingers form the pair; later ones are ignored.</summary>
    public void Down(int id, double x, double y)
    {
        _down++;
        if (_spent)
        {
            return;
        }

        if (_a < 0)
        {
            (_a, _ax, _ay) = (id, x, y);
        }
        else if (_b < 0 && id != _a)
        {
            (_b, _bx, _by) = (id, x, y);
            var d = Distance();
            _startDistance = d >= MinStartDistance ? d : 0;
            _spent = _startDistance == 0;
        }
        else
        {
            _spent = true;
            _startDistance = 0;
        }
    }

    /// <summary>A finger moved.</summary>
    /// <returns>The distance now over the distance at the start while the pair is down, else null.</returns>
    public double? Move(int id, double x, double y)
    {
        if (id == _a)
        {
            (_ax, _ay) = (x, y);
        }
        else if (id == _b)
        {
            (_bx, _by) = (x, y);
        }
        else
        {
            return null;
        }

        return Active ? Distance() / _startDistance : null;
    }

    /// <summary>
    /// A finger lifted or the touch was cancelled. Lifting either finger of the pair ends the pinch; the finger left, or one that lands next, does
    /// not begin another until every finger is up, so a gesture that began as a scroll never turns into a zoom.
    /// </summary>
    public void Up(int id)
    {
        if (id == _a || id == _b)
        {
            _startDistance = 0;
            _spent = true;
        }

        _down = Math.Max(0, _down - 1);
        if (_down == 0)
        {
            _a = _b = -1;
            _spent = false;
        }
    }

    private double Distance() => Math.Sqrt(((_ax - _bx) * (_ax - _bx)) + ((_ay - _by) * (_ay - _by)));
}
