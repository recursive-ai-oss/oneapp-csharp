using System.Numerics;
using OneUI.Canvas;

namespace OneApp.Rendering;

/// <summary>One flattened figure of a path: points in device pixels and whether it was closed.</summary>
internal sealed class Figure(Vector2 start)
{
    public List<Vector2> Points { get; } = [start];

    public bool Closed { get; set; }
}

/// <summary>
/// A canvas path as polylines. Operations arrive in user space and are transformed by the matrix in force when they are added (HTML Standard §4.12.5.1.8),
/// curves are flattened right away, so the result is device pixels.
/// </summary>
internal sealed class FlatPath
{
    private const int MaxPoints = 1 << 21;
    private Vector2 _user;
    private bool _hasCurrent;
    private int _points;

    public List<Figure> Figures { get; } = [];

    public bool IsEmpty => Figures.Count == 0;

    public void Clear()
    {
        Figures.Clear();
        _hasCurrent = false;
        _points = 0;
    }

    private Figure? Last => Figures.Count > 0 ? Figures[^1] : null;

    private void Begin(Vector2 user, in Matrix3x2 m)
    {
        Figures.Add(new Figure(Vector2.Transform(user, m)));
        _user = user;
        _hasCurrent = true;
    }

    // A drawing operation after a closed figure, or on an empty path, starts from the figure's start (or the first point).
    private void Ensure(Vector2 user, in Matrix3x2 m)
    {
        if (Last is not { } f)
        {
            Begin(user, m);
        }
        else if (f.Closed)
        {
            Begin(user, m);
        }
    }

    private void Add(Vector2 user, in Matrix3x2 m)
    {
        if (_points++ > MaxPoints)
        {
            return;
        }

        Last!.Points.Add(Vector2.Transform(user, m));
        _user = user;
    }

    public void MoveTo(double x, double y, in Matrix3x2 m) => Begin(new Vector2((float)x, (float)y), m);

    public void LineTo(double x, double y, in Matrix3x2 m)
    {
        var p = new Vector2((float)x, (float)y);
        if (!_hasCurrent || Last is null)
        {
            Begin(p, m);
            return;
        }

        Ensure(_user, m);
        Add(p, m);
    }

    public void Close(in Matrix3x2 m)
    {
        if (Last is { } f && !f.Closed)
        {
            f.Closed = true;
            // The next operation starts a new figure at this one's start.
            _user = Vector2.Transform(f.Points[0], Invert(m));
        }
    }

    private static Matrix3x2 Invert(in Matrix3x2 m) => Matrix3x2.Invert(m, out var inv) ? inv : Matrix3x2.Identity;

    public void Quad(double cx, double cy, double x, double y, in Matrix3x2 m)
    {
        if (!_hasCurrent)
        {
            Begin(new Vector2((float)cx, (float)cy), m);
        }

        Ensure(_user, m);
        var p0 = Vector2.Transform(_user, m);
        var p1 = Vector2.Transform(new Vector2((float)cx, (float)cy), m);
        var p2 = Vector2.Transform(new Vector2((float)x, (float)y), m);
        var n = Steps(Vector2.Distance(p0, p1) + Vector2.Distance(p1, p2));
        for (var i = 1; i <= n; i++)
        {
            var t = i / (float)n;
            var u = 1 - t;
            Last!.Points.Add((u * u * p0) + (2 * u * t * p1) + (t * t * p2));
        }

        _points += n;
        _user = new Vector2((float)x, (float)y);
    }

    public void Bezier(double c1x, double c1y, double c2x, double c2y, double x, double y, in Matrix3x2 m)
    {
        if (!_hasCurrent)
        {
            Begin(new Vector2((float)c1x, (float)c1y), m);
        }

        Ensure(_user, m);
        var p0 = Vector2.Transform(_user, m);
        var p1 = Vector2.Transform(new Vector2((float)c1x, (float)c1y), m);
        var p2 = Vector2.Transform(new Vector2((float)c2x, (float)c2y), m);
        var p3 = Vector2.Transform(new Vector2((float)x, (float)y), m);
        var n = Steps(Vector2.Distance(p0, p1) + Vector2.Distance(p1, p2) + Vector2.Distance(p2, p3));
        for (var i = 1; i <= n; i++)
        {
            var t = i / (float)n;
            var u = 1 - t;
            Last!.Points.Add((u * u * u * p0) + (3 * u * u * t * p1) + (3 * u * t * t * p2) + (t * t * t * p3));
        }

        _points += n;
        _user = new Vector2((float)x, (float)y);
    }

    private static int Steps(float controlLength) => Math.Clamp((int)MathF.Ceiling(controlLength / 3f) + 2, 4, 160);

    public void Ellipse(double cx, double cy, double rx, double ry, double rotation, double start, double end, bool ccw, in Matrix3x2 m)
    {
        var sweep = end - start;
        const double Two = Math.PI * 2;
        if (!ccw)
        {
            if (sweep >= Two)
            {
                sweep = Two;
            }
            else
            {
                sweep = Mod(sweep, Two);
            }
        }
        else
        {
            if (sweep <= -Two)
            {
                sweep = -Two;
            }
            else
            {
                sweep = -Mod(-sweep, Two);
            }
        }

        var scale = Math.Max(1.0, Math.Max(Math.Abs(rx), Math.Abs(ry)) * Math.Sqrt(Math.Abs((double)m.M11 * m.M22 - (double)m.M12 * m.M21)));
        var step = 2 * Math.Acos(Math.Max(0, 1 - 0.1 / scale));
        var n = Math.Clamp((int)Math.Ceiling(Math.Abs(sweep) / Math.Max(step, 0.01)), 1, 2048);
        var cr = Math.Cos(rotation);
        var sr = Math.Sin(rotation);
        for (var i = 0; i <= n; i++)
        {
            var t = start + (sweep * i / n);
            var ex = rx * Math.Cos(t);
            var ey = ry * Math.Sin(t);
            var p = new Vector2((float)(cx + (ex * cr) - (ey * sr)), (float)(cy + (ex * sr) + (ey * cr)));
            if (i == 0)
            {
                if (_hasCurrent && Last is { Closed: false })
                {
                    Add(p, m);
                }
                else
                {
                    Begin(p, m);
                }
            }
            else
            {
                Add(p, m);
            }
        }
    }

    private static double Mod(double a, double b)
    {
        var r = a % b;
        return r < 0 ? r + b : r;
    }

    public void ArcTo(double x1, double y1, double x2, double y2, double radius, in Matrix3x2 m)
    {
        var p1 = new Vector2((float)x1, (float)y1);
        if (!_hasCurrent)
        {
            Begin(p1, m);
            return;
        }

        var p0 = _user;
        var p2 = new Vector2((float)x2, (float)y2);
        var v0 = p0 - p1;
        var v1 = p2 - p1;
        var cross = (v0.X * v1.Y) - (v0.Y * v1.X);
        if (p0 == p1 || p1 == p2 || radius == 0 || Math.Abs(cross) < 1e-9f * v0.Length() * v1.Length())
        {
            LineTo(p1.X, p1.Y, m);
            return;
        }

        var u0 = Vector2.Normalize(v0);
        var u1 = Vector2.Normalize(v1);
        var angle = MathF.Acos(Math.Clamp(Vector2.Dot(u0, u1), -1f, 1f));
        var d = (float)radius / MathF.Tan(angle / 2);
        var t0 = p1 + (u0 * d);
        var t1 = p1 + (u1 * d);
        var bis = Vector2.Normalize(u0 + u1);
        var c = p1 + (bis * ((float)radius / MathF.Sin(angle / 2)));
        var a0 = Math.Atan2(t0.Y - c.Y, t0.X - c.X);
        var a1 = Math.Atan2(t1.Y - c.Y, t1.X - c.X);
        var sweep = a1 - a0;
        while (sweep > Math.PI)
        {
            sweep -= Math.PI * 2;
        }

        while (sweep < -Math.PI)
        {
            sweep += Math.PI * 2;
        }

        LineTo(t0.X, t0.Y, m);
        Ellipse(c.X, c.Y, radius, radius, 0, a0, a0 + sweep, sweep < 0, m);
        _user = t1;
    }

    public void Rect(double x, double y, double w, double h, in Matrix3x2 m)
    {
        MoveTo(x, y, m);
        Add(new Vector2((float)(x + w), (float)y), m);
        Add(new Vector2((float)(x + w), (float)(y + h)), m);
        Add(new Vector2((float)x, (float)(y + h)), m);
        Close(m);
        _user = new Vector2((float)x, (float)y);
    }

    public void RoundRect(double x, double y, double w, double h, double[] r, in Matrix3x2 m)
    {
        if (w < 0)
        {
            (x, w) = (x + w, -w);
        }

        if (h < 0)
        {
            (y, h) = (y + h, -h);
        }

        // Corner radii x then y for top-left, top-right, bottom-right, bottom-left.
        MoveTo(x + r[0], y, m);
        LineTo(x + w - r[2], y, m);
        Ellipse(x + w - r[2], y + r[3], r[2], r[3], 0, -Math.PI / 2, 0, false, m);
        LineTo(x + w, y + h - r[5], m);
        Ellipse(x + w - r[4], y + h - r[5], r[4], r[5], 0, 0, Math.PI / 2, false, m);
        LineTo(x + r[6], y + h, m);
        Ellipse(x + r[6], y + h - r[7], r[6], r[7], 0, Math.PI / 2, Math.PI, false, m);
        LineTo(x, y + r[1], m);
        Ellipse(x + r[0], y + r[1], r[0], r[1], 0, Math.PI, Math.PI * 1.5, false, m);
        Close(m);
    }

    /// <summary>Adds one recorded path operation, transformed by <paramref name="m"/>.</summary>
    public void Add(in CanvasCommand c, in Matrix3x2 m)
    {
        switch (c.Op)
        {
            case CanvasOp.ClosePath: Close(m); break;
            case CanvasOp.MoveTo: MoveTo(c.A, c.B, m); break;
            case CanvasOp.LineTo: LineTo(c.A, c.B, m); break;
            case CanvasOp.BezierCurveTo: Bezier(c.A, c.B, c.C, c.D, c.E, c.F, m); break;
            case CanvasOp.QuadraticCurveTo: Quad(c.A, c.B, c.C, c.D, m); break;
            case CanvasOp.Arc: Ellipse(c.A, c.B, c.C, c.C, 0, c.D, c.E, c.F != 0, m); break;
            case CanvasOp.ArcTo: ArcTo(c.A, c.B, c.C, c.D, c.E, m); break;
            case CanvasOp.Ellipse when c.Numbers is { Length: >= 8 } n: Ellipse(n[0], n[1], n[2], n[3], n[4], n[5], n[6], n[7] != 0, m); break;
            case CanvasOp.Rect: Rect(c.A, c.B, c.C, c.D, m); break;
            case CanvasOp.RoundRect when c.Numbers is { Length: >= 8 } n: RoundRect(c.A, c.B, c.C, c.D, n, m); break;
            default: break;
        }
    }
}
