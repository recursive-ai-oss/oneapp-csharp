using OnePlatform;

namespace OneApp;

// A window without a frame: the page's own title bar moves it, and a thin border around the page resizes it.
public sealed partial class AppWindow
{
    // How far from the window's edge a press starts a resize, in logical units, and how long and how far apart two presses on a title bar are one double click.
    private const float EdgeWidth = 6f;
    private const double DoubleClickMilliseconds = 500;
    private const double DoubleClickDistance = 4;

    private ResizeEdge _edge;
    private double _lastTitlePress = double.NegativeInfinity;
    private float _lastTitleX;
    private float _lastTitleY;

    /// <summary>How many times a press on an <c>app-region: drag</c> area started a move of the window. For tests and the harness.</summary>
    internal int TitleBarMoves { get; private set; }

    /// <summary>How many times a press on the border of a frameless window started a resize. For tests and the harness.</summary>
    internal int EdgeResizes { get; private set; }

    /// <summary>How many times a double click on a title bar toggled maximized. For tests and the harness.</summary>
    internal int TitleBarToggles { get; private set; }

    // A window the platform layer draws no frame for, which the person can still resize: its border is ours to find.
    private bool EdgesApply =>
        _resizable && Window.Decoration == DecorationKind.None && Window.Role is WindowRole.Toplevel or WindowRole.Dialog && !Window.IsMaximized && !Window.IsFullscreen;

    // Which edge or corner of the window a device-pixel point is in, from the window's own size.
    private ResizeEdge EdgeAt(float x, float y)
    {
        var border = EdgeWidth * Scale;
        float w = Window.Width, h = Window.Height;
        bool left = x < border, right = x >= w - border, top = y < border, bottom = y >= h - border;
        // The corners are larger than the edges: a pointer has to land on a six-unit square otherwise.
        if (left || right)
        {
            top |= y < 2 * border;
            bottom |= y >= h - 2 * border;
        }

        if (top || bottom)
        {
            left |= x < 2 * border;
            right |= x >= w - 2 * border;
        }

        var edge = ResizeEdge.None;
        if (left)
        {
            edge |= ResizeEdge.Left;
        }

        if (right)
        {
            edge |= ResizeEdge.Right;
        }

        if (top)
        {
            edge |= ResizeEdge.Top;
        }

        if (bottom)
        {
            edge |= ResizeEdge.Bottom;
        }

        return edge;
    }

    private static SystemCursor CursorFor(ResizeEdge edge) => edge switch
    {
        ResizeEdge.Left or ResizeEdge.Right => SystemCursor.EwResize,
        ResizeEdge.Top or ResizeEdge.Bottom => SystemCursor.NsResize,
        _ when edge == (ResizeEdge.Left | ResizeEdge.Top) => SystemCursor.NwResize,
        _ when edge == (ResizeEdge.Right | ResizeEdge.Top) => SystemCursor.NeResize,
        _ when edge == (ResizeEdge.Left | ResizeEdge.Bottom) => SystemCursor.SwResize,
        _ => SystemCursor.SeResize,
    };

    // The pointer moved: over the border of a frameless window it shows the resize cursor and the page does not see it. True when the page should not.
    private bool FramelessMove(float x, float y)
    {
        var edge = EdgesApply ? EdgeAt(x, y) : ResizeEdge.None;
        if (edge == _edge)
        {
            return edge != ResizeEdge.None;
        }

        var entered = _edge == ResizeEdge.None;
        _edge = edge;
        if (edge == ResizeEdge.None)
        {
            // Back on the page: the page's own cursor is shown again by the caller.
            return false;
        }

        if (entered)
        {
            _screen.PointerLeft();
        }

        Window.SetCursor(CursorFor(edge));
        return true;
    }

    // A press. On the border it starts a resize; on a drag area it starts a move, or maximizes on the second press of a double click. True when the press was used.
    private bool FramelessDown(in PlatformEvent e)
    {
        if (Window.IsFullscreen)
        {
            return false;
        }

        if (e.Button == MouseButton.Left && EdgesApply && EdgeAt(e.X, e.Y) is var edge and not ResizeEdge.None)
        {
            _edge = edge;
            EdgeResizes++;
            Window.StartResize(edge);
            return true;
        }

        if (e.Button is not (MouseButton.Left or MouseButton.Right))
        {
            return false;
        }

        if (_screen.AppRegionAt(e.X, e.Y) != Rendering.AppRegion.Drag)
        {
            return false;
        }

        if (e.Button == MouseButton.Right)
        {
            // The window system's own menu (restore, move, size, close) for a title bar that is not the system's.
            if (Window.Decoration == DecorationKind.None)
            {
                Window.ShowWindowMenu((int)e.X, (int)e.Y);
                return true;
            }

            return false;
        }

        var now = _host.Now;
        var distance = DoubleClickDistance * Scale;
        if (now - _lastTitlePress <= DoubleClickMilliseconds && Math.Abs(e.X - _lastTitleX) <= distance && Math.Abs(e.Y - _lastTitleY) <= distance)
        {
            _lastTitlePress = double.NegativeInfinity;
            if (_resizable)
            {
                TitleBarToggles++;
                if (Window.IsMaximized)
                {
                    Window.Restore();
                }
                else
                {
                    Window.Maximize();
                }

                DrawPending = true;
            }

            return true;
        }

        _lastTitlePress = now;
        _lastTitleX = e.X;
        _lastTitleY = e.Y;
        TitleBarMoves++;
        Window.StartMove();
        return true;
    }
}
