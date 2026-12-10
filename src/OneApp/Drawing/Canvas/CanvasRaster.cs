using System.Numerics;
using OneUI.Canvas;

namespace OneApp.Rendering;

/// <summary>Anti-aliased coverage of polygons, and the stroker that turns lines into polygons.</summary>
internal static class CanvasRaster
{
    private const int Sub = 5;

    /// <summary>Coverage of an area of the canvas: 0 to 255 per pixel inside the rectangle.</summary>
    internal readonly record struct Coverage(int X, int Y, int Width, int Height, byte[] Values)
    {
        public bool IsEmpty => Width <= 0 || Height <= 0;
    }

    /// <summary>Fills the polygons (each implicitly closed) in device pixels, clipped to the bitmap.</summary>
    public static Coverage Fill(IReadOnlyList<IReadOnlyList<Vector2>> polygons, bool evenOdd, int width, int height)
    {
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        foreach (var poly in polygons)
        {
            foreach (var p in poly)
            {
                if (!float.IsFinite(p.X) || !float.IsFinite(p.Y))
                {
                    return default;
                }

                minX = MathF.Min(minX, p.X);
                maxX = MathF.Max(maxX, p.X);
                minY = MathF.Min(minY, p.Y);
                maxY = MathF.Max(maxY, p.Y);
            }
        }

        if (minX > maxX)
        {
            return default;
        }

        var x0 = Math.Max(0, (int)MathF.Floor(minX));
        var y0 = Math.Max(0, (int)MathF.Floor(minY));
        var x1 = Math.Min(width, (int)MathF.Ceiling(maxX));
        var y1 = Math.Min(height, (int)MathF.Ceiling(maxY));
        if (x1 <= x0 || y1 <= y0)
        {
            return default;
        }

        var w = x1 - x0;
        var h = y1 - y0;
        var crossings = new List<(int Row, float X, int Dir)>();
        var rows = h * Sub;
        foreach (var poly in polygons)
        {
            var n = poly.Count;
            if (n < 2)
            {
                continue;
            }

            for (var i = 0; i < n; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % n];
                if (a.Y == b.Y)
                {
                    continue;
                }

                var dir = 1;
                if (a.Y > b.Y)
                {
                    (a, b) = (b, a);
                    dir = -1;
                }

                // Sub-scanline r samples at y0 + (r + 0.5) / Sub.
                var rFirst = Math.Max(0, (int)MathF.Ceiling(((a.Y - y0) * Sub) - 0.5f));
                var rLast = Math.Min(rows - 1, (int)MathF.Ceiling(((b.Y - y0) * Sub) - 0.5f) - 1);
                var slope = (b.X - a.X) / (b.Y - a.Y);
                for (var r = rFirst; r <= rLast; r++)
                {
                    var y = y0 + ((r + 0.5f) / Sub);
                    crossings.Add((r, a.X + ((y - a.Y) * slope) - x0, dir));
                }
            }
        }

        if (crossings.Count == 0)
        {
            return default;
        }

        crossings.Sort(static (p, q) => p.Row != q.Row ? p.Row.CompareTo(q.Row) : p.X.CompareTo(q.X));
        var acc = new float[w * h];
        var i0 = 0;
        while (i0 < crossings.Count)
        {
            var row = crossings[i0].Row;
            var i1 = i0;
            while (i1 < crossings.Count && crossings[i1].Row == row)
            {
                i1++;
            }

            var py = row / Sub;
            var winding = 0;
            for (var k = i0; k < i1 - 1; k++)
            {
                winding += crossings[k].Dir;
                var inside = evenOdd ? ((k - i0) & 1) == 0 : winding != 0;
                if (inside)
                {
                    Span(acc, w, py, crossings[k].X, crossings[k + 1].X);
                }
            }

            i0 = i1;
        }

        var values = new byte[w * h];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = (byte)Math.Clamp((int)MathF.Round(acc[i] * (255f / Sub)), 0, 255);
        }

        return new Coverage(x0, y0, w, h, values);
    }

    // Adds the part of each pixel the span [xa, xb) covers to a sub-scanline's share.
    private static void Span(float[] acc, int w, int row, float xa, float xb)
    {
        xa = Math.Clamp(xa, 0, w);
        xb = Math.Clamp(xb, 0, w);
        if (xb <= xa)
        {
            return;
        }

        var ia = (int)xa;
        var ib = (int)xb;
        var o = row * w;
        if (ia == ib)
        {
            acc[o + ia] += xb - xa;
            return;
        }

        acc[o + ia] += ia + 1 - xa;
        for (var x = ia + 1; x < ib; x++)
        {
            acc[o + x] += 1;
        }

        if (ib < w)
        {
            acc[o + ib] += xb - ib;
        }
    }

    // ---- stroking ----

    /// <summary>The polygons of a stroke: the union (under the non-zero rule) of one piece per segment, join and cap, in device pixels.</summary>
    public static List<IReadOnlyList<Vector2>> Stroke(IReadOnlyList<Figure> figures, in Matrix3x2 matrix, double lineWidth, CanvasLineCap cap, CanvasLineJoin join, double miterLimit, double[] dash, double dashOffset)
    {
        var result = new List<IReadOnlyList<Vector2>>();
        if (!Matrix3x2.Invert(matrix, out var inverse) || !(lineWidth > 0))
        {
            return result;
        }

        var hw = (float)lineWidth / 2;
        var scale = MathF.Sqrt(MathF.Abs((matrix.M11 * matrix.M22) - (matrix.M12 * matrix.M21)));
        var roundSteps = Math.Clamp((int)MathF.Ceiling(MathF.PI * 2 / (2 * MathF.Acos(MathF.Max(0f, 1 - (0.1f / MathF.Max(0.2f, hw * scale)))))), 8, 128);
        foreach (var figure in figures)
        {
            var user = new List<Vector2>(figure.Points.Count);
            foreach (var p in figure.Points)
            {
                var q = Vector2.Transform(p, inverse);
                if (user.Count == 0 || Vector2.DistanceSquared(user[^1], q) > 1e-12f)
                {
                    user.Add(q);
                }
            }

            var closed = figure.Closed && user.Count > 1;
            if (closed && Vector2.DistanceSquared(user[0], user[^1]) < 1e-12f)
            {
                user.RemoveAt(user.Count - 1);
            }

            var pieces = dash.Length > 0 && dash.Sum() > 0 ? Dashes(user, closed, dash, dashOffset) : [(user, closed)];
            foreach (var (line, isClosed) in pieces)
            {
                StrokeLine(line, isClosed, hw, cap, join, (float)miterLimit, roundSteps, matrix, result);
            }
        }

        return result;
    }

    private static List<(List<Vector2> Points, bool Closed)> Dashes(List<Vector2> pts, bool closed, double[] dash, double offset)
    {
        var output = new List<(List<Vector2>, bool)>();
        if (pts.Count < 2)
        {
            return output;
        }

        var list = new List<Vector2>(pts);
        if (closed)
        {
            list.Add(pts[0]);
        }

        var total = dash.Sum();
        var pos = ((offset % total) + total) % total;
        var idx = 0;
        while (pos >= dash[idx])
        {
            pos -= dash[idx];
            idx = (idx + 1) % dash.Length;
        }

        var remaining = dash[idx] - pos;
        var on = (idx & 1) == 0;
        List<Vector2>? current = on ? [list[0]] : null;
        var guard = 0;
        for (var i = 0; i < list.Count - 1 && guard < 200_000; i++)
        {
            var a = list[i];
            var b = list[i + 1];
            var len = Vector2.Distance(a, b);
            var at = 0.0;
            while (len - at > remaining && guard++ < 200_000)
            {
                at += remaining;
                var p = a + ((b - a) * (float)(at / len));
                if (on)
                {
                    current!.Add(p);
                    output.Add((current, false));
                    current = null;
                }
                else
                {
                    current = [p];
                }

                on = !on;
                idx = (idx + 1) % dash.Length;
                remaining = dash[idx];
                if (remaining <= 0)
                {
                    remaining = 1e-6;
                }
            }

            remaining -= len - at;
            current?.Add(b);
        }

        if (on && current is { Count: > 1 })
        {
            output.Add((current, false));
        }

        return output;
    }

    private static void StrokeLine(List<Vector2> p, bool closed, float hw, CanvasLineCap cap, CanvasLineJoin join, float miter, int steps, in Matrix3x2 m, List<IReadOnlyList<Vector2>> output)
    {
        if (p.Count == 0)
        {
            return;
        }

        if (p.Count == 1)
        {
            // A figure of one point shows only with round or square caps.
            if (cap == CanvasLineCap.Round)
            {
                output.Add(Device(Disc(p[0], hw, steps), m));
            }
            else if (cap == CanvasLineCap.Square)
            {
                output.Add(Device([p[0] + new Vector2(-hw, -hw), p[0] + new Vector2(hw, -hw), p[0] + new Vector2(hw, hw), p[0] + new Vector2(-hw, hw)], m));
            }

            return;
        }

        var segments = closed ? p.Count : p.Count - 1;
        var dirs = new Vector2[segments];
        for (var i = 0; i < segments; i++)
        {
            dirs[i] = Vector2.Normalize(p[(i + 1) % p.Count] - p[i]);
        }

        for (var i = 0; i < segments; i++)
        {
            var a = p[i];
            var b = p[(i + 1) % p.Count];
            var d = dirs[i];
            var n = new Vector2(-d.Y, d.X) * hw;
            var ea = a;
            var eb = b;
            if (!closed && cap == CanvasLineCap.Square)
            {
                if (i == 0)
                {
                    ea -= d * hw;
                }

                if (i == segments - 1)
                {
                    eb += d * hw;
                }
            }

            output.Add(Device([ea + n, eb + n, eb - n, ea - n], m));
        }

        if (!closed && cap == CanvasLineCap.Round)
        {
            output.Add(Device(Disc(p[0], hw, steps), m));
            output.Add(Device(Disc(p[^1], hw, steps), m));
        }

        var first = closed ? 0 : 1;
        var last = closed ? segments : segments;
        for (var i = first; i < last; i++)
        {
            var d0 = dirs[(i + segments - 1) % segments];
            var d1 = dirs[i % segments];
            Join(p[i % p.Count], d0, d1, hw, join, miter, steps, m, output);
        }
    }

    private static void Join(Vector2 at, Vector2 d0, Vector2 d1, float hw, CanvasLineJoin join, float miter, int steps, in Matrix3x2 m, List<IReadOnlyList<Vector2>> output)
    {
        var cross = (d0.X * d1.Y) - (d0.Y * d1.X);
        var dot = Vector2.Dot(d0, d1);
        if (Math.Abs(cross) < 1e-6f && dot > 0)
        {
            return;
        }

        if (join == CanvasLineJoin.Round)
        {
            output.Add(Device(Disc(at, hw, steps), m));
            return;
        }

        var side = cross > 0 ? -1f : 1f;
        var n0 = new Vector2(-d0.Y, d0.X) * side * hw;
        var n1 = new Vector2(-d1.Y, d1.X) * side * hw;
        var a = at + n0;
        var b = at + n1;
        if (join == CanvasLineJoin.Miter)
        {
            var cosPhi = dot;
            var ratio = MathF.Sqrt(2 / MathF.Max(1e-6f, 1 + cosPhi));
            if (ratio <= miter && 1 + cosPhi > 1e-6f)
            {
                var tip = at + ((n0 + n1) / (1 + cosPhi));
                output.Add(Device([at, a, tip, b], m));
                return;
            }
        }

        output.Add(Device([at, a, b], m));
    }

    private static List<Vector2> Disc(Vector2 c, float r, int steps)
    {
        var pts = new List<Vector2>(steps);
        for (var i = 0; i < steps; i++)
        {
            var t = i * MathF.PI * 2 / steps;
            pts.Add(c + new Vector2(MathF.Cos(t) * r, MathF.Sin(t) * r));
        }

        return pts;
    }

    // Every piece has the same orientation after the transform, so the non-zero union has no holes where pieces overlap.
    private static List<Vector2> Device(List<Vector2> user, in Matrix3x2 m)
    {
        var pts = new List<Vector2>(user.Count);
        foreach (var p in user)
        {
            pts.Add(Vector2.Transform(p, m));
        }

        var area = 0f;
        for (var i = 0; i < pts.Count; i++)
        {
            var q = pts[(i + 1) % pts.Count];
            area += (pts[i].X * q.Y) - (q.X * pts[i].Y);
        }

        if (area < 0)
        {
            pts.Reverse();
        }

        return pts;
    }
}
