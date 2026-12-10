using System.Numerics;
using OneUI.Canvas;

namespace OneApp.Rendering;

// drawFocusIfNeeded: the platform's focus ring around a path when the element is focused (HTML Standard §4.12.5.1.5).
internal sealed partial class CanvasSurface
{
    // The ring is a dark stroke centred on a copy of the path whose corners are rounded, 5 bitmap pixels wide: the outer edge of a right angle then
    // has a radius of about 6 pixels and the inner edge is nearly square, which is how a browser draws it.
    private const double RingWidth = 5;
    private const float RingCorner = 3.5f;

    private void FocusRing(in CanvasCommand c)
    {
        var focused = c.B > 0 || (c.B < 0 && _env.IsFocused((int)c.A));
        if (!focused)
        {
            return;
        }

        var figures = c.Arg is CanvasPath path ? Flatten(path).Figures : _path.Figures;
        if (figures.Count == 0)
        {
            return;
        }

        // The ring is not a drawing the page can style: no alpha, operator, shadow or filter; the clip still holds.
        var saved = _s;
        _s = saved.Copy();
        _s.Alpha = 1;
        _s.Op = CanvasCompositeOperation.SourceOver;
        _s.ShadowColor = default;
        _s.Filter = null;
        try
        {
            var dark = CanvasRaster.Stroke([.. figures.Select(RoundedCorners)], Matrix3x2.Identity, RingWidth, CanvasLineCap.Butt, CanvasLineJoin.Round, 10, [], 0);
            Composite(CanvasRaster.Fill(dark, false, Width, Height), new SolidPaint(new Vector4(16 / 255f, 16 / 255f, 16 / 255f, 1)));
        }
        finally
        {
            _s = saved;
        }
    }

    // A copy of a figure with every sharp turn replaced by a short curve of about RingCorner pixels; gentle turns (a flattened arc) are kept.
    private static Figure RoundedCorners(Figure figure)
    {
        var p = figure.Points;
        if (p.Count < 3)
        {
            return figure;
        }

        var closed = figure.Closed;
        var result = new Figure(p[0]) { Closed = closed };
        result.Points.Clear();
        for (var i = 0; i < p.Count; i++)
        {
            var edge = !closed && (i == 0 || i == p.Count - 1);
            var v = p[i];
            var before = p[(i + p.Count - 1) % p.Count] - v;
            var after = p[(i + 1) % p.Count] - v;
            var lb = before.Length();
            var la = after.Length();
            if (edge || lb < 1e-3f || la < 1e-3f)
            {
                result.Points.Add(v);
                continue;
            }

            var cos = Vector2.Dot(before, after) / (lb * la);
            if (cos > -0.85f)
            {
                // A turn of more than about 30 degrees.
                var t = MathF.Min(RingCorner, MathF.Min(lb, la) / 2);
                var a = v + (before / lb * t);
                var b = v + (after / la * t);
                for (var k = 0; k <= 6; k++)
                {
                    var u = k / 6f;
                    result.Points.Add(((1 - u) * (1 - u) * a) + (2 * (1 - u) * u * v) + (u * u * b));
                }
            }
            else
            {
                result.Points.Add(v);
            }
        }

        return result;
    }
}
