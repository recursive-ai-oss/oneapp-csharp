using System.Runtime.Versioning;
using OneUI.Canvas;
using OneUI.Components;

namespace OneApp.Browser.Internal;

/// <summary>The change-set sink of one custom element: packs each commit and hands it to the bridge, which applies it to the real DOM.</summary>
[SupportedOSPlatform("browser")]
internal sealed class BrowserSink(int host) : IChangeSink, IDocumentQueries, ICanvasHost, OneUI.Media.IMediaHost
{
    private readonly ChangeEncoder _encoder = new();

    private readonly BrowserQueries _queries = new(host);

    /// <summary>Called after a commit that removed nodes has been applied, so the element's proxies can drop the ones that went with them.</summary>
    public Action? AfterRemove { get; set; }

    public void Apply(ChangeSet changes)
    {
        Interop.Apply(host, _encoder.Encode(changes));
        if (AfterRemove is { } after)
        {
            foreach (Change c in changes.Changes)
            {
                if (c.Kind == ChangeKind.Remove)
                {
                    after();
                    break;
                }
            }
        }
    }

    public DomSize GetViewportSize() => _queries.GetViewportSize();

    public DomRect? GetBoundingClientRect(int node) => _queries.GetBoundingClientRect(node);

    public ScrollMetrics? GetScrollMetrics(int node) => _queries.GetScrollMetrics(node);

    public IReadOnlyList<int> GetTabbableNodes(int root) => _queries.GetTabbableNodes(root);

    public int GetActiveElement() => _queries.GetActiveElement();

    public bool Contains(int ancestor, int node) => _queries.Contains(ancestor, node);

    public bool IsInert(int node) => _queries.IsInert(node);

    public ElementState? GetElementState(int node) => _queries.GetElementState(node);

    /// <inheritdoc/>
    public OneUI.Media.MediaState? GetMediaState(int node)
    {
        double[] v = Interop.MediaState(host, node);
        if (v.Length < 19)
        {
            return null;
        }

        // After the fixed numbers come three lists, each a count and then start and end pairs (buffered, seekable, played). A short or
        // malformed list ends the reading with what was understood.
        var at = 19;
        OneUI.Media.TimeRange[] Next()
        {
            if (at >= v.Length || !(v[at] >= 0) || v[at] > (v.Length - at - 1) / 2)
            {
                at = v.Length;
                return [];
            }

            var count = (int)v[at++];
            var list = new OneUI.Media.TimeRange[count];
            for (var i = 0; i < count; i++, at += 2)
            {
                list[i] = new OneUI.Media.TimeRange(v[at], v[at + 1]);
            }

            return list;
        }

        var buffered = Next();
        var seekable = Next();
        var played = Next();
        return new OneUI.Media.MediaState(
            v[0], v[1], v[2] != 0, v[3] != 0, v[4] != 0, v[5], v[6] != 0, v[7], v[8] != 0, (int)v[9], (int)v[10], (int)v[11], (OneUI.Media.MediaErrorKind)(int)v[12], v[13] != 0,
            v[14] != 0, v[15], v[16] != 0, v[17] != 0, (int)v[18], Interop.MediaSource(host, node), buffered, seekable, played);
    }

    /// <inheritdoc/>
    public string CanPlayType(int node, string type) => Interop.MediaCanPlay(host, node, type);

    /// <inheritdoc/>
    public bool Control(int node, OneUI.Media.MediaCommand command, double value = 0) => Interop.MediaControl(host, node, (int)command, value);

    /// <inheritdoc/>
    public void SubmitCanvas(CanvasFrame frame) => Interop.CanvasFrame(host, frame.Node, frame.Width, frame.Height, frame.Reset, CanvasJson.Write(frame), frame.Settings.Alpha, frame.Settings.ColorSpace == CanvasColorSpace.DisplayP3 ? "display-p3" : "srgb", frame.Settings.WillReadFrequently, frame.Settings.Desynchronized);

    /// <inheritdoc/>
    public TextMetrics? MeasureText(int node, string text, CanvasTextStyle style)
    {
        double[] m = Interop.CanvasMeasure(host, node, text, style.Font, Name(style.TextAlign), Name(style.TextBaseline), Name(style.Direction), style.LetterSpacing, style.WordSpacing, Name(style.FontKerning), Name(style.TextRendering), Name(style.FontStretch), Name(style.FontVariantCaps), style.Lang);
        if (m.Length < 12)
        {
            return null;
        }

        return new TextMetrics
        {
            Width = m[0],
            ActualBoundingBoxLeft = m[1],
            ActualBoundingBoxRight = m[2],
            ActualBoundingBoxAscent = m[3],
            ActualBoundingBoxDescent = m[4],
            FontBoundingBoxAscent = m[5],
            FontBoundingBoxDescent = m[6],
            EmHeightAscent = m[7],
            EmHeightDescent = m[8],
            HangingBaseline = m[9],
            AlphabeticBaseline = m[10],
            IdeographicBaseline = m[11],
        };
    }

    /// <inheritdoc/>
    public ImageData? GetImageData(int node, int sx, int sy, int sw, int sh)
    {
        if (sw <= 0 || sh <= 0 || (long)sw * sh > 1 << 26)
        {
            return null;
        }

        byte[] pixels = Interop.CanvasPixels(host, node, sx, sy, sw, sh);
        return pixels.Length == checked(sw * sh * 4) ? new ImageData(pixels, sw, sh) : null;
    }

    /// <inheritdoc/>
    public Task<string?> ToDataUrlAsync(int node, string type, double? quality)
    {
        string url = Interop.CanvasDataUrl(host, node, type, quality ?? double.NaN);
        return Task.FromResult<string?>(url.Length == 0 ? null : url);
    }

    /// <inheritdoc/>
    public async Task<CanvasBlob?> ToBlobAsync(int node, string type, double? quality)
    {
        string answer = await Interop.CanvasBlob(host, node, type, quality ?? double.NaN).ConfigureAwait(true);
        int bar = answer.IndexOf('|', StringComparison.Ordinal);
        return bar <= 0 ? null : new CanvasBlob(answer[..bar], Convert.FromBase64String(answer[(bar + 1)..]));
    }

    private static string Name(CanvasFontKerning k) => k switch { CanvasFontKerning.Normal => "normal", CanvasFontKerning.None => "none", _ => "auto" };

    private static string Name(CanvasTextRendering r) => r switch { CanvasTextRendering.OptimizeSpeed => "optimizeSpeed", CanvasTextRendering.OptimizeLegibility => "optimizeLegibility", CanvasTextRendering.GeometricPrecision => "geometricPrecision", _ => "auto" };

    private static string Name(CanvasFontStretch s) => s switch
    {
        CanvasFontStretch.UltraCondensed => "ultra-condensed",
        CanvasFontStretch.ExtraCondensed => "extra-condensed",
        CanvasFontStretch.Condensed => "condensed",
        CanvasFontStretch.SemiCondensed => "semi-condensed",
        CanvasFontStretch.SemiExpanded => "semi-expanded",
        CanvasFontStretch.Expanded => "expanded",
        CanvasFontStretch.ExtraExpanded => "extra-expanded",
        CanvasFontStretch.UltraExpanded => "ultra-expanded",
        _ => "normal",
    };

    private static string Name(CanvasFontVariantCaps c) => c switch
    {
        CanvasFontVariantCaps.SmallCaps => "small-caps",
        CanvasFontVariantCaps.AllSmallCaps => "all-small-caps",
        CanvasFontVariantCaps.PetiteCaps => "petite-caps",
        CanvasFontVariantCaps.AllPetiteCaps => "all-petite-caps",
        CanvasFontVariantCaps.Unicase => "unicase",
        CanvasFontVariantCaps.TitlingCaps => "titling-caps",
        _ => "normal",
    };

    private static string Name(CanvasTextAlign a) => a switch { CanvasTextAlign.End => "end", CanvasTextAlign.Left => "left", CanvasTextAlign.Right => "right", CanvasTextAlign.Center => "center", _ => "start" };

    private static string Name(CanvasTextBaseline b) => b switch { CanvasTextBaseline.Top => "top", CanvasTextBaseline.Hanging => "hanging", CanvasTextBaseline.Middle => "middle", CanvasTextBaseline.Ideographic => "ideographic", CanvasTextBaseline.Bottom => "bottom", _ => "alphabetic" };

    private static string Name(CanvasDirection d) => d switch { CanvasDirection.Ltr => "ltr", CanvasDirection.Rtl => "rtl", _ => "inherit" };
}
