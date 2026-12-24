using System.Numerics;
using System.Runtime.CompilerServices;
using OneUI.Canvas;
using OneFont;

namespace OneApp.Rendering;

/// <summary>What a surface needs from the app around it.</summary>
internal interface ICanvasEnvironment
{
    /// <summary>The pixels of an image a canvas names (another canvas, an <c>img</c> element, an address, or image data); null when it cannot be had.</summary>
    PixelImage? Resolve(CanvasImageSource source);

    /// <summary>The page's font provider: canvas text resolves fonts, fallback and shaping through it, as the document's own text does.</summary>
    OneRender.Text.TextFontProvider? TextFonts { get; }

    /// <summary>Whether the element with this node id has keyboard focus now.</summary>
    bool IsFocused(int node);

    /// <summary>Whether the element with this node id is laid out right to left (its own <c>dir</c> or an ancestor's).</summary>
    bool IsRightToLeft(int node);

    /// <summary>The language of the element with this node id (its own <c>lang</c> or an ancestor's), or null.</summary>
    string? LanguageOf(int node);
}

/// <summary>
/// One canvas's bitmap and drawing state. It replays <see cref="CanvasCommand"/>s onto premultiplied RGBA pixels: paths filled and stroked with anti-aliasing,
/// gradients and patterns, images, text from the page's fonts, shadows, clipping, and the compositing operations of the HTML Standard §4.12.5.1.13.
/// Text is shaped with the font's own kerning, ligatures and features and reordered per UAX #9. Not supported, and ignored: <c>url()</c> filters.
/// </summary>
internal sealed partial class CanvasSurface
{
    private const int MaxPixels = 1 << 26;

    private sealed class State
    {
        public Matrix3x2 Matrix = Matrix3x2.Identity;
        public CanvasPaint Fill = CanvasPaint.FromColor("#000000");
        public CanvasPaint Stroke = CanvasPaint.FromColor("#000000");
        public float Alpha = 1;
        public CanvasCompositeOperation Op;
        public double LineWidth = 1;
        public CanvasLineCap Cap;
        public CanvasLineJoin Join;
        public double Miter = 10;
        public double[] Dash = [];
        public double DashOffset;
        public double ShadowBlur;
        public Vector4 ShadowColor;
        public double ShadowX;
        public double ShadowY;
        public string Font = "10px sans-serif";
        public CanvasFontKerning Kerning;
        public CanvasTextRendering Rendering;
        public CanvasFontStretch Stretch;
        public CanvasFontVariantCaps Caps;
        public string Lang = "inherit";
        public CanvasFilter? Filter;
        public CanvasTextAlign Align;
        public CanvasTextBaseline Baseline = CanvasTextBaseline.Alphabetic;
        public CanvasDirection Direction;
        public double LetterSpacing;
        public double WordSpacing;
        public bool Smooth = true;
        public byte[]? Clip;

        public State Copy() => (State)MemberwiseClone();
    }

    private readonly ICanvasEnvironment _env;
    private State _s = new();
    private readonly Stack<State> _stack = new();
    private readonly FlatPath _path = new();
    private byte[] _px = [];
    private bool _layering;

    public CanvasSurface(ICanvasEnvironment env, int node, int width, int height, bool opaque = false)
    {
        _env = env;
        Node = node;
        Opaque = opaque;
        Resize(width, height);
    }

    /// <summary>The canvas element's node id.</summary>
    public int Node { get; }

    /// <summary>Whether the bitmap has no alpha channel (<c>getContext("2d", { alpha: false })</c>): it starts opaque black and stays opaque.</summary>
    public bool Opaque { get; }

    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>Incremented by every change of the pixels.</summary>
    public int Version { get; private set; }

    private void Resize(int width, int height)
    {
        Width = Math.Max(0, width);
        Height = Math.Max(0, height);
        _px = (long)Width * Height > MaxPixels || Width == 0 || Height == 0 ? [] : new byte[Width * Height * 4];
        if (_px.Length == 0)
        {
            Width = Height = 0;
        }

        ResetState();
        ClearToBackground();
        Version++;
    }

    // A transparent bitmap, or opaque black when the context has no alpha.
    private void ClearToBackground()
    {
        Array.Clear(_px);
        if (Opaque)
        {
            for (var i = 3; i < _px.Length; i += 4)
            {
                _px[i] = 255;
            }
        }
    }

    private void ResetState()
    {
        _s = new State();
        _stack.Clear();
        _path.Clear();
    }

    /// <summary>Runs a frame: a reset when asked (a new bitmap), then the commands.</summary>
    public void Replay(CanvasFrame frame)
    {
        if (frame.Reset)
        {
            Resize(frame.Width, frame.Height);
        }

        foreach (var c in frame.Commands)
        {
            Run(c);
        }

        Version++;
    }

    /// <summary>The pixels as straight-alpha RGBA.</summary>
    public byte[] ToStraight(int x, int y, int w, int h)
    {
        var o = new byte[checked(w * h * 4)];
        for (var j = 0; j < h; j++)
        {
            for (var i = 0; i < w; i++)
            {
                var sx = x + i;
                var sy = y + j;
                if ((uint)sx >= (uint)Width || (uint)sy >= (uint)Height)
                {
                    continue;
                }

                var s = ((sy * Width) + sx) * 4;
                var d = ((j * w) + i) * 4;
                var a = _px[s + 3];
                if (a == 0)
                {
                    continue;
                }

                o[d] = (byte)Math.Min(255, ((_px[s] * 255) + (a / 2)) / a);
                o[d + 1] = (byte)Math.Min(255, ((_px[s + 1] * 255) + (a / 2)) / a);
                o[d + 2] = (byte)Math.Min(255, ((_px[s + 2] * 255) + (a / 2)) / a);
                o[d + 3] = a;
            }
        }

        return o;
    }

    private void Run(in CanvasCommand c)
    {
        var s = _s;
        switch (c.Op)
        {
            case CanvasOp.BeginPath: _path.Clear(); break;
            case CanvasOp.Save: _stack.Push(s.Copy()); break;
            case CanvasOp.Restore:
                if (_stack.Count > 0)
                {
                    _s = _stack.Pop();
                }

                break;
            case CanvasOp.Reset:
                ClearToBackground();
                ResetState();
                break;
            case CanvasOp.UpdateGradient when c.Arg is CanvasGradient g: Update(p => p.Gradient is { } old && old.Id == g.Id, CanvasPaint.FromGradient(g)); break;
            case CanvasOp.UpdatePattern when c.Arg is CanvasPattern pat: Update(p => p.Pattern is { } old && old.Id == pat.Id, CanvasPaint.FromPattern(pat)); break;
            case CanvasOp.DrawFocusIfNeeded: FocusRing(c); break;
            case CanvasOp.SetFilter: s.Filter = CanvasFilter.Parse(c.Text, ParseFont(s.Font).Size); break;
            case CanvasOp.SetFontKerning: s.Kerning = c.Text switch { "none" => CanvasFontKerning.None, "normal" => CanvasFontKerning.Normal, _ => CanvasFontKerning.Auto }; break;
            case CanvasOp.SetTextRendering: s.Rendering = c.Text switch { "optimizeSpeed" => CanvasTextRendering.OptimizeSpeed, "optimizeLegibility" => CanvasTextRendering.OptimizeLegibility, "geometricPrecision" => CanvasTextRendering.GeometricPrecision, _ => CanvasTextRendering.Auto }; break;
            case CanvasOp.SetFontStretch: s.Stretch = ParseStretch(c.Text); break;
            case CanvasOp.SetFontVariantCaps: s.Caps = ParseCaps(c.Text); break;
            case CanvasOp.SetLang: s.Lang = string.IsNullOrEmpty(c.Text) ? "inherit" : c.Text; break;
            case CanvasOp.Scale: s.Matrix = Matrix3x2.CreateScale((float)c.A, (float)c.B) * s.Matrix; break;
            case CanvasOp.Rotate: s.Matrix = Matrix3x2.CreateRotation((float)c.A) * s.Matrix; break;
            case CanvasOp.Translate: s.Matrix = Matrix3x2.CreateTranslation((float)c.A, (float)c.B) * s.Matrix; break;
            case CanvasOp.Transform: s.Matrix = Make(c) * s.Matrix; break;
            case CanvasOp.SetTransform: s.Matrix = Make(c); break;
            case CanvasOp.SetGlobalAlpha: s.Alpha = (float)c.A; break;
            case CanvasOp.SetGlobalCompositeOperation: s.Op = ParseOp(c.Text); break;
            case CanvasOp.SetFillStyle when c.Arg is CanvasPaint p: CopyPatternSource(p); s.Fill = p; break;
            case CanvasOp.SetStrokeStyle when c.Arg is CanvasPaint p: CopyPatternSource(p); s.Stroke = p; break;
            case CanvasOp.SetLineWidth: s.LineWidth = c.A; break;
            case CanvasOp.SetLineCap: s.Cap = c.Text switch { "round" => CanvasLineCap.Round, "square" => CanvasLineCap.Square, _ => CanvasLineCap.Butt }; break;
            case CanvasOp.SetLineJoin: s.Join = c.Text switch { "round" => CanvasLineJoin.Round, "bevel" => CanvasLineJoin.Bevel, _ => CanvasLineJoin.Miter }; break;
            case CanvasOp.SetMiterLimit: s.Miter = c.A; break;
            case CanvasOp.SetLineDash: s.Dash = c.Numbers ?? []; break;
            case CanvasOp.SetLineDashOffset: s.DashOffset = c.A; break;
            case CanvasOp.SetShadowBlur: s.ShadowBlur = c.A; break;
            case CanvasOp.SetShadowColor: s.ShadowColor = CanvasPaintSource.TryColor(c.Text, out var sc) ? sc : default; break;
            case CanvasOp.SetShadowOffsetX: s.ShadowX = c.A; break;
            case CanvasOp.SetShadowOffsetY: s.ShadowY = c.A; break;
            case CanvasOp.SetImageSmoothingEnabled: s.Smooth = c.A != 0; break;
            case CanvasOp.SetFont: s.Font = c.Text is { } font && IsFont(font) ? font : s.Font; break;
            case CanvasOp.SetTextAlign: s.Align = c.Text switch { "end" => CanvasTextAlign.End, "left" => CanvasTextAlign.Left, "right" => CanvasTextAlign.Right, "center" => CanvasTextAlign.Center, _ => CanvasTextAlign.Start }; break;
            case CanvasOp.SetTextBaseline: s.Baseline = c.Text switch { "top" => CanvasTextBaseline.Top, "hanging" => CanvasTextBaseline.Hanging, "middle" => CanvasTextBaseline.Middle, "ideographic" => CanvasTextBaseline.Ideographic, "bottom" => CanvasTextBaseline.Bottom, _ => CanvasTextBaseline.Alphabetic }; break;
            case CanvasOp.SetDirection: s.Direction = c.Text switch { "rtl" => CanvasDirection.Rtl, "ltr" => CanvasDirection.Ltr, _ => CanvasDirection.Inherit }; break;
            case CanvasOp.SetLetterSpacing: s.LetterSpacing = Length(c.Text); break;
            case CanvasOp.SetWordSpacing: s.WordSpacing = Length(c.Text); break;
            case CanvasOp.ClearRect: ClearRect(c.A, c.B, c.C, c.D); break;
            // A rectangle with no width or height paints nothing, also with an operator that would clear around it.
            case CanvasOp.FillRect when c.C != 0 && c.D != 0: FillShape(RectFigure(c.A, c.B, c.C, c.D), false, s.Fill); break;
            case CanvasOp.StrokeRect: StrokeFigures([RectFigure(c.A, c.B, c.C, c.D)], s.Stroke); break;
            case CanvasOp.Fill: FillShape(_path.Figures, c.Text == "evenodd", s.Fill); break;
            case CanvasOp.Stroke: StrokeFigures(_path.Figures, s.Stroke); break;
            case CanvasOp.Clip: ClipTo(_path.Figures, c.Text == "evenodd"); break;
            case CanvasOp.FillPath when c.Arg is CanvasPath p: FillShape(Flatten(p).Figures, c.Text == "evenodd", s.Fill); break;
            case CanvasOp.StrokePath when c.Arg is CanvasPath p: StrokeFigures(Flatten(p).Figures, s.Stroke); break;
            case CanvasOp.ClipPath when c.Arg is CanvasPath p: ClipTo(Flatten(p).Figures, c.Text == "evenodd"); break;
            case CanvasOp.FillText: DrawText(c, fill: true); break;
            case CanvasOp.StrokeText: DrawText(c, fill: false); break;
            case CanvasOp.DrawImage: DrawImage(c); break;
            case CanvasOp.PutImageData: PutImageData(c); break;
            default:
                if (c.IsPathOp)
                {
                    _path.Add(c, s.Matrix);
                }

                break;
        }
    }

    private static TextState TextOf(State s) => new(s.Font, s.LetterSpacing, s.WordSpacing, s.Kerning, s.Rendering, s.Stretch, s.Caps, s.Lang, s.Direction);

    private static CanvasFontStretch ParseStretch(string? name) => name switch
    {
        "ultra-condensed" => CanvasFontStretch.UltraCondensed,
        "extra-condensed" => CanvasFontStretch.ExtraCondensed,
        "condensed" => CanvasFontStretch.Condensed,
        "semi-condensed" => CanvasFontStretch.SemiCondensed,
        "semi-expanded" => CanvasFontStretch.SemiExpanded,
        "expanded" => CanvasFontStretch.Expanded,
        "extra-expanded" => CanvasFontStretch.ExtraExpanded,
        "ultra-expanded" => CanvasFontStretch.UltraExpanded,
        _ => CanvasFontStretch.Normal,
    };

    private static CanvasFontVariantCaps ParseCaps(string? name) => name switch
    {
        "small-caps" => CanvasFontVariantCaps.SmallCaps,
        "all-small-caps" => CanvasFontVariantCaps.AllSmallCaps,
        "petite-caps" => CanvasFontVariantCaps.PetiteCaps,
        "all-petite-caps" => CanvasFontVariantCaps.AllPetiteCaps,
        "unicase" => CanvasFontVariantCaps.Unicase,
        "titling-caps" => CanvasFontVariantCaps.TitlingCaps,
        _ => CanvasFontVariantCaps.Normal,
    };

    // A gradient or pattern that was already used as a style changed: it is one object, so the current state and every saved one take the change.
    private void Update(Func<CanvasPaint, bool> refersToIt, CanvasPaint updated)
    {
        foreach (var state in _stack.Append(_s))
        {
            if (refersToIt(state.Fill))
            {
                state.Fill = updated;
            }

            if (refersToIt(state.Stroke))
            {
                state.Stroke = updated;
            }
        }
    }

    private static Matrix3x2 Make(in CanvasCommand c) => new((float)c.A, (float)c.B, (float)c.C, (float)c.D, (float)c.E, (float)c.F);

    private FlatPath Flatten(CanvasPath path)
    {
        var flat = new FlatPath();
        foreach (var seg in path.Segments)
        {
            flat.Add(seg, _s.Matrix);
        }

        return flat;
    }

    private Figure RectFigure(double x, double y, double w, double h)
    {
        var m = _s.Matrix;
        var f = new Figure(Vector2.Transform(new Vector2((float)x, (float)y), m)) { Closed = true };
        f.Points.Add(Vector2.Transform(new Vector2((float)(x + w), (float)y), m));
        f.Points.Add(Vector2.Transform(new Vector2((float)(x + w), (float)(y + h)), m));
        f.Points.Add(Vector2.Transform(new Vector2((float)x, (float)(y + h)), m));
        return f;
    }

    private static double Length(string? css)
    {
        if (css is null)
        {
            return 0;
        }

        css = css.Trim();
        return css.EndsWith("px", StringComparison.Ordinal) && double.TryParse(css.AsSpan(0, css.Length - 2), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    private static CanvasCompositeOperation ParseOp(string? name) => name switch
    {
        "source-in" => CanvasCompositeOperation.SourceIn,
        "source-out" => CanvasCompositeOperation.SourceOut,
        "source-atop" => CanvasCompositeOperation.SourceAtop,
        "destination-over" => CanvasCompositeOperation.DestinationOver,
        "destination-in" => CanvasCompositeOperation.DestinationIn,
        "destination-out" => CanvasCompositeOperation.DestinationOut,
        "destination-atop" => CanvasCompositeOperation.DestinationAtop,
        "lighter" => CanvasCompositeOperation.Lighter,
        "copy" => CanvasCompositeOperation.Copy,
        "xor" => CanvasCompositeOperation.Xor,
        "multiply" => CanvasCompositeOperation.Multiply,
        "screen" => CanvasCompositeOperation.Screen,
        "overlay" => CanvasCompositeOperation.Overlay,
        "darken" => CanvasCompositeOperation.Darken,
        "lighten" => CanvasCompositeOperation.Lighten,
        "color-dodge" => CanvasCompositeOperation.ColorDodge,
        "color-burn" => CanvasCompositeOperation.ColorBurn,
        "hard-light" => CanvasCompositeOperation.HardLight,
        "soft-light" => CanvasCompositeOperation.SoftLight,
        "difference" => CanvasCompositeOperation.Difference,
        "exclusion" => CanvasCompositeOperation.Exclusion,
        "hue" => CanvasCompositeOperation.Hue,
        "saturation" => CanvasCompositeOperation.Saturation,
        "color" => CanvasCompositeOperation.Color,
        "luminosity" => CanvasCompositeOperation.Luminosity,
        _ => CanvasCompositeOperation.SourceOver,
    };

    // ---- painting ----

    // HTML: createPattern copies its image, so a canvas drawn on afterwards does not change the pattern. The copy is taken when the pattern
    // is first set as a style, as the browser host creates its own, and lives as long as the pattern's source object.
    private readonly ConditionalWeakTable<CanvasImageSource, Dictionary<int, PixelImage>> _patternCopies = [];

    private void CopyPatternSource(CanvasPaint paint)
    {
        if (paint.Pattern is { Source.Kind: CanvasImageSourceKind.Element } pattern)
        {
            PatternImage(pattern);
        }
    }

    private PixelImage? PatternImage(CanvasPattern pattern)
    {
        if (pattern.Source.Kind != CanvasImageSourceKind.Element)
        {
            return _env.Resolve(pattern.Source);
        }

        var copies = _patternCopies.GetOrCreateValue(pattern.Source);
        if (!copies.TryGetValue(pattern.Id, out var image) && _env.Resolve(pattern.Source) is { } now)
        {
            copies[pattern.Id] = image = now;
        }

        return image;
    }

    private CanvasPaintSource? Source(CanvasPaint paint)
    {
        if (paint.Gradient is { } g)
        {
            return new GradientPaint(g, _s.Matrix);
        }

        if (paint.Pattern is { } p)
        {
            return PatternImage(p) is { } image
                ? new ImagePaint(image, new Matrix3x2((float)p.Transform.A, (float)p.Transform.B, (float)p.Transform.C, (float)p.Transform.D, (float)p.Transform.E, (float)p.Transform.F) * _s.Matrix, p.Repetition, _s.Smooth)
                : null;
        }

        return CanvasPaintSource.TryColor(paint.Color, out var c) ? new SolidPaint(c) : null;
    }

    private void FillShape(Figure one, bool evenOdd, CanvasPaint paint) => FillShape([one], evenOdd, paint);

    private void FillShape(List<Figure> figures, bool evenOdd, CanvasPaint paint)
    {
        if (Source(paint) is not { } source)
        {
            return;
        }

        var polys = new List<IReadOnlyList<Vector2>>();
        foreach (var f in figures)
        {
            if (f.Points.Count >= 3)
            {
                polys.Add(f.Points);
            }
        }

        Composite(CanvasRaster.Fill(polys, evenOdd, Width, Height), source);
    }

    private void StrokeFigures(List<Figure> figures, CanvasPaint paint)
    {
        if (Source(paint) is not { } source || figures.Count == 0)
        {
            return;
        }

        var s = _s;
        var polys = CanvasRaster.Stroke(figures, s.Matrix, s.LineWidth, s.Cap, s.Join, s.Miter, s.Dash, s.DashOffset);
        Composite(CanvasRaster.Fill(polys, false, Width, Height), source);
    }

    private void ClearRect(double x, double y, double w, double h)
    {
        var cov = CanvasRaster.Fill([RectFigure(x, y, w, h).Points], false, Width, Height);
        var saved = _s.Op;
        var alpha = _s.Alpha;
        _s.Op = CanvasCompositeOperation.Copy;
        _s.Alpha = 1;
        CompositeOnly(cov, new SolidPaint(default));
        _s.Op = saved;
        _s.Alpha = alpha;
    }

    private void ClipTo(List<Figure> figures, bool evenOdd)
    {
        var polys = new List<IReadOnlyList<Vector2>>();
        foreach (var f in figures)
        {
            if (f.Points.Count >= 3)
            {
                polys.Add(f.Points);
            }
        }

        var cov = CanvasRaster.Fill(polys, evenOdd, Width, Height);
        var mask = new byte[Width * Height];
        if (!cov.IsEmpty)
        {
            for (var y = 0; y < cov.Height; y++)
            {
                for (var x = 0; x < cov.Width; x++)
                {
                    var i = ((cov.Y + y) * Width) + cov.X + x;
                    var v = cov.Values[(y * cov.Width) + x];
                    mask[i] = _s.Clip is { } old ? (byte)((v * old[i] + 127) / 255) : v;
                }
            }
        }

        _s.Clip = mask;
    }

    /// <summary>Paints a shape's coverage with a source, under its shadow.</summary>
    private void Composite(CanvasRaster.Coverage cov, CanvasPaintSource source)
    {
        var s = _s;
        var everywhere = ClearsOutsideShape(s.Op);
        if (cov.IsEmpty && !everywhere)
        {
            return;
        }

        if (s.Filter is { } filter)
        {
            CompositeFiltered(cov, source, filter);
            return;
        }

        if (s.ShadowColor.W > 0 && (s.ShadowBlur > 0 || s.ShadowX != 0 || s.ShadowY != 0))
        {
            var shadow = Shift(cov, (int)Math.Round(s.ShadowX), (int)Math.Round(s.ShadowY));
            if (s.ShadowBlur > 0)
            {
                shadow = Blur(shadow, (float)s.ShadowBlur / 2);
            }

            CompositeOnly(shadow, new SolidPaint(s.ShadowColor), everywhere);
        }

        CompositeOnly(cov, source, everywhere);
    }

    // With these operators a transparent source pixel changes what is under it, so the whole layer is composited, not only the shape
    // (HTML Standard, drawing model: the shape is drawn on a transparent layer the size of the bitmap).
    private static bool ClearsOutsideShape(CanvasCompositeOperation op) => op is CanvasCompositeOperation.SourceIn
        or CanvasCompositeOperation.SourceOut or CanvasCompositeOperation.DestinationIn or CanvasCompositeOperation.DestinationAtop
        or CanvasCompositeOperation.Copy;

    // What the filter sees is the shape painted with its source: filtered first, then shadowed, then composited with alpha, clip and operator
    // (HTML Standard §4.12.5.1.14: the filter is the first step of drawing).
    private void CompositeFiltered(CanvasRaster.Coverage cov, CanvasPaintSource source, CanvasFilter filter)
    {
        var reach = filter.Reach;
        var x0 = Math.Max(0, cov.X - reach);
        var y0 = Math.Max(0, cov.Y - reach);
        var x1 = Math.Min(Width, cov.X + cov.Width + reach);
        var y1 = Math.Min(Height, cov.Y + cov.Height + reach);
        var layer = new CanvasFilter.Layer(x0, y0, x1 - x0, y1 - y0);
        var solid = source as SolidPaint;
        for (var y = 0; y < cov.Height; y++)
        {
            for (var x = 0; x < cov.Width; x++)
            {
                var cv = cov.Values[(y * cov.Width) + x];
                if (cv != 0)
                {
                    var px = cov.X + x;
                    var py = cov.Y + y;
                    layer.Pixels[((py - y0) * layer.Width) + px - x0] = (solid?.Color ?? source.At(px + 0.5f, py + 0.5f)) * (cv / 255f);
                }
            }
        }

        filter.Apply(layer);
        var s = _s;
        if (s.ShadowColor.W > 0 && (s.ShadowBlur > 0 || s.ShadowX != 0 || s.ShadowY != 0))
        {
            var alpha = new byte[layer.Pixels.Length];
            for (var i = 0; i < alpha.Length; i++)
            {
                alpha[i] = (byte)Math.Clamp((int)MathF.Round(layer.Pixels[i].W * 255), 0, 255);
            }

            var shadow = Shift(new CanvasRaster.Coverage(x0, y0, layer.Width, layer.Height, alpha), (int)Math.Round(s.ShadowX), (int)Math.Round(s.ShadowY));
            if (s.ShadowBlur > 0)
            {
                shadow = Blur(shadow, (float)s.ShadowBlur / 2);
            }

            CompositeOnly(shadow, new SolidPaint(s.ShadowColor), ClearsOutsideShape(s.Op));
        }

        var all = ClearsOutsideShape(s.Op);
        var (left, top, right, bottom) = all ? (0, 0, Width, Height) : (x0, y0, x0 + layer.Width, y0 + layer.Height);
        for (var py = top; py < bottom; py++)
        {
            for (var px = left; px < right; px++)
            {
                var inside = px >= x0 && py >= y0 && px < x0 + layer.Width && py < y0 + layer.Height;
                var src = inside ? layer.Pixels[((py - y0) * layer.Width) + px - x0] : default;
                if (src.W <= 0 && !all)
                {
                    continue;
                }

                var m = 1f;
                if (s.Clip is { } clip)
                {
                    m = clip[(py * Width) + px] / 255f;
                    if (m <= 0)
                    {
                        continue;
                    }
                }

                Blend(((py * Width) + px) * 4, src * s.Alpha, m, s.Op);
            }
        }

        Version++;
    }

    private CanvasRaster.Coverage Shift(CanvasRaster.Coverage c, int dx, int dy)
    {
        // Coverage past the bitmap's edge is lost; the shadow of a shape near the edge is cut there.
        var x0 = Math.Max(0, c.X + dx);
        var y0 = Math.Max(0, c.Y + dy);
        var x1 = Math.Min(Width, c.X + dx + c.Width);
        var y1 = Math.Min(Height, c.Y + dy + c.Height);
        if (x1 <= x0 || y1 <= y0)
        {
            return default;
        }

        var o = new byte[(x1 - x0) * (y1 - y0)];
        for (var y = y0; y < y1; y++)
        {
            Array.Copy(c.Values, ((y - dy - c.Y) * c.Width) + (x0 - dx - c.X), o, (y - y0) * (x1 - x0), x1 - x0);
        }

        return new CanvasRaster.Coverage(x0, y0, x1 - x0, y1 - y0, o);
    }

    private CanvasRaster.Coverage Blur(CanvasRaster.Coverage c, float sigma)
    {
        if (c.IsEmpty)
        {
            return c;
        }

        var r = Math.Max(1, (int)MathF.Round(sigma * 1.2f));
        var pad = r * 3;
        var x0 = Math.Max(0, c.X - pad);
        var y0 = Math.Max(0, c.Y - pad);
        var x1 = Math.Min(Width, c.X + c.Width + pad);
        var y1 = Math.Min(Height, c.Y + c.Height + pad);
        var w = x1 - x0;
        var h = y1 - y0;
        var a = new float[w * h];
        for (var y = 0; y < c.Height; y++)
        {
            for (var x = 0; x < c.Width; x++)
            {
                a[((c.Y + y - y0) * w) + c.X + x - x0] = c.Values[(y * c.Width) + x];
            }
        }

        var tmp = new float[Math.Max(w, h)];
        for (var pass = 0; pass < 3; pass++)
        {
            for (var y = 0; y < h; y++)
            {
                BoxLine(a, y * w, 1, w, r, tmp);
            }

            for (var x = 0; x < w; x++)
            {
                BoxLine(a, x, w, h, r, tmp);
            }
        }

        var o = new byte[w * h];
        for (var i = 0; i < o.Length; i++)
        {
            o[i] = (byte)Math.Clamp((int)MathF.Round(a[i]), 0, 255);
        }

        return new CanvasRaster.Coverage(x0, y0, w, h, o);
    }

    private static void BoxLine(float[] a, int start, int step, int n, int r, float[] tmp)
    {
        var sum = 0f;
        var width = (2 * r) + 1;
        for (var i = -r; i <= r; i++)
        {
            sum += i >= 0 && i < n ? a[start + (i * step)] : 0;
        }

        for (var i = 0; i < n; i++)
        {
            tmp[i] = sum / width;
            var add = i + r + 1;
            var drop = i - r;
            sum += (add < n ? a[start + (add * step)] : 0) - (drop >= 0 ? a[start + (drop * step)] : 0);
        }

        for (var i = 0; i < n; i++)
        {
            a[start + (i * step)] = tmp[i];
        }
    }

    private void CompositeOnly(CanvasRaster.Coverage cov, CanvasPaintSource source, bool everywhere = false)
    {
        if (cov.IsEmpty && !everywhere)
        {
            return;
        }

        var s = _s;
        var solid = source as SolidPaint;
        var (left, top, right, bottom) = everywhere ? (0, 0, Width, Height) : (cov.X, cov.Y, cov.X + cov.Width, cov.Y + cov.Height);
        for (var py = top; py < bottom; py++)
        {
            for (var px = left; px < right; px++)
            {
                var x = px - cov.X;
                var y = py - cov.Y;
                var cv = x >= 0 && y >= 0 && x < cov.Width && y < cov.Height ? cov.Values[(y * cov.Width) + x] : (byte)0;
                if (cv == 0 && !everywhere)
                {
                    continue;
                }

                // The shape's coverage limits how much of the pixel changes; where the operator clears outside the shape it is the
                // source's alpha instead, and only the clip limits the change.
                var m = everywhere ? 1f : cv / 255f;
                if (s.Clip is { } clip)
                {
                    m *= clip[(py * Width) + px] / 255f;
                }

                if (m <= 0)
                {
                    continue;
                }

                var src = cv == 0 ? default : (solid?.Color ?? source.At(px + 0.5f, py + 0.5f)) * s.Alpha;
                if (everywhere)
                {
                    src *= cv / 255f;
                }

                Blend(((py * Width) + px) * 4, src, m, s.Op);
            }
        }

        Version++;
    }

    private void Blend(int i, Vector4 src, float m, CanvasCompositeOperation op)
    {
        var d = new Vector4(_px[i] / 255f, _px[i + 1] / 255f, _px[i + 2] / 255f, _px[i + 3] / 255f);
        var r = Mix(src, d, op);
        r = d + ((r - d) * m);
        _px[i] = (byte)Math.Clamp((int)MathF.Round(r.X * 255), 0, 255);
        _px[i + 1] = (byte)Math.Clamp((int)MathF.Round(r.Y * 255), 0, 255);
        _px[i + 2] = (byte)Math.Clamp((int)MathF.Round(r.Z * 255), 0, 255);

        // Without an alpha channel what is drawn stays composited over the black the bitmap started with.
        _px[i + 3] = Opaque && !_layering ? (byte)255 : (byte)Math.Clamp((int)MathF.Round(r.W * 255), 0, 255);
    }

    private static Vector4 Mix(Vector4 s, Vector4 d, CanvasCompositeOperation op)
    {
        float sa = s.W, da = d.W;
        float fa, fb;
        switch (op)
        {
            case CanvasCompositeOperation.SourceIn: (fa, fb) = (da, 0); break;
            case CanvasCompositeOperation.SourceOut: (fa, fb) = (1 - da, 0); break;
            case CanvasCompositeOperation.SourceAtop: (fa, fb) = (da, 1 - sa); break;
            case CanvasCompositeOperation.DestinationOver: (fa, fb) = (1 - da, 1); break;
            case CanvasCompositeOperation.DestinationIn: (fa, fb) = (0, sa); break;
            case CanvasCompositeOperation.DestinationOut: (fa, fb) = (0, 1 - sa); break;
            case CanvasCompositeOperation.DestinationAtop: (fa, fb) = (1 - da, sa); break;
            case CanvasCompositeOperation.Lighter: return Vector4.Min(s + d, Vector4.One);
            case CanvasCompositeOperation.Copy: (fa, fb) = (1, 0); break;
            case CanvasCompositeOperation.Xor: (fa, fb) = (1 - da, 1 - sa); break;
            case CanvasCompositeOperation.SourceOver: (fa, fb) = (1, 1 - sa); break;
            default:
                return Separable(s, d, op) ?? ((s * 1) + (d * (1 - sa)));
        }

        return (s * fa) + (d * fb);
    }

    // The blend modes (Compositing and Blending 1 §10 separable, §11 non-separable): colour from the blend function where both layers have colour.
    private static Vector4? Separable(Vector4 s, Vector4 d, CanvasCompositeOperation op)
    {
        float sa = s.W, da = d.W;
        var cs = sa > 0 ? new Vector3(s.X, s.Y, s.Z) / sa : Vector3.Zero;
        var cb = da > 0 ? new Vector3(d.X, d.Y, d.Z) / da : Vector3.Zero;
        Vector3 b;
        switch (op)
        {
            case CanvasCompositeOperation.Hue: b = SetLum(SetSat(cs, Sat(cb)), Lum(cb)); break;
            case CanvasCompositeOperation.Saturation: b = SetLum(SetSat(cb, Sat(cs)), Lum(cb)); break;
            case CanvasCompositeOperation.Color: b = SetLum(cs, Lum(cb)); break;
            case CanvasCompositeOperation.Luminosity: b = SetLum(cb, Lum(cs)); break;
            default: b = new Vector3(Fn(op, cb.X, cs.X), Fn(op, cb.Y, cs.Y), Fn(op, cb.Z, cs.Z)); break;
        }

        var c = ((1 - da) * new Vector3(s.X, s.Y, s.Z)) + ((1 - sa) * new Vector3(d.X, d.Y, d.Z)) + (sa * da * b);
        return new Vector4(c, sa + da - (sa * da));
    }

    private static float Lum(Vector3 c) => (0.3f * c.X) + (0.59f * c.Y) + (0.11f * c.Z);

    private static float Sat(Vector3 c) => MathF.Max(c.X, MathF.Max(c.Y, c.Z)) - MathF.Min(c.X, MathF.Min(c.Y, c.Z));

    private static Vector3 ClipColor(Vector3 c)
    {
        var l = Lum(c);
        var n = MathF.Min(c.X, MathF.Min(c.Y, c.Z));
        var x = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
        if (n < 0)
        {
            c = new Vector3(l) + ((c - new Vector3(l)) * l / (l - n));
        }

        if (x > 1)
        {
            c = new Vector3(l) + ((c - new Vector3(l)) * (1 - l) / (x - l));
        }

        return c;
    }

    private static Vector3 SetLum(Vector3 c, float l) => ClipColor(c + new Vector3(l - Lum(c)));

    private static Vector3 SetSat(Vector3 c, float s)
    {
        var max = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
        var min = MathF.Min(c.X, MathF.Min(c.Y, c.Z));
        if (max <= min)
        {
            return Vector3.Zero;
        }

        return (c - new Vector3(min)) * s / (max - min);
    }

    private static float Fn(CanvasCompositeOperation op, float cb, float cs) => op switch
    {
        CanvasCompositeOperation.Multiply => cb * cs,
        CanvasCompositeOperation.Screen => cb + cs - (cb * cs),
        CanvasCompositeOperation.Overlay => Fn(CanvasCompositeOperation.HardLight, cs, cb),
        CanvasCompositeOperation.Darken => MathF.Min(cb, cs),
        CanvasCompositeOperation.Lighten => MathF.Max(cb, cs),
        CanvasCompositeOperation.ColorDodge => cb == 0 ? 0 : cs >= 1 ? 1 : MathF.Min(1, cb / (1 - cs)),
        CanvasCompositeOperation.ColorBurn => cb >= 1 ? 1 : cs <= 0 ? 0 : 1 - MathF.Min(1, (1 - cb) / cs),
        CanvasCompositeOperation.HardLight => cs <= 0.5f ? cb * 2 * cs : cb + ((2 * cs) - 1) - (cb * ((2 * cs) - 1)),
        CanvasCompositeOperation.SoftLight => cs <= 0.5f
            ? cb - ((1 - (2 * cs)) * cb * (1 - cb))
            : cb + (((2 * cs) - 1) * ((cb <= 0.25f ? ((((16 * cb) - 12) * cb) + 4) * cb : MathF.Sqrt(cb)) - cb)),
        CanvasCompositeOperation.Difference => MathF.Abs(cb - cs),
        CanvasCompositeOperation.Exclusion => cb + cs - (2 * cb * cs),
        _ => cs,
    };

    // ---- images and pixels ----

    private void DrawImage(in CanvasCommand c)
    {
        if (c.Arg is not CanvasImageSource src || c.Numbers is not { Length: 2 or 4 or 8 } n || _env.Resolve(src) is not { } image || image.Width == 0 || image.Height == 0)
        {
            return;
        }

        float sx = 0, sy = 0, sw = image.Width, sh = image.Height, dx, dy, dw = image.Width, dh = image.Height;
        switch (n.Length)
        {
            case 2: (dx, dy) = ((float)n[0], (float)n[1]); break;
            case 4: (dx, dy, dw, dh) = ((float)n[0], (float)n[1], (float)n[2], (float)n[3]); break;
            default: (sx, sy, sw, sh, dx, dy, dw, dh) = ((float)n[0], (float)n[1], (float)n[2], (float)n[3], (float)n[4], (float)n[5], (float)n[6], (float)n[7]); break;
        }

        if (sw == 0 || sh == 0 || dw == 0 || dh == 0)
        {
            return;
        }

        if (sw < 0)
        {
            (sx, sw) = (sx + sw, -sw);
            (dx, dw) = (dx + dw, -dw);
        }

        if (sh < 0)
        {
            (sy, sh) = (sy + sh, -sh);
            (dy, dh) = (dy + dh, -dh);
        }

        if (dw < 0)
        {
            (dx, dw) = (dx + dw, -dw);
            (sx, sw) = (sx + sw, -sw);
        }

        if (dh < 0)
        {
            (dy, dh) = (dy + dh, -dh);
            (sy, sh) = (sy + sh, -sh);
        }

        var paint = new ImagePaint(image, _s.Matrix, sx, sy, sw, sh, dx, dy, dw, dh, _s.Smooth);
        Composite(CanvasRaster.Fill([RectFigure(dx, dy, dw, dh).Points], false, Width, Height), paint);
    }

    private void PutImageData(in CanvasCommand c)
    {
        if (c.Arg is not ImageData data)
        {
            return;
        }

        int rx = 0, ry = 0, rw = data.Width, rh = data.Height;
        if (c.Numbers is { Length: 4 } r)
        {
            (rx, ry, rw, rh) = ((int)r[0], (int)r[1], (int)r[2], (int)r[3]);
            if (rw < 0)
            {
                (rx, rw) = (rx + rw, -rw);
            }

            if (rh < 0)
            {
                (ry, rh) = (ry + rh, -rh);
            }

            rx = Math.Max(0, rx);
            ry = Math.Max(0, ry);
            rw = Math.Min(rw, data.Width - rx);
            rh = Math.Min(rh, data.Height - ry);
        }

        var ox = (int)c.A;
        var oy = (int)c.B;
        for (var y = ry; y < ry + rh; y++)
        {
            for (var x = rx; x < rx + rw; x++)
            {
                var dx = ox + x;
                var dy = oy + y;
                if ((uint)dx >= (uint)Width || (uint)dy >= (uint)Height)
                {
                    continue;
                }

                var s = ((y * data.Width) + x) * 4;
                var d = ((dy * Width) + dx) * 4;
                var a = data.Data[s + 3];
                _px[d] = (byte)((data.Data[s] * a + 127) / 255);
                _px[d + 1] = (byte)((data.Data[s + 1] * a + 127) / 255);
                _px[d + 2] = (byte)((data.Data[s + 2] * a + 127) / 255);
                _px[d + 3] = Opaque ? (byte)255 : a;
            }
        }

        Version++;
    }
}
