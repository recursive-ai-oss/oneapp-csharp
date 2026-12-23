using System.Globalization;
using System.Numerics;
using System.Text;
using OneFont;
using OneRender.Image;
using OneRender.Painting;
using OneRender.Style;
using OneRender.Text;
using OneUI.Canvas;

namespace OneApp.Rendering;

// Text on a canvas: the font shorthand is read and resolved through the page's font catalog (installed, @font-face and generic families, with per-character fallback), glyphs are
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
    // Whether a value of the font attribute parses: one that does not is ignored and the font stays (HTML Standard, font). A font needs a
    // size, or names one of the system fonts.
    internal static bool IsFont(string css)
    {
        foreach (var token in css.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var slash = token.IndexOf('/', StringComparison.Ordinal);
            var size = slash > 0 ? token[..slash] : token;
            if (TryFontSize(size, out _) || size is "xx-small" or "x-small" or "small" or "medium" or "large" or "x-large" or "xx-large" or "xxx-large" or "smaller" or "larger"
                || size.Contains('(', StringComparison.Ordinal))
            {
                return true;
            }
        }

        return css.Trim() is "caption" or "icon" or "menu" or "message-box" or "small-caption" or "status-bar";
    }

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
                case "lighter": weight = 100; break;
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

        /// <summary>Horizontal shear of a synthesized oblique (the tangent of the slant), 0 for a real italic or upright face.</summary>
        public double Slant;
    }

    private readonly Dictionary<(FontFace Face, string Tag), bool> _hasFeature = [];
    private readonly ShapedText _run = new();
    private readonly Dictionary<FontFace, int> _pictureFaces = [];
    private readonly Dictionary<(FontFace Face, int Glyph, int Ppem, Vector4 Ink), ColorGlyphPicture?> _pictures = [];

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

    private readonly record struct Piece(string Text, double Scale, bool UseCaps, int Level);

    // The pieces of a string for one font: a run of text per embedding level and size, and, for small capitals the font lacks, the letters drawn as
    // capitals at 70% of the size (the usual substitute). Which face draws a character is the shaper's choice, per cluster.
    private List<Piece> Pieces(string text, FontFace? primary, CanvasFontVariantCaps caps, byte[]? levels)
    {
        var pieces = new List<Piece>();
        var current = new StringBuilder();
        var scale = 1.0;
        var level = 0;

        void Flush()
        {
            if (current.Length > 0)
            {
                pieces.Add(new Piece(current.ToString(), scale, true, level));
                current.Clear();
            }
        }

        var at = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var runeLevel = levels is null ? 0 : levels[at];
            at += rune.Utf16SequenceLength;
            var piece = rune.ToString();
            var pieceScale = 1.0;
            if (caps is CanvasFontVariantCaps.SmallCaps or CanvasFontVariantCaps.AllSmallCaps && primary is not null)
            {
                var needsFeature = Rune.IsLower(rune) || (caps == CanvasFontVariantCaps.AllSmallCaps && Rune.IsUpper(rune));
                if (needsFeature && !HasCapsFeature(primary, "smcp"))
                {
                    piece = Rune.ToUpperInvariant(rune).ToString();
                    pieceScale = 0.7;
                }
            }

            if (pieceScale != scale || runeLevel != level)
            {
                Flush();
                scale = pieceScale;
                level = runeLevel;
            }

            current.Append(piece);
        }

        Flush();
        return pieces;
    }

    // font-family of the shorthand as the engine's family names: quoted names as written, bare words as names or generic keywords, comma separated.
    // A list with no generic family ends in the default serif (CSS Fonts 4 §5.1), as the page's own text does.
    internal static FontFamilyName[] ParseFamilies(string family)
    {
        var names = new List<FontFamilyName>();
        var hasGeneric = false;
        var i = 0;
        while (i < family.Length && names.Count < FontRequest.MaxFamilies)
        {
            while (i < family.Length && (family[i] == ',' || char.IsWhiteSpace(family[i])))
            {
                i++;
            }

            if (i >= family.Length)
            {
                break;
            }

            if (family[i] is '"' or '\'')
            {
                var quote = family[i++];
                var start = i;
                while (i < family.Length && family[i] != quote)
                {
                    i++;
                }

                var quoted = family[start..i].Trim();
                i = Math.Min(family.Length, i + 1);
                if (quoted.Length > 0)
                {
                    names.Add(new FontFamilyName(quoted));
                }
            }
            else
            {
                var start = i;
                while (i < family.Length && family[i] != ',')
                {
                    i++;
                }

                var bare = string.Join(' ', family[start..i].Split(' ', StringSplitOptions.RemoveEmptyEntries));
                if (bare.Length == 0)
                {
                    continue;
                }

                var generic = FontFamilyName.GenericFromKeyword(bare);
                if (generic != GenericFamily.None)
                {
                    hasGeneric = true;
                    names.Add(FontFamilyName.OfGeneric(generic));
                }
                else
                {
                    names.Add(new FontFamilyName(bare));
                }
            }
        }

        if (!hasGeneric)
        {
            names.Add(FontFamilyName.OfGeneric(names.Count == 0 ? GenericFamily.SansSerif : GenericFamily.Serif));
        }

        return [.. names];
    }

    private static FontRequest RequestFor(ParsedFont font, TextState st, FontFamilyName[] families, double size, CanvasFontStretch stretch, CanvasFontVariantCaps caps, bool useCaps, string? language)
    {
        var features = new List<FontFeature>();
        // optimizeSpeed turns kerning and ligatures off, and so does any letter spacing (CSS Text 3 §8.1).
        if (st.Rendering == CanvasTextRendering.OptimizeSpeed || st.LetterSpacing != 0)
        {
            features.Add(FontFeature.Off("liga"));
            features.Add(FontFeature.Off("clig"));
        }

        if (useCaps && CapsFeature(caps) is { } feature)
        {
            features.Add(FontFeature.On(feature));
            if (CapsCapitalFeature(caps) is { } capital)
            {
                features.Add(FontFeature.On(capital));
            }
        }

        var kerning = st.Kerning == CanvasFontKerning.None || st.Rendering == CanvasTextRendering.OptimizeSpeed ? KerningMode.None : KerningMode.Normal;
        return new FontRequest(
            families,
            (float)Math.Clamp(size, 0.001, 1_000_000),
            font.Weight,
            font.Italic ? FontStyleKind.Italic : FontStyleKind.Normal,
            14,
            (float)StretchPercent(stretch),
            FontSynthesis.All,
            new FontFeatureSettings(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(features), kerning),
            language);
    }

    private (List<Glyphs> Runs, double Width, double Ascent, double Descent, double Size)? Layout(string text, TextState st)
    {
        if (_env.TextFonts is not { } provider)
        {
            return null;
        }

        // The font resolves as it does for the page's CSS (HTML Standard §4.12.5.1.4): the same catalog, so installed fonts, @font-face fonts and
        // the generic families are found, and a character the listed families lack comes from the first font that has it.
        var font = ParseFont(st.Font);
        var families = ParseFamilies(font.Family);

        // fontStretch, when set, wins over a keyword in the shorthand; so does fontVariantCaps over small-caps.
        var stretch = st.Stretch != CanvasFontStretch.Normal ? st.Stretch : font.Stretch;
        var caps = st.Caps != CanvasFontVariantCaps.Normal ? st.Caps : font.SmallCaps ? CanvasFontVariantCaps.SmallCaps : CanvasFontVariantCaps.Normal;

        // Canvas text has its white space collapsed to spaces (HTML Standard §4.12.5.1.12).
        text = text.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ').Replace('\f', ' ');
        var language = st.Lang == "inherit" ? _env.LanguageOf(Node) : st.Lang;
        if (string.IsNullOrEmpty(language))
        {
            language = null;
        }

        var baseRequest = RequestFor(font, st, families, font.Size, stretch, caps, false, language);
        ResolvedFontList list;
        try
        {
            list = provider.Catalog.Resolve(baseRequest);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or FontFormatException)
        {
            return null;
        }

        if (list.PrimaryFace is not { } primaryFace)
        {
            return null;
        }

        var metrics = list.GetMetrics(baseRequest.Size);

        // The paragraph's direction is the context's (direction), or the canvas element's when it says inherit (UAX #9: levels from the paragraph
        // level; text with no right-to-left letters in a left-to-right paragraph needs no reordering).
        var rtlBase = st.Direction == CanvasDirection.Rtl || (st.Direction == CanvasDirection.Inherit && _env.IsRightToLeft(Node));
        byte[]? levels = null;
        if (text.Length > 0 && (rtlBase || NeedsBidi(text)))
        {
            levels = TextShaping.GetBidiLevels(text, rtlBase ? TextDirection.RightToLeft : TextDirection.LeftToRight, out _);
        }

        var pieces = Pieces(text, primaryFace.At(baseRequest.Size).Face, caps, levels);
        var shaped = new List<List<Glyphs>>(pieces.Count);
        var runs = new List<Glyphs>();
        var width = 0.0;
        foreach (var piece in pieces)
        {
            var glyphsOfPiece = new List<Glyphs>();
            shaped.Add(glyphsOfPiece);
            var rtl = (piece.Level & 1) == 1;
            var request = piece.Scale == 1.0 && !(CapsFeature(caps) is null)
                ? RequestFor(font, st, families, font.Size, stretch, caps, true, language)
                : RequestFor(font, st, families, font.Size * piece.Scale, stretch, caps, false, language);
            try
            {
                provider.Shaper.ShapeInto(_run, piece.Text, request, rtl);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or FontFormatException)
            {
                continue;
            }

            var clusters = _run.Clusters;
            foreach (var segment in _run.Segments)
            {
                var size = request.Size * segment.SizeScale;
                var resolved = segment.Face.At((float)size);
                var face = resolved.Face;
                var slant = resolved.SyntheticItalic ? Math.Tan(resolved.SyntheticSlant * Math.PI / 180) : 0;
                for (var c = segment.ClusterStart; c < segment.ClusterStart + segment.ClusterCount; c++)
                {
                    var cluster = clusters[c];
                    var spacing = st.LetterSpacing + (piece.Text[cluster.TextStart] == ' ' ? st.WordSpacing : 0);
                    var last = cluster.GlyphStart + cluster.GlyphCount - 1;
                    for (var i = cluster.GlyphStart; i <= last; i++)
                    {
                        var advance = _run.Advances[i] + (i == last ? spacing : 0);
                        glyphsOfPiece.Add(new Glyphs { Face = face, Glyph = _run.GlyphIds[i], Advance = advance, XOffset = _run.Offsets[i], YOffset = -_run.Y[i], Size = size, Slant = slant });
                        width += advance;
                    }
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

        return (runs, width, metrics.Ascent, metrics.Descent, font.Size);
    }

    // The picture of a colour glyph (bitmap strikes, SVG documents, COLR layers or paint graphs, as the engine draws page text) at a pixel size; null when
    // the face keeps plain outlines or the glyph has no colour form. Measuring passes no fill and asks only for pictures stored as pictures, since the ink
    // of a COLR glyph is its outline's. Layers that use the text colour take the fill when it is a plain colour, else black.
    private ColorGlyphPicture? PictureOf(FontFace face, int glyph, double ppem, CanvasPaint? fill)
    {
        if (!_pictureFaces.TryGetValue(face, out var kind))
        {
            _pictureFaces[face] = kind = ColorBitmapGlyphs.HasBitmaps(face) || SvgGlyphs.HasDocuments(face) ? 1 : face.GetTable("COLR").Length > 0 ? 2 : 0;
        }

        if (kind == 0 || (kind == 2 && fill is null) || glyph == 0)
        {
            return null;
        }

        var size = (int)Math.Clamp(Math.Ceiling(double.IsFinite(ppem) ? ppem : 1), 1, 512);
        var ink = fill is { Gradient: null, Pattern: null } && CanvasPaintSource.TryColor(fill.Color, out var c) ? c : new Vector4(0, 0, 0, 1);
        var key = (face, glyph, size, ink);
        if (_pictures.TryGetValue(key, out var known))
        {
            return known;
        }

        if (_pictures.Count >= 512)
        {
            _pictures.Clear();
        }

        ColorGlyphPicture? picture = null;
        try
        {
            var straight = ink.W > 0 ? new Vector4(ink.X / ink.W, ink.Y / ink.W, ink.Z / ink.W, ink.W) : default;
            picture = ColorGlyphBitmaps.TryRasterize(face, glyph, size, new PaintColor(straight.X, straight.Y, straight.Z, straight.W));
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or FormatException or OverflowException)
        {
            // A damaged table leaves the glyph to its outline.
        }

        return _pictures[key] = picture;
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
        // The context reports what was assigned; a font that does not parse draws and measures as the one before it.
        if (Layout(text, StateOf(IsFont(style.Font) ? style : style with { Font = _s.Font })) is not var (runs, width, ascent, descent, size))
        {
            return null;
        }

        var left = Anchor(style.TextAlign, IsRtl(style.Direction), width);
        double top = 0, bottom = 0;
        foreach (var g in runs)
        {
            if (PictureOf(g.Face, g.Glyph, g.Size, null) is { } picture)
            {
                top = Math.Max(top, (picture.TopEm * g.Size) + g.YOffset);
                bottom = Math.Max(bottom, ((picture.HeightEm - picture.TopEm) * g.Size) - g.YOffset);
                continue;
            }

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

        // A colour glyph is drawn on its own, so an operator that clears around what is drawn would take away the rest of the text.
        if (!_layering && ClearsOutsideShape(s.Op))
        {
            CompositeAsLayer(c, fill);
            return;
        }

        var scaleX = !double.IsNaN(c.C) && c.C > 0 && width > c.C ? c.C / width : 1.0;
        var x = c.A + (Anchor(s.Align, IsRtl(s.Direction), width * scaleX));
        var y = c.B + BaselineShift(s.Baseline, size, ascent, descent);
        var figures = new List<Figure>();
        var pen = 0.0;
        var scale = Math.Sqrt(Math.Abs((s.Matrix.M11 * s.Matrix.M22) - (s.Matrix.M12 * s.Matrix.M21)));
        foreach (var g in runs)
        {
            var k = (float)(g.Size / g.Face.UnitsPerEm);
            var left = x + ((pen + g.XOffset) * scaleX);
            if (g.Glyph != 0)
            {
                // A colour picture glyph (emoji) is drawn as its picture, with its own colours; only fillText shows it.
                if (fill && PictureOf(g.Face, g.Glyph, g.Size * scale, s.Fill) is { } picture)
                {
                    DrawPicture(picture, left + (picture.LeftEm * g.Size * scaleX), y - g.YOffset - (picture.TopEm * g.Size), picture.WidthEm * g.Size * scaleX, picture.HeightEm * g.Size);
                    pen += g.Advance;
                    continue;
                }

                var outline = g.Face.GetOutline(g.Glyph);
                if (!outline.IsEmpty)
                {
                    // A synthesized oblique leans the glyph about its baseline.
                    var shear = new Matrix3x2(1, 0, (float)-g.Slant, 1, 0, 0);
                    var local = Matrix3x2.CreateScale(k * (float)scaleX, -k) * shear * Matrix3x2.CreateTranslation((float)left, (float)(y - g.YOffset)) * s.Matrix;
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

    // Draws the whole text on an empty bitmap, then composites that once with the state's operator, alpha, shadow, filter and clip.
    private void CompositeAsLayer(in CanvasCommand c, bool fill)
    {
        var bitmap = _px;
        var state = _s;
        var layer = new byte[bitmap.Length];
        try
        {
            _px = layer;
            _s = state.Copy();
            _s.Op = CanvasCompositeOperation.SourceOver;
            _s.Alpha = 1;
            _s.Clip = null;
            _s.ShadowColor = default;
            _s.Filter = null;
            _layering = true;
            DrawText(c, fill);
        }
        finally
        {
            _px = bitmap;
            _s = state;
            _layering = false;
        }

        var mask = new byte[Width * Height];
        for (var i = 0; i < mask.Length; i++)
        {
            mask[i] = layer[(i * 4) + 3] > 0 ? (byte)255 : (byte)0;
        }

        Composite(new CanvasRaster.Coverage(0, 0, Width, Height, mask), new LayerPaint(layer, Width));
    }

    private sealed class LayerPaint(byte[] pixels, int width) : CanvasPaintSource
    {
        public override Vector4 At(float x, float y)
        {
            var i = (((int)y * width) + (int)x) * 4;
            return new Vector4(pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) / 255f;
        }
    }

    private void DrawPicture(ColorGlyphPicture picture, double dx, double dy, double dw, double dh)
    {
        var image = new PixelImage(picture.Image.Width, picture.Image.Height, picture.Image.Pixels);
        var paint = new ImagePaint(image, _s.Matrix, 0, 0, image.Width, image.Height, (float)dx, (float)dy, (float)dw, (float)dh, true);
        Composite(CanvasRaster.Fill([RectFigure((float)dx, (float)dy, (float)dw, (float)dh).Points], false, Width, Height), paint);
    }
}
