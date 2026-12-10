using System.Globalization;
using System.Numerics;
using System.Text;
using OneFont;
using OneUI.Canvas;

namespace OneApp.Rendering;

// Text on a canvas: the font shorthand is read, each code point takes its glyph from the first face of the family list that has one, glyphs are
// placed by their advances, and their outlines are filled or stroked like any other path.
internal sealed partial class CanvasSurface
{
    internal readonly record struct ParsedFont(string Family, int Weight, bool Italic, double Size)
    {
        /// <summary>A <c>font-stretch</c> keyword in the shorthand.</summary>
        public CanvasFontStretch Stretch { get; init; }

        /// <summary>Whether the shorthand has the <c>small-caps</c> variant.</summary>
        public bool SmallCaps { get; init; }
    }

    /// <summary>The text state a layout depends on besides the string.</summary>
    internal readonly record struct TextState(
        string Font,
        double LetterSpacing,
        double WordSpacing,
        CanvasFontKerning Kerning,
        CanvasTextRendering Rendering,
        CanvasFontStretch Stretch,
        CanvasFontVariantCaps Caps,
        string Lang,
        CanvasDirection Direction);

    /// <summary>Reads a CSS <c>font</c> shorthand (style, variant, weight, stretch, size, family); a value that does not parse gives the default font.</summary>
    internal static ParsedFont ParseFont(string css)
    {
        var weight = 400;
        var italic = false;
        var size = 10.0;
        var family = "sans-serif";
        var stretch = CanvasFontStretch.Normal;
        var smallCaps = false;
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
                case "small-caps": smallCaps = true; break;
                case "bold": weight = 700; break;
                case "bolder": weight = 700; break;
                case "lighter": weight = 300; break;
                case "ultra-condensed": stretch = CanvasFontStretch.UltraCondensed; break;
                case "extra-condensed": stretch = CanvasFontStretch.ExtraCondensed; break;
                case "condensed": stretch = CanvasFontStretch.Condensed; break;
                case "semi-condensed": stretch = CanvasFontStretch.SemiCondensed; break;
                case "semi-expanded": stretch = CanvasFontStretch.SemiExpanded; break;
                case "expanded": stretch = CanvasFontStretch.Expanded; break;
                case "extra-expanded": stretch = CanvasFontStretch.ExtraExpanded; break;
                case "ultra-expanded": stretch = CanvasFontStretch.UltraExpanded; break;
                default:
                    if (int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var w) && w is >= 1 and <= 1000)
                    {
                        weight = w;
                    }

                    break;
            }
        }

        return new ParsedFont(family, weight, italic, size) { Stretch = stretch, SmallCaps = smallCaps };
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

    /// <summary>One positioned glyph of a laid-out string: pen advance and offsets in pixels, the size it is drawn at.</summary>
    private sealed class Glyphs
    {
        public FontFace Face = null!;
        public int Glyph;
        public double Advance;
        public double XOffset;
        public double YOffset;
        public double Size;
    }

    private readonly Dictionary<(FontFace Face, int Percent), FontFace> _stretched = [];
    private readonly Dictionary<(FontFace Face, string Tag), bool> _hasFeature = [];
    private readonly ShapedRun _shaped = new();

    // Width in percent of normal for each font-stretch keyword (CSS Fonts 4).
    private static double StretchPercent(CanvasFontStretch s) => s switch
    {
        CanvasFontStretch.UltraCondensed => 50,
        CanvasFontStretch.ExtraCondensed => 62.5,
        CanvasFontStretch.Condensed => 75,
        CanvasFontStretch.SemiCondensed => 87.5,
        CanvasFontStretch.SemiExpanded => 112.5,
        CanvasFontStretch.Expanded => 125,
        CanvasFontStretch.ExtraExpanded => 150,
        CanvasFontStretch.UltraExpanded => 200,
        _ => 100,
    };

    // A variable face with a width axis is set to the stretch; any other face has only the width it has.
    private FontFace Stretched(FontFace face, CanvasFontStretch stretch)
    {
        if (stretch == CanvasFontStretch.Normal || !face.IsVariable)
        {
            return face;
        }

        var percent = StretchPercent(stretch);
        var key = (face, (int)(percent * 10));
        if (_stretched.TryGetValue(key, out var done))
        {
            return done;
        }

        var result = face;
        foreach (var axis in face.Axes)
        {
            if (axis.Tag == "wdth")
            {
                result = face.WithVariations(new FontVariation("wdth", (float)Math.Clamp(percent, axis.Minimum, axis.Maximum)));
                break;
            }
        }

        return _stretched[key] = result;
    }

    // Whether turning a feature on changes how the lower-case letters shape: the way to tell if the font has small capitals without reading its tables.
    private bool HasCapsFeature(FontFace face, string tag)
    {
        if (_hasFeature.TryGetValue((face, tag), out var known))
        {
            return known;
        }

        const string Probe = "abcdefghijklmnopqrstuvwxyz";
        var plain = ShapeIds(Probe, face, new ShapingOptions());
        var options = new ShapingOptions();
        options.Features.Add(FontFeature.On(tag));
        return _hasFeature[(face, tag)] = !plain.AsSpan().SequenceEqual(ShapeIds(Probe, face, options));
    }

    private static int[] ShapeIds(string text, FontFace face, ShapingOptions options)
    {
        try
        {
            var ids = new List<int>();
            foreach (var cluster in TextShaping.ShapeRun(text, face, false, options))
            {
                foreach (var g in cluster.Glyphs)
                {
                    ids.Add(g.GlyphId);
                }
            }

            return [.. ids];
        }
        catch (FontFormatException)
        {
            return [];
        }
    }

    private static string? CapsFeature(CanvasFontVariantCaps caps) => caps switch
    {
        CanvasFontVariantCaps.SmallCaps => "smcp",
        CanvasFontVariantCaps.AllSmallCaps => "smcp",
        CanvasFontVariantCaps.PetiteCaps => "pcap",
        CanvasFontVariantCaps.AllPetiteCaps => "pcap",
        CanvasFontVariantCaps.Unicase => "unic",
        CanvasFontVariantCaps.TitlingCaps => "titl",
        _ => null,
    };

    private static string? CapsCapitalFeature(CanvasFontVariantCaps caps) => caps switch
    {
        CanvasFontVariantCaps.AllSmallCaps => "c2sc",
        CanvasFontVariantCaps.AllPetiteCaps => "c2pc",
        _ => null,
    };

    private readonly record struct Piece(string Text, FontFace Face, double Scale, bool UseCaps, int Level);

    // The pieces of a string for one font stack: a run of text per face that has its code points, and, for small capitals the font lacks, the
    // letters drawn as capitals at 70% of the size (the usual substitute).
    private List<Piece> Pieces(string text, FontFace[] faces, CanvasFontVariantCaps caps, byte[]? levels)
    {
        var pieces = new List<Piece>();
        var current = new StringBuilder();
        FontFace? face = null;
        var scale = 1.0;
        var level = 0;

        void Flush()
        {
            if (current.Length > 0 && face is not null)
            {
                pieces.Add(new Piece(current.ToString(), face, scale, true, level));
                current.Clear();
            }
        }

        var at = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var runeLevel = levels is null ? 0 : levels[at];
            at += rune.Utf16SequenceLength;
            var cp = rune.Value;
            var chosen = faces[0];
            foreach (var f in faces)
            {
                if (f.GetGlyphIndex(cp) != 0)
                {
                    chosen = f;
                    break;
                }
            }

            var piece = rune.ToString();
            var pieceScale = 1.0;
            if (caps is CanvasFontVariantCaps.SmallCaps or CanvasFontVariantCaps.AllSmallCaps)
            {
                var feature = "smcp";
                var needsFeature = Rune.IsLower(rune) || (caps == CanvasFontVariantCaps.AllSmallCaps && Rune.IsUpper(rune));
                if (needsFeature && !HasCapsFeature(chosen, feature))
                {
                    piece = Rune.ToUpperInvariant(rune).ToString();
                    pieceScale = 0.7;
                }
            }

            if (chosen != face || pieceScale != scale || runeLevel != level)
            {
                Flush();
                face = chosen;
                scale = pieceScale;
                level = runeLevel;
            }

            current.Append(piece);
        }

        Flush();
        return pieces;
    }

    private (List<Glyphs> Runs, double Width, double Ascent, double Descent, double Size)? Layout(string text, TextState st)
    {
        if (_env.Fonts is not { } library)
        {
            return null;
        }

        var font = ParseFont(st.Font);
        FontStack stack;
        try
        {
            stack = library.Resolve(font.Family, font.Weight, font.Italic);
        }
        catch (FontNotFoundException)
        {
            return null;
        }

        // fontStretch, when set, wins over a keyword in the shorthand; so does fontVariantCaps over small-caps.
        var stretch = st.Stretch != CanvasFontStretch.Normal ? st.Stretch : font.Stretch;
        var caps = st.Caps != CanvasFontVariantCaps.Normal ? st.Caps : font.SmallCaps ? CanvasFontVariantCaps.SmallCaps : CanvasFontVariantCaps.Normal;
        var faces = new FontFace[stack.Faces.Length];
        for (var i = 0; i < faces.Length; i++)
        {
            faces[i] = Stretched(stack.Faces[i], stretch);
        }

        // Canvas text has its white space collapsed to spaces (HTML Standard §4.12.5.1.12).
        text = text.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ').Replace('\f', ' ');
        var language = st.Lang == "inherit" ? _env.LanguageOf(Node) : st.Lang;

        // The paragraph's direction is the context's (direction), or the canvas element's when it says inherit (UAX #9: levels from the paragraph
        // level; text with no right-to-left letters in a left-to-right paragraph needs no reordering).
        var rtlBase = st.Direction == CanvasDirection.Rtl || (st.Direction == CanvasDirection.Inherit && _env.IsRightToLeft(Node));
        byte[]? levels = null;
        if (text.Length > 0 && (rtlBase || NeedsBidi(text)))
        {
            levels = TextShaping.GetBidiLevels(text, rtlBase ? TextDirection.RightToLeft : TextDirection.LeftToRight, out _);
        }

        var pieces = Pieces(text, faces, caps, levels);
        var shaped = new List<List<Glyphs>>(pieces.Count);
        var runs = new List<Glyphs>();
        var width = 0.0;
        foreach (var piece in pieces)
        {
            var glyphsOfPiece = new List<Glyphs>();
            shaped.Add(glyphsOfPiece);
            var rtl = (piece.Level & 1) == 1;
            var options = new ShapingOptions { Language = string.IsNullOrEmpty(language) ? null : language };
            // optimizeSpeed turns kerning and ligatures off, and so does any letter spacing (CSS Text 3 §8.1).
            if (st.Kerning == CanvasFontKerning.None || st.Rendering == CanvasTextRendering.OptimizeSpeed)
            {
                options.Kerning = KerningMode.None;
            }

            if (st.Rendering == CanvasTextRendering.OptimizeSpeed || st.LetterSpacing != 0)
            {
                options.Features.Add(FontFeature.Off("liga"));
                options.Features.Add(FontFeature.Off("clig"));
            }

            if (piece.UseCaps && CapsFeature(caps) is { } feature && piece.Scale == 1.0)
            {
                options.Features.Add(FontFeature.On(feature));
                if (CapsCapitalFeature(caps) is { } capital)
                {
                    options.Features.Add(FontFeature.On(capital));
                }
            }

            try
            {
                TextShaping.ShapeRun(piece.Text, piece.Face, _shaped, rtl, options);
            }
            catch (Exception e) when (e is FontFormatException or ArgumentException)
            {
                continue;
            }

            var size = font.Size * piece.Scale;
            var k = size / piece.Face.UnitsPerEm;
            var clusters = _shaped.Clusters;
            for (var c = 0; c < clusters.Length; c++)
            {
                // Clusters come in logical order; the pen of a right-to-left run moves the other way.
                var cluster = clusters[rtl ? clusters.Length - 1 - c : c];
                var glyphs = _shaped.GlyphsOf(cluster);
                var spacing = st.LetterSpacing + (piece.Text[cluster.Start] == ' ' ? st.WordSpacing : 0);
                for (var i = 0; i < glyphs.Length; i++)
                {
                    var g = glyphs[i];
                    var advance = g.XAdvance * k + (i == glyphs.Length - 1 ? spacing : 0);
                    glyphsOfPiece.Add(new Glyphs { Face = piece.Face, Glyph = cluster.HasMissingGlyph ? 0 : g.GlyphId, Advance = advance, XOffset = g.XOffset * k, YOffset = g.YOffset * k, Size = size });
                    width += advance;
                }
            }
        }

        // The pieces go left to right in the order UAX #9 rule L2 gives their levels.
        if (levels is null)
        {
            foreach (var g in shaped)
            {
                runs.AddRange(g);
            }
        }
        else
        {
            var order = TextShaping.GetVisualOrder([.. pieces.Select(static p => (byte)p.Level)]);
            foreach (var index in order)
            {
                runs.AddRange(shaped[index]);
            }
        }

        return (runs, width, stack.Ascent * font.Size, stack.Descent * font.Size, font.Size);
    }

    // Whether any letter of the text is not left to right, so the order may differ from the order written.
    private static bool NeedsBidi(string text)
    {
        foreach (var ch in text)
        {
            if (ch >= '\u0590')
            {
                return true;
            }
        }

        return false;
    }

    private static TextState StateOf(CanvasTextStyle style) => new(
        style.Font,
        Length(style.LetterSpacing),
        Length(style.WordSpacing),
        style.FontKerning,
        style.TextRendering,
        style.FontStretch,
        style.FontVariantCaps,
        style.Lang,
        style.Direction);

    /// <summary>Measures text (HTML Standard §4.12.5.1.12).</summary>
    public TextMetrics? Measure(string text, CanvasTextStyle style)
    {
        if (Layout(text, StateOf(style)) is not var (runs, width, ascent, descent, size))
        {
            return null;
        }

        var left = Anchor(style.TextAlign, IsRtl(style.Direction), width);
        double top = 0, bottom = 0;
        foreach (var g in runs)
        {
            var box = g.Face.GetGlyphBounds(g.Glyph);
            var k = g.Size / g.Face.UnitsPerEm;
            top = Math.Max(top, (box.MaxY * k) + g.YOffset);
            bottom = Math.Max(bottom, (-box.MinY * k) - g.YOffset);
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
    private bool IsRtl(CanvasDirection direction) =>
        direction == CanvasDirection.Rtl || (direction == CanvasDirection.Inherit && _env.IsRightToLeft(Node));

    private static double Anchor(CanvasTextAlign align, bool rtl, double width)
    {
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

        if (Layout(text, TextOf(s)) is not var (runs, width, ascent, descent, size))
        {
            return;
        }

        var scaleX = !double.IsNaN(c.C) && c.C > 0 && width > c.C ? c.C / width : 1.0;
        var x = c.A + (Anchor(s.Align, IsRtl(s.Direction), width * scaleX));
        var y = c.B + BaselineShift(s.Baseline, size, ascent, descent);
        var figures = new List<Figure>();
        var pen = 0.0;
        foreach (var g in runs)
        {
            var k = (float)(g.Size / g.Face.UnitsPerEm);
            if (g.Glyph != 0)
            {
                var outline = g.Face.GetOutline(g.Glyph);
                if (!outline.IsEmpty)
                {
                    var local = Matrix3x2.CreateScale(k * (float)scaleX, -k) * Matrix3x2.CreateTranslation((float)(x + ((pen + g.XOffset) * scaleX)), (float)(y - g.YOffset)) * s.Matrix;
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
