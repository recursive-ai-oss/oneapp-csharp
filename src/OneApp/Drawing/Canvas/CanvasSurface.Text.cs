using System.Globalization;
using System.Numerics;
using OneFont;
using OneUI.Canvas;

namespace OneApp.Rendering;

// Text on a canvas: the font shorthand is read, each code point takes its glyph from the first face of the family list that has one, glyphs are
// placed by their advances, and their outlines are filled or stroked like any other path.
internal sealed partial class CanvasSurface
{
    internal readonly record struct ParsedFont(string Family, int Weight, bool Italic, double Size);

    /// <summary>Reads a CSS <c>font</c> shorthand (style, variant, weight, size, family); a value that does not parse gives the default font.</summary>
    internal static ParsedFont ParseFont(string css)
    {
        var weight = 400;
        var italic = false;
        var size = 10.0;
        var family = "sans-serif";
        var tokens = css.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < tokens.Length; i++)
        {
            var t = tokens[i];
            var slash = t.IndexOf('/', StringComparison.Ordinal);
            var sizeText = slash > 0 ? t[..slash] : t;
            if (TryFontSize(sizeText, out var px))
            {
                size = px;
                family = string.Join(' ', tokens.Skip(i + 1));
                if (family.Length == 0)
                {
                    family = "sans-serif";
                }

                break;
            }

            switch (t.ToLowerInvariant())
            {
                case "italic" or "oblique": italic = true; break;
                case "bold": weight = 700; break;
                case "bolder": weight = 700; break;
                case "lighter": weight = 300; break;
                default:
                    if (int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var w) && w is >= 1 and <= 1000)
                    {
                        weight = w;
                    }

                    break;
            }
        }

        return new ParsedFont(family, weight, italic, size);
    }

    private static bool TryFontSize(string t, out double px)
    {
        px = 0;
        double k;
        string number;
        if (t.EndsWith("px", StringComparison.Ordinal))
        {
            (k, number) = (1, t[..^2]);
        }
        else if (t.EndsWith("pt", StringComparison.Ordinal))
        {
            (k, number) = (96.0 / 72, t[..^2]);
        }
        else if (t.EndsWith("rem", StringComparison.Ordinal))
        {
            (k, number) = (16, t[..^3]);
        }
        else if (t.EndsWith("em", StringComparison.Ordinal))
        {
            (k, number) = (10, t[..^2]); // relative to the canvas's own default size
        }
        else if (t.EndsWith('%'))
        {
            (k, number) = (0.1, t[..^1]);
        }
        else
        {
            return false;
        }

        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v < 0 || !double.IsFinite(v))
        {
            return false;
        }

        px = v * k;
        return true;
    }

    private sealed class Glyphs
    {
        public FontFace Face = null!;
        public int Glyph;
        public double Advance;
    }

    private (List<Glyphs> Runs, double Width, double Ascent, double Descent, double Size)? Layout(string text, string fontCss, double letterSpacing, double wordSpacing)
    {
        if (_env.Fonts is not { } library)
        {
            return null;
        }

        var font = ParseFont(fontCss);
        FontStack stack;
        try
        {
            stack = library.Resolve(font.Family, font.Weight, font.Italic);
        }
        catch (FontNotFoundException)
        {
            return null;
        }

        var runs = new List<Glyphs>();
        var width = 0.0;
        foreach (var rune in text.EnumerateRunes())
        {
            var cp = rune.Value;
            if (cp is '\n' or '\r' or '\t' or '\f')
            {
                cp = ' ';
            }

            FontFace? face = null;
            var glyph = 0;
            foreach (var f in stack.Faces)
            {
                glyph = f.GetGlyphIndex(cp);
                if (glyph != 0)
                {
                    face = f;
                    break;
                }
            }

            face ??= stack.Faces[0];
            var advance = face.GetAdvance(glyph) * font.Size / face.UnitsPerEm;
            advance += letterSpacing + (cp == ' ' ? wordSpacing : 0);
            runs.Add(new Glyphs { Face = face, Glyph = glyph, Advance = advance });
            width += advance;
        }

        return (runs, width, stack.Ascent * font.Size, stack.Descent * font.Size, font.Size);
    }

    /// <summary>Measures text (HTML Standard §4.12.5.1.12).</summary>
    public TextMetrics? Measure(string text, CanvasTextStyle style)
    {
        if (Layout(text, style.Font, Length(style.LetterSpacing), Length(style.WordSpacing)) is not var (runs, width, ascent, descent, size))
        {
            return null;
        }

        var left = Anchor(style.TextAlign, style.Direction, width);
        double top = 0, bottom = 0;
        foreach (var g in runs)
        {
            var box = g.Face.GetGlyphBounds(g.Glyph);
            var k = size / g.Face.UnitsPerEm;
            top = Math.Max(top, box.MaxY * k);
            bottom = Math.Max(bottom, -box.MinY * k);
        }

        var emAscent = size * ascent / Math.Max(1e-6, ascent + descent);
        var shift = BaselineShift(style.TextBaseline, size, ascent, descent);
        return new TextMetrics
        {
            Width = width,
            ActualBoundingBoxLeft = -left,
            ActualBoundingBoxRight = width + left,
            ActualBoundingBoxAscent = top + shift,
            ActualBoundingBoxDescent = bottom - shift,
            FontBoundingBoxAscent = ascent + shift,
            FontBoundingBoxDescent = descent - shift,
            EmHeightAscent = emAscent + shift,
            EmHeightDescent = size - emAscent - shift,
            HangingBaseline = (emAscent * 0.8) + shift,
            AlphabeticBaseline = shift,
            IdeographicBaseline = shift - (size - emAscent),
        };
    }

    // x of the text's left edge relative to the anchor.
    private static double Anchor(CanvasTextAlign align, CanvasDirection direction, double width)
    {
        var rtl = direction == CanvasDirection.Rtl;
        return align switch
        {
            CanvasTextAlign.Center => -width / 2,
            CanvasTextAlign.Left => 0,
            CanvasTextAlign.Right => -width,
            CanvasTextAlign.End => rtl ? 0 : -width,
            _ => rtl ? -width : 0,
        };
    }

    // How far the baseline lies below the anchor's y for a textBaseline (positive: down).
    private static double BaselineShift(CanvasTextBaseline baseline, double size, double ascent, double descent)
    {
        var emAscent = size * ascent / Math.Max(1e-6, ascent + descent);
        var emDescent = size - emAscent;
        return baseline switch
        {
            CanvasTextBaseline.Top => emAscent,
            CanvasTextBaseline.Hanging => emAscent * 0.8,
            CanvasTextBaseline.Middle => (emAscent - emDescent) / 2,
            CanvasTextBaseline.Ideographic => -emDescent,
            CanvasTextBaseline.Bottom => -emDescent,
            _ => 0,
        };
    }

    private sealed class Outline(List<Figure> figures, Matrix3x2 m) : IOutlineSink
    {
        private Vector2 _cur;
        private Figure? _fig;

        public void MoveTo(float x, float y)
        {
            _cur = new Vector2(x, y);
            _fig = new Figure(Vector2.Transform(_cur, m)) { Closed = true };
            figures.Add(_fig);
        }

        public void LineTo(float x, float y)
        {
            _cur = new Vector2(x, y);
            _fig?.Points.Add(Vector2.Transform(_cur, m));
        }

        public void QuadTo(float cx, float cy, float x, float y)
        {
            var p0 = _cur;
            var c = new Vector2(cx, cy);
            var p1 = new Vector2(x, y);
            for (var i = 1; i <= 8; i++)
            {
                var t = i / 8f;
                var u = 1 - t;
                _fig?.Points.Add(Vector2.Transform((u * u * p0) + (2 * u * t * c) + (t * t * p1), m));
            }

            _cur = p1;
        }

        public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y)
        {
            var p0 = _cur;
            var c1 = new Vector2(c1x, c1y);
            var c2 = new Vector2(c2x, c2y);
            var p1 = new Vector2(x, y);
            for (var i = 1; i <= 10; i++)
            {
                var t = i / 10f;
                var u = 1 - t;
                _fig?.Points.Add(Vector2.Transform((u * u * u * p0) + (3 * u * u * t * c1) + (3 * u * t * t * c2) + (t * t * t * p1), m));
            }

            _cur = p1;
        }

        public void Close()
        {
        }
    }

    private void DrawText(in CanvasCommand c, bool fill)
    {
        var s = _s;
        if (c.Text is not { Length: > 0 } text || !double.IsFinite(c.A) || !double.IsFinite(c.B))
        {
            return;
        }

        if (Layout(text, s.Font, s.LetterSpacing, s.WordSpacing) is not var (runs, width, ascent, descent, size))
        {
            return;
        }

        var scaleX = !double.IsNaN(c.C) && c.C > 0 && width > c.C ? c.C / width : 1.0;
        var x = c.A + (Anchor(s.Align, s.Direction, width * scaleX));
        var y = c.B + BaselineShift(s.Baseline, size, ascent, descent);
        var figures = new List<Figure>();
        var pen = 0.0;
        foreach (var g in runs)
        {
            var k = (float)(size / g.Face.UnitsPerEm);
            if (g.Glyph != 0)
            {
                var outline = g.Face.GetOutline(g.Glyph);
                if (!outline.IsEmpty)
                {
                    var local = Matrix3x2.CreateScale(k * (float)scaleX, -k) * Matrix3x2.CreateTranslation((float)(x + (pen * scaleX)), (float)y) * s.Matrix;
                    outline.Write(new Outline(figures, local));
                }
            }

            pen += g.Advance;
        }

        if (fill)
        {
            FillShape(figures, false, s.Fill);
        }
        else
        {
            StrokeFigures(figures, s.Stroke);
        }
    }
}
