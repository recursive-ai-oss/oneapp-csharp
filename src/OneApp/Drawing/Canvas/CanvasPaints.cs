using System.Numerics;
using OneUI.Canvas;
using RecursiveAI.OneHtml.Css;

namespace OneApp.Rendering;

/// <summary>Straight-alpha RGBA pixels, top row first: what a canvas draws as an image or a pattern.</summary>
internal sealed class PixelImage(int width, int height, byte[] rgba)
{
    public int Width { get; } = width;

    public int Height { get; } = height;

    public byte[] Rgba { get; } = rgba;

    /// <summary>Premultiplied colour at a pixel position (not the centre); outside is transparent.</summary>
    public Vector4 Pixel(int x, int y)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
        {
            return default;
        }

        var i = ((y * Width) + x) * 4;
        var a = Rgba[i + 3] / 255f;
        return new Vector4(Rgba[i] / 255f * a, Rgba[i + 1] / 255f * a, Rgba[i + 2] / 255f * a, a);
    }

    /// <summary>Bilinear sample at a position in pixel units where pixel centres are at half-integers.</summary>
    public Vector4 Sample(float x, float y, bool smooth)
    {
        if (!smooth)
        {
            return Pixel((int)MathF.Floor(x), (int)MathF.Floor(y));
        }

        x -= 0.5f;
        y -= 0.5f;
        var x0 = (int)MathF.Floor(x);
        var y0 = (int)MathF.Floor(y);
        var fx = x - x0;
        var fy = y - y0;
        var top = Vector4.Lerp(Edge(x0, y0), Edge(x0 + 1, y0), fx);
        var bottom = Vector4.Lerp(Edge(x0, y0 + 1), Edge(x0 + 1, y0 + 1), fx);
        return Vector4.Lerp(top, bottom, fy);
    }

    // Beside the image the nearest edge pixel stands in, so a scaled image has no transparent fringe.
    private Vector4 Edge(int x, int y) => Pixel(Math.Clamp(x, 0, Width - 1), Math.Clamp(y, 0, Height - 1));
}

/// <summary>What fills a shape: the colour at a device pixel, premultiplied, 0 to 1.</summary>
internal abstract class CanvasPaintSource
{
    public abstract Vector4 At(float x, float y);

    public static bool TryColor(string? css, out Vector4 premultiplied)
    {
        premultiplied = default;
        if (css is null || !CssColor.TryParse(css.Trim(), out var c) || c.IsCurrentColor || c.Kind != ColorKind.Value)
        {
            return false;
        }

        var (r, g, b, a) = c.ToSrgb();
        var alpha = (float)Math.Clamp(a, 0, 1);
        premultiplied = new Vector4((float)Math.Clamp(r, 0, 1) * alpha, (float)Math.Clamp(g, 0, 1) * alpha, (float)Math.Clamp(b, 0, 1) * alpha, alpha);
        return true;
    }

    public static Vector4 Straight(string css) => TryColor(css, out var p) && p.W > 0 ? new Vector4(p.X / p.W, p.Y / p.W, p.Z / p.W, p.W) : default;
}

internal sealed class SolidPaint(Vector4 premultiplied) : CanvasPaintSource
{
    public Vector4 Color { get; } = premultiplied;

    public override Vector4 At(float x, float y) => Color;
}

internal sealed class GradientPaint : CanvasPaintSource
{
    private readonly CanvasGradientKind _kind;
    private readonly double[] _p;
    private readonly (float Offset, Vector4 Straight)[] _stops;
    private readonly Matrix3x2 _inverse;

    public GradientPaint(CanvasGradient gradient, in Matrix3x2 matrix)
    {
        _kind = gradient.Kind;
        _p = [.. gradient.Parameters];
        var stops = new List<(float, Vector4)>();
        foreach (var s in gradient.ColorStops)
        {
            var c = Straight(s.Color);
            stops.Add(((float)s.Offset, c));
        }

        _stops = [.. stops.OrderBy(static s => s.Item1)];
        Matrix3x2.Invert(matrix, out _inverse);
    }

    public override Vector4 At(float x, float y)
    {
        if (_stops.Length == 0)
        {
            return default;
        }

        var p = Vector2.Transform(new Vector2(x, y), _inverse);
        double t;
        switch (_kind)
        {
            case CanvasGradientKind.Linear:
            {
                var dx = _p[2] - _p[0];
                var dy = _p[3] - _p[1];
                var len2 = (dx * dx) + (dy * dy);
                if (len2 == 0)
                {
                    return default;
                }

                t = (((p.X - _p[0]) * dx) + ((p.Y - _p[1]) * dy)) / len2;
                break;
            }

            case CanvasGradientKind.Radial:
            {
                if (!Radial(p.X, p.Y, out t))
                {
                    return default;
                }

                break;
            }

            default:
            {
                var a = Math.Atan2(p.Y - _p[2], p.X - _p[1]) - _p[0];
                t = (a / (Math.PI * 2)) % 1.0;
                if (t < 0)
                {
                    t += 1;
                }

                break;
            }
        }

        return Lookup((float)Math.Clamp(t, 0, 1));
    }

    private bool Radial(double px, double py, out double t)
    {
        double x0 = _p[0], y0 = _p[1], r0 = _p[2], x1 = _p[3], y1 = _p[4], r1 = _p[5];
        double dx = x1 - x0, dy = y1 - y0, dr = r1 - r0;
        px -= x0;
        py -= y0;
        var a = (dx * dx) + (dy * dy) - (dr * dr);
        var b = (px * dx) + (py * dy) + (r0 * dr);
        var c = (px * px) + (py * py) - (r0 * r0);
        t = 0;
        if (Math.Abs(a) < 1e-12)
        {
            if (Math.Abs(b) < 1e-12)
            {
                return false;
            }

            t = c / (2 * b);
            return r0 + (t * dr) >= 0;
        }

        var disc = (b * b) - (a * c);
        if (disc < 0)
        {
            return false;
        }

        var root = Math.Sqrt(disc);
        var t1 = (b + root) / a;
        var t2 = (b - root) / a;
        if (t1 < t2)
        {
            (t1, t2) = (t2, t1);
        }

        if (r0 + (t1 * dr) >= 0)
        {
            t = t1;
            return true;
        }

        if (r0 + (t2 * dr) >= 0)
        {
            t = t2;
            return true;
        }

        return false;
    }

    private Vector4 Lookup(float t)
    {
        Vector4 c;
        if (t <= _stops[0].Offset)
        {
            c = _stops[0].Straight;
        }
        else if (t >= _stops[^1].Offset)
        {
            c = _stops[^1].Straight;
        }
        else
        {
            var i = 1;
            while (_stops[i].Offset < t)
            {
                i++;
            }

            var (o0, c0) = _stops[i - 1];
            var (o1, c1) = _stops[i];
            c = o1 <= o0 ? c1 : Vector4.Lerp(c0, c1, (t - o0) / (o1 - o0));
        }

        return new Vector4(c.X * c.W, c.Y * c.W, c.Z * c.W, c.W);
    }
}

/// <summary>An image repeated over the canvas (<c>createPattern</c>), or one image drawn once into a rectangle (<c>drawImage</c>).</summary>
internal sealed class ImagePaint : CanvasPaintSource
{
    private readonly PixelImage _image;
    private readonly Matrix3x2 _inverse;
    private readonly CanvasRepetition _repeat;
    private readonly bool _smooth;
    private readonly float _sx, _sy, _sw, _sh;
    private readonly bool _once;

    /// <summary>A pattern: <paramref name="matrix"/> maps pattern space to the device.</summary>
    public ImagePaint(PixelImage image, in Matrix3x2 matrix, CanvasRepetition repeat, bool smooth)
    {
        _image = image;
        _repeat = repeat;
        _smooth = smooth;
        Matrix3x2.Invert(matrix, out _inverse);
        (_sx, _sy, _sw, _sh) = (0, 0, image.Width, image.Height);
    }

    /// <summary>One image: source rectangle <c>s</c> shown in destination rectangle <c>d</c> of user space, mapped to the device by <paramref name="matrix"/>.</summary>
    public ImagePaint(PixelImage image, in Matrix3x2 matrix, float sx, float sy, float sw, float sh, float dx, float dy, float dw, float dh, bool smooth)
    {
        _image = image;
        _smooth = smooth;
        _once = true;
        (_sx, _sy, _sw, _sh) = (sx, sy, sw, sh);
        // Device -> user -> source pixels.
        var toSource = Matrix3x2.CreateTranslation(-dx, -dy) * Matrix3x2.CreateScale(sw / dw, sh / dh) * Matrix3x2.CreateTranslation(sx, sy);
        Matrix3x2.Invert(matrix, out var inv);
        _inverse = inv * toSource;
    }

    public override Vector4 At(float x, float y)
    {
        var p = Vector2.Transform(new Vector2(x, y), _inverse);
        if (_once)
        {
            // The sampled region stays inside the source rectangle (edge pixels extend to it).
            var px = Math.Clamp(p.X, _sx, _sx + _sw);
            var py = Math.Clamp(p.Y, _sy, _sy + _sh);
            return _image.Sample(px, py, _smooth);
        }

        var u = p.X;
        var v = p.Y;
        var w = _image.Width;
        var h = _image.Height;
        if (_repeat is CanvasRepetition.Repeat or CanvasRepetition.RepeatX)
        {
            u -= MathF.Floor(u / w) * w;
        }
        else if (u < 0 || u >= w)
        {
            return default;
        }

        if (_repeat is CanvasRepetition.Repeat or CanvasRepetition.RepeatY)
        {
            v -= MathF.Floor(v / h) * h;
        }
        else if (v < 0 || v >= h)
        {
            return default;
        }

        return _image.Sample(u, v, _smooth);
    }
}
