using System.Globalization;
using System.Numerics;

namespace OneApp.Rendering;

/// <summary>
/// The CSS filter functions of Filter Effects Level 1 a canvas context's <c>filter</c> applies to what it draws: <c>blur</c>, <c>brightness</c>,
/// <c>contrast</c>, <c>drop-shadow</c>, <c>grayscale</c>, <c>hue-rotate</c>, <c>invert</c>, <c>opacity</c>, <c>saturate</c> and <c>sepia</c>. A <c>url()</c>
/// reference names an SVG filter, which a canvas here has no document to look up, so it passes the picture through unchanged.
/// </summary>
internal sealed class CanvasFilter
{
    private enum Kind { Blur, Brightness, Contrast, DropShadow, Grayscale, HueRotate, Invert, Opacity, Saturate, Sepia, Identity }

    private readonly record struct Fn(Kind Kind, double Amount, double X, double Y, double Blur, Vector4 Color);

    private readonly List<Fn> _fns = [];

    private CanvasFilter()
    {
    }

    /// <summary>A pixel layer: premultiplied colour of a rectangle of the bitmap, 0 to 1.</summary>
    internal sealed class Layer(int x, int y, int width, int height)
    {
        public int X { get; } = x;

        public int Y { get; } = y;

        public int Width { get; } = width;

        public int Height { get; } = height;

        public Vector4[] Pixels { get; } = new Vector4[width * height];
    }

    /// <summary>How far outside a shape the filter can paint, in pixels.</summary>
    public int Reach
    {
        get
        {
            double reach = 0;
            foreach (var f in _fns)
            {
                if (f.Kind == Kind.Blur)
                {
                    reach += (3 * f.Amount) + 1;
                }
                else if (f.Kind == Kind.DropShadow)
                {
                    reach += (3 * f.Blur) + Math.Max(Math.Abs(f.X), Math.Abs(f.Y)) + 1;
                }
            }

            return (int)Math.Min(2048, Math.Ceiling(reach));
        }
    }

    /// <summary>Reads a <c>filter</c> value; null for <c>none</c>, for a string that is not a filter list, and when no function does anything.</summary>
    /// <param name="css">The value as the component wrote it.</param>
    /// <param name="emPixels">The size of an <c>em</c>, from the context's font.</param>
    public static CanvasFilter? Parse(string? css, double emPixels)
    {
        if (string.IsNullOrWhiteSpace(css))
        {
            return null;
        }

        var text = css.Trim();
        if (text.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var filter = new CanvasFilter();
        var i = 0;
        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                i++;
                continue;
            }

            var open = text.IndexOf('(', i);
            if (open < 0)
            {
                return null;
            }

            var depth = 0;
            var close = -1;
            for (var j = open; j < text.Length; j++)
            {
                if (text[j] == '(')
                {
                    depth++;
                }
                else if (text[j] == ')' && --depth == 0)
                {
                    close = j;
                    break;
                }
            }

            if (close < 0)
            {
                return null;
            }

            var name = text[i..open].Trim().ToLowerInvariant();
            var args = text[(open + 1)..close].Trim();
            if (!filter.Add(name, args, emPixels))
            {
                return null;
            }

            i = close + 1;
        }

        return filter._fns.Exists(static f => f.Kind != Kind.Identity) ? filter : null;
    }

    private bool Add(string name, string args, double em)
    {
        switch (name)
        {
            case "url":
                _fns.Add(new Fn(Kind.Identity, 0, 0, 0, 0, default));
                return true;
            case "blur":
                if (args.Length == 0)
                {
                    return true;
                }

                if (!TryLength(args, em, out var sd) || sd < 0)
                {
                    return false;
                }

                _fns.Add(new Fn(Kind.Blur, sd, 0, 0, 0, default));
                return true;
            case "hue-rotate":
            {
                var angle = 0.0;
                if (args.Length > 0 && !TryAngle(args, out angle))
                {
                    return false;
                }

                _fns.Add(new Fn(Kind.HueRotate, angle, 0, 0, 0, default));
                return true;
            }

            case "drop-shadow":
                return AddDropShadow(args, em);
            default:
            {
                var kind = name switch
                {
                    "brightness" => Kind.Brightness,
                    "contrast" => Kind.Contrast,
                    "grayscale" => Kind.Grayscale,
                    "invert" => Kind.Invert,
                    "opacity" => Kind.Opacity,
                    "saturate" => Kind.Saturate,
                    "sepia" => Kind.Sepia,
                    _ => Kind.Identity,
                };
                if (kind == Kind.Identity)
                {
                    return false;
                }

                var amount = 1.0;
                if (args.Length > 0 && !TryAmount(args, out amount))
                {
                    return false;
                }

                if (kind is Kind.Grayscale or Kind.Invert or Kind.Opacity or Kind.Sepia)
                {
                    amount = Math.Min(1, amount);
                }

                _fns.Add(new Fn(kind, amount, 0, 0, 0, default));
                return true;
            }
        }
    }

    private bool AddDropShadow(string args, double em)
    {
        var lengths = new List<double>();
        var color = new Vector4(0, 0, 0, 1);
        foreach (var token in SplitTop(args))
        {
            if (TryLength(token, em, out var len))
            {
                lengths.Add(len);
            }
            else if (CanvasPaintSource.TryColor(token, out var c))
            {
                color = c;
            }
            else
            {
                return false;
            }
        }

        if (lengths.Count is < 2 or > 3 || (lengths.Count == 3 && lengths[2] < 0))
        {
            return false;
        }

        _fns.Add(new Fn(Kind.DropShadow, 0, lengths[0], lengths[1], lengths.Count == 3 ? lengths[2] : 0, color));
        return true;
    }

    // Splits at spaces outside parentheses, so rgb(1 2 3) stays one token.
    private static List<string> SplitTop(string s)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = -1;
        for (var i = 0; i <= s.Length; i++)
        {
            var c = i < s.Length ? s[i] : ' ';
            if (c == '(')
            {
                depth++;
            }
            else if (c == ')')
            {
                depth--;
            }

            if (char.IsWhiteSpace(c) && depth == 0)
            {
                if (start >= 0)
                {
                    parts.Add(s[start..i]);
                    start = -1;
                }
            }
            else if (start < 0)
            {
                start = i;
            }
        }

        return parts;
    }

    private static bool TryNumber(string s, out double v) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);

    private static bool TryAmount(string s, out double v)
    {
        if (s.EndsWith('%'))
        {
            var ok = TryNumber(s[..^1], out v);
            v /= 100;
            return ok && v >= 0;
        }

        return TryNumber(s, out v) && v >= 0;
    }

    private static bool TryAngle(string s, out double radians)
    {
        radians = 0;
        s = s.ToLowerInvariant();
        (string Unit, double Factor)[] units = [("deg", Math.PI / 180), ("grad", Math.PI / 200), ("rad", 1), ("turn", Math.PI * 2)];
        foreach (var (unit, factor) in units)
        {
            if (s.EndsWith(unit, StringComparison.Ordinal) && TryNumber(s[..^unit.Length], out var n))
            {
                radians = n * factor;
                return true;
            }
        }

        return TryNumber(s, out var zero) && zero == 0;
    }

    private static bool TryLength(string s, double em, out double px)
    {
        px = 0;
        s = s.Trim().ToLowerInvariant();
        (string Unit, double Factor)[] units =
        [
            ("px", 1), ("rem", 16), ("em", em), ("pt", 96.0 / 72), ("pc", 16), ("cm", 96 / 2.54), ("mm", 96 / 25.4), ("q", 96 / 101.6), ("in", 96),
        ];
        foreach (var (unit, factor) in units)
        {
            if (s.EndsWith(unit, StringComparison.Ordinal) && TryNumber(s[..^unit.Length], out var n))
            {
                px = n * factor;
                return true;
            }
        }

        return TryNumber(s, out var zero) && zero == 0;
    }

    /// <summary>Runs every function over a layer in order; the result may be a larger layer (a blur spreads past the shape).</summary>
    public Layer Apply(Layer layer)
    {
        foreach (var f in _fns)
        {
            switch (f.Kind)
            {
                case Kind.Blur:
                    Blur(layer.Pixels, layer.Width, layer.Height, (float)f.Amount);
                    break;
                case Kind.DropShadow:
                    DropShadow(layer, f);
                    break;
                case Kind.Opacity:
                    for (var i = 0; i < layer.Pixels.Length; i++)
                    {
                        layer.Pixels[i] *= (float)f.Amount;
                    }

                    break;
                case Kind.Identity:
                    break;
                default:
                    Colors(layer.Pixels, f);
                    break;
            }
        }

        return layer;
    }

    private static void Colors(Vector4[] px, in Fn f)
    {
        var m = Matrix(f);
        for (var i = 0; i < px.Length; i++)
        {
            var p = px[i];
            if (p.W <= 0)
            {
                continue;
            }

            var c = new Vector3(p.X, p.Y, p.Z) / p.W;
            c = f.Kind switch
            {
                Kind.Brightness => c * (float)f.Amount,
                Kind.Contrast => (c * (float)f.Amount) + new Vector3((float)(0.5 - (0.5 * f.Amount))),
                Kind.Invert => (c * (float)(1 - (2 * f.Amount))) + new Vector3((float)f.Amount),
                _ => new Vector3(Vector3.Dot(m.Row0, c), Vector3.Dot(m.Row1, c), Vector3.Dot(m.Row2, c)),
            };
            c = Vector3.Clamp(c, Vector3.Zero, Vector3.One) * p.W;
            px[i] = new Vector4(c, p.W);
        }
    }

    private readonly record struct Mat3(Vector3 Row0, Vector3 Row1, Vector3 Row2);

    // The colour matrices of Filter Effects Level 1, §"Filter functions".
    private static Mat3 Matrix(in Fn f)
    {
        var a = (float)f.Amount;
        switch (f.Kind)
        {
            case Kind.Grayscale:
            {
                var k = 1 - a;
                return new Mat3(
                    new Vector3(0.2126f + (0.7874f * k), 0.7152f - (0.7152f * k), 0.0722f - (0.0722f * k)),
                    new Vector3(0.2126f - (0.2126f * k), 0.7152f + (0.2848f * k), 0.0722f - (0.0722f * k)),
                    new Vector3(0.2126f - (0.2126f * k), 0.7152f - (0.7152f * k), 0.0722f + (0.9278f * k)));
            }

            case Kind.Sepia:
            {
                var k = 1 - a;
                return new Mat3(
                    new Vector3(0.393f + (0.607f * k), 0.769f - (0.769f * k), 0.189f - (0.189f * k)),
                    new Vector3(0.349f - (0.349f * k), 0.686f + (0.314f * k), 0.168f - (0.168f * k)),
                    new Vector3(0.272f - (0.272f * k), 0.534f - (0.534f * k), 0.131f + (0.869f * k)));
            }

            case Kind.Saturate:
                return new Mat3(
                    new Vector3(0.213f + (0.787f * a), 0.715f - (0.715f * a), 0.072f - (0.072f * a)),
                    new Vector3(0.213f - (0.213f * a), 0.715f + (0.285f * a), 0.072f - (0.072f * a)),
                    new Vector3(0.213f - (0.213f * a), 0.715f - (0.715f * a), 0.072f + (0.928f * a)));
            default:
            {
                var cos = (float)Math.Cos(f.Amount);
                var sin = (float)Math.Sin(f.Amount);
                return new Mat3(
                    new Vector3(0.213f + (cos * 0.787f) - (sin * 0.213f), 0.715f - (cos * 0.715f) - (sin * 0.715f), 0.072f - (cos * 0.072f) + (sin * 0.928f)),
                    new Vector3(0.213f - (cos * 0.213f) + (sin * 0.143f), 0.715f + (cos * 0.285f) + (sin * 0.140f), 0.072f - (cos * 0.072f) - (sin * 0.283f)),
                    new Vector3(0.213f - (cos * 0.213f) - (sin * 0.787f), 0.715f - (cos * 0.715f) + (sin * 0.715f), 0.072f + (cos * 0.928f) + (sin * 0.072f)));
            }
        }
    }

    private static void DropShadow(Layer layer, in Fn f)
    {
        var w = layer.Width;
        var h = layer.Height;
        var shadow = new Vector4[layer.Pixels.Length];
        var dx = (int)Math.Round(f.X);
        var dy = (int)Math.Round(f.Y);
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var sx = x - dx;
                var sy = y - dy;
                if ((uint)sx < (uint)w && (uint)sy < (uint)h)
                {
                    shadow[(y * w) + x] = f.Color * layer.Pixels[(sy * w) + sx].W;
                }
            }
        }

        if (f.Blur > 0)
        {
            Blur(shadow, w, h, (float)f.Blur);
        }

        for (var i = 0; i < shadow.Length; i++)
        {
            var top = layer.Pixels[i];
            layer.Pixels[i] = top + (shadow[i] * (1 - top.W));
        }
    }

    /// <summary>A Gaussian blur of the given standard deviation in pixels, as two separable passes; what is outside the layer is transparent.</summary>
    internal static void Blur(Vector4[] px, int w, int h, float sigma)
    {
        if (sigma <= 0.05f)
        {
            return;
        }

        var radius = Math.Max(1, (int)MathF.Ceiling(sigma * 3));
        var kernel = new float[(2 * radius) + 1];
        var sum = 0f;
        for (var i = -radius; i <= radius; i++)
        {
            var v = MathF.Exp(-(i * i) / (2 * sigma * sigma));
            kernel[i + radius] = v;
            sum += v;
        }

        for (var i = 0; i < kernel.Length; i++)
        {
            kernel[i] /= sum;
        }

        var line = new Vector4[Math.Max(w, h)];
        for (var y = 0; y < h; y++)
        {
            Convolve(px, y * w, 1, w, kernel, radius, line);
        }

        for (var x = 0; x < w; x++)
        {
            Convolve(px, x, w, h, kernel, radius, line);
        }
    }

    private static void Convolve(Vector4[] px, int start, int step, int n, float[] kernel, int radius, Vector4[] line)
    {
        for (var i = 0; i < n; i++)
        {
            var acc = Vector4.Zero;
            var from = Math.Max(0, i - radius);
            var to = Math.Min(n - 1, i + radius);
            for (var j = from; j <= to; j++)
            {
                acc += px[start + (j * step)] * kernel[j - i + radius];
            }

            line[i] = acc;
        }

        for (var i = 0; i < n; i++)
        {
            px[start + (i * step)] = line[i];
        }
    }
}
