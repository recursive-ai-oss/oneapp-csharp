using OneUI.Canvas;
using OneUI.Components;

namespace CanvasSample;

/// <summary>One cell per feature of the second canvas stream: live gradients and patterns, text state, elliptical corners, focus rings, filters, opaque bitmaps and encoders.</summary>
public partial class CanvasSheet
{
    private const int Cell = 160;
    private const int Row = 90;

    [State]
    public partial string Status { get; set; }

    public ElementRef Surface { get; } = new();

    public ElementRef Opaque { get; } = new();

    public ElementRef Button { get; } = new();

    protected override void OnMounted()
    {
        Status = "";
        Button.Focus();
        Context.Commit();
        Draw();
        DrawOpaque();
    }

    public void Encode()
    {
        _ = EncodeAsync();
    }

    private async Task EncodeAsync()
    {
        string png = await Surface.ToDataUrlAsync();
        string jpeg = await Surface.ToDataUrlAsync("image/jpeg", 0.8);
        string webp = await Surface.ToDataUrlAsync("image/webp", 0.8);
        CanvasBlob? blob = await Surface.ToBlobAsync("image/png");
        Status = $"png:{png[..Math.Min(30, png.Length)]}\njpeg:{jpeg[..Math.Min(27, jpeg.Length)]}\nwebp:{webp[..Math.Min(27, webp.Length)]}\nblob:{blob?.Type}:{blob?.Data.Length > 0}";
    }

    private static void Label(CanvasContext2D g, string text, int col, int row)
    {
        g.Save();
        g.Font = "10px sans-serif";
        g.FillStyle = "#64748b";
        g.FillText(text, (col * Cell) + 4, (row * Row) + 12);
        g.Restore();
    }

    private void Draw()
    {
        CanvasContext2D g = Surface.GetContext2D();
        g.FillStyle = "#f8fafc";
        g.FillRect(0, 0, 640, 630);
        g.StrokeStyle = "#e2e8f0";
        for (int i = 1; i < 7; i++)
        {
            g.BeginPath();
            g.MoveTo(i * Cell, 0);
            g.LineTo(i * Cell, 630);
            g.MoveTo(0, i * Row);
            g.LineTo(640, i * Row);
            g.Stroke();
        }

        // 0,0 A gradient that gets its stops after it was set as the style: the first rectangle shows nothing, the second shows both stops.
        Label(g, "live gradient", 0, 0);
        CanvasGradient grad = CanvasGradient.Linear(10, 0, 150, 0);
        g.FillStyle = grad;
        g.FillRect(10, 20, 140, 20);
        grad.AddColorStop(0, "#2563eb");
        grad.AddColorStop(1, "#db2777");
        g.FillRect(10, 50, 140, 20);

        // 1,0 A pattern whose transform changes after use.
        Label(g, "live pattern", 1, 0);
        ImageData tile = new(4, 4);
        for (int i = 0; i < 16; i++)
        {
            bool dark = ((i % 4) + (i / 4)) % 2 == 0;
            tile.Data[(i * 4) + 0] = dark ? (byte)15 : (byte)226;
            tile.Data[(i * 4) + 1] = dark ? (byte)23 : (byte)232;
            tile.Data[(i * 4) + 2] = dark ? (byte)42 : (byte)240;
            tile.Data[(i * 4) + 3] = 255;
        }

        CanvasPattern pattern = new(CanvasImageSource.FromImageData(tile));
        g.FillStyle = pattern;
        g.Save();
        g.Translate(Cell, 0);
        g.FillRect(10, 20, 60, 50);
        pattern.SetTransform(new CanvasMatrix(3, 0, 0, 3, 0, 0));
        g.FillRect(80, 20, 70, 50);
        g.Restore();

        // 2,0 Kerning off, then on.
        Label(g, "fontKerning none / auto", 2, 0);
        g.FillStyle = "#0f172a";
        g.Font = "26px sans-serif";
        g.FontKerning = CanvasFontKerning.None;
        g.FillText("AVATAR To", (2 * Cell) + 8, 46);
        g.FontKerning = CanvasFontKerning.Auto;
        g.FillText("AVATAR To", (2 * Cell) + 8, 78);

        // 3,0 Letter and word spacing.
        Label(g, "letter / word spacing", 3, 0);
        g.Font = "16px sans-serif";
        g.LetterSpacing = "4px";
        g.FillText("spaced out", (3 * Cell) + 8, 44);
        g.LetterSpacing = "0px";
        g.WordSpacing = "14px";
        g.FillText("wide word gaps", (3 * Cell) + 8, 74);
        g.WordSpacing = "0px";

        // 0,1 Small capitals and a condensed width.
        Label(g, "small-caps / condensed", 0, 1);
        g.Font = "20px sans-serif";
        g.FontVariantCaps = CanvasFontVariantCaps.SmallCaps;
        g.FillText("Small Caps", 8, Row + 44);
        g.FontVariantCaps = CanvasFontVariantCaps.Normal;
        g.FontStretch = CanvasFontStretch.Condensed;
        g.FillText("Condensed", 8, Row + 76);
        g.FontStretch = CanvasFontStretch.Normal;

        // 1,1 Language, and text rendering.
        Label(g, "lang tr / optimizeSpeed", 1, 1);
        g.Font = "20px sans-serif";
        g.Lang = "tr";
        g.FillText("Işık fi", Cell + 8, Row + 44);
        g.Lang = "inherit";
        g.TextRendering = CanvasTextRendering.OptimizeSpeed;
        g.FillText("office fi", Cell + 8, Row + 76);
        g.TextRendering = CanvasTextRendering.Auto;

        // 2,1 A rounded rectangle with elliptical corners.
        Label(g, "elliptical roundRect", 2, 1);
        g.FillStyle = "#16a34a";
        g.BeginPath();
        g.RoundRect((2 * Cell) + 10, Row + 20, 140, 60, [new CanvasCornerRadius(50, 14), new CanvasCornerRadius(8, 8), new CanvasCornerRadius(14, 30), new CanvasCornerRadius(8, 8)]);
        g.Fill();

        // 3,1 The focus ring of the focused fallback element.
        Label(g, "drawFocusIfNeeded", 3, 1);
        g.FillStyle = "#e2e8f0";
        g.FillRect((3 * Cell) + 20, Row + 26, 120, 44);
        g.BeginPath();
        g.Rect((3 * Cell) + 20, Row + 26, 120, 44);
        g.DrawFocusIfNeeded(Button);

        // Row 2: filters.
        Label(g, "blur(3px)", 0, 2);
        Filtered(g, 0, "blur(3px)");
        Label(g, "grayscale + sepia", 1, 2);
        Filtered(g, 1, "grayscale(0.6) sepia(0.4)");
        Label(g, "hue-rotate + saturate", 2, 2);
        Filtered(g, 2, "hue-rotate(90deg) saturate(2)");
        Label(g, "drop-shadow", 3, 2);
        Filtered(g, 3, "drop-shadow(6px 6px 3px rgba(0,0,0,0.5))");

        // Row 3: more filters, a shadow on top of a filter, and a filter given in the wrong form.
        Label(g, "contrast + brightness", 0, 3);
        Filtered(g, 0, "contrast(1.8) brightness(1.2)", 3);
        Label(g, "invert + opacity", 1, 3);
        Filtered(g, 1, "invert(1) opacity(0.6)", 3);
        Label(g, "filter + shadow", 2, 3);
        g.ShadowColor = "rgba(15, 23, 42, 0.6)";
        g.ShadowOffsetX = 5;
        g.ShadowOffsetY = 5;
        Filtered(g, 2, "grayscale(1)", 3);
        g.ShadowColor = "rgba(0, 0, 0, 0)";
        g.ShadowOffsetX = 0;
        g.ShadowOffsetY = 0;
        Label(g, "invalid filter kept", 3, 3);
        g.Filter = "blur(2px)";
        g.Filter = "blur(banana)";
        Filtered(g, 3, null, 3);
        g.Filter = "none";

        // Row 4: the four non-separable blend modes of Compositing and Blending 1.
        Blended(g, 0, CanvasCompositeOperation.Hue, "hue");
        Blended(g, 1, CanvasCompositeOperation.Saturation, "saturation");
        Blended(g, 2, CanvasCompositeOperation.Color, "color");
        Blended(g, 3, CanvasCompositeOperation.Luminosity, "luminosity");

        // Row 5: text direction and mixed right-to-left and left-to-right runs (UAX #9).
        g.FillStyle = "#0f172a";
        g.Font = "20px sans-serif";
        Label(g, "rtl, abc 123", 0, 5);
        g.Direction = CanvasDirection.Rtl;
        g.TextAlign = CanvasTextAlign.Start;
        g.FillText("abc, def 123", (1 * Cell) - 8, (5 * Row) + 44);
        Label(g, "ltr + hebrew", 1, 5);
        g.Direction = CanvasDirection.Ltr;
        g.FillText("Hello \u05E9\u05DC\u05D5\u05DD world", Cell + 8, (5 * Row) + 44);
        Label(g, "rtl + hebrew", 2, 5);
        g.Direction = CanvasDirection.Rtl;
        g.FillText("Hello \u05E9\u05DC\u05D5\u05DD (1) world", (3 * Cell) - 8, (5 * Row) + 44);
        Label(g, "hebrew, latin, digits", 3, 5);
        g.Direction = CanvasDirection.Ltr;
        g.FillText("\u05D0\u05D1\u05D2 abc 123 \u05D3\u05D4", (3 * Cell) + 8, (5 * Row) + 44);
        g.Direction = CanvasDirection.Inherit;
        // The same left-to-right row text, right-aligned, on a second line of the first cell.
        g.TextAlign = CanvasTextAlign.End;
        g.Direction = CanvasDirection.Rtl;
        g.FillText("end \u05D0\u05D1\u05D2", Cell - 8, (5 * Row) + 78);
        g.TextAlign = CanvasTextAlign.Start;
        g.Direction = CanvasDirection.Inherit;

        // Row 6: scripts the app bundles no font for, drawn with the fonts the system has, as the page's own text is: the same fallback per character.
        g.FillStyle = "#0f172a";
        g.Font = "22px sans-serif";
        Label(g, "arabic", 0, 6);
        g.Direction = CanvasDirection.Rtl;
        g.FillText("\u0645\u0631\u062D\u0628\u0627 \u0628\u0627\u0644\u0639\u0627\u0644\u0645", Cell - 8, (6 * Row) + 44);
        g.Direction = CanvasDirection.Ltr;
        Label(g, "cjk", 1, 6);
        g.FillText("\u65E5\u672C\u8A9E \u4E2D\u6587", Cell + 8, (6 * Row) + 44);
        Label(g, "devanagari, thai", 2, 6);
        g.FillText("\u0928\u092E\u0938\u094D\u0924\u0947 \u0E2A\u0E27\u0E31\u0E2A\u0E14\u0E35", (2 * Cell) + 8, (6 * Row) + 44);
        Label(g, "emoji", 3, 6);
        g.FillText("\uD83D\uDE00\uD83C\uDF89\uD83D\uDC4D", (3 * Cell) + 8, (6 * Row) + 44);
        g.Font = "12px serif";
        g.FillText("serif \u0645 \u65E5 \uD83D\uDE00", (3 * Cell) + 8, (6 * Row) + 76);
    }

    // A rectangle and a gradient under a green disc drawn with one blend mode.
    private static void Blended(CanvasContext2D g, int col, CanvasCompositeOperation op, string name)
    {
        Label(g, name, col, 4);
        int x = col * Cell;
        int y = 4 * Row;
        g.FillStyle = "#e11d48";
        g.FillRect(x + 14, y + 22, 60, 56);
        CanvasGradient grad = CanvasGradient.Linear(x + 80, 0, x + 150, 0);
        grad.AddColorStop(0, "#1d4ed8");
        grad.AddColorStop(1, "#facc15");
        g.FillStyle = grad;
        g.FillRect(x + 80, y + 22, 66, 56);
        g.Save();
        g.GlobalCompositeOperation = op;
        g.FillStyle = "#22c55e";
        g.BeginPath();
        g.Arc(x + 80, y + 50, 28, 0, Math.PI * 2);
        g.Fill();
        g.Restore();
    }

    // A shape and some text drawn through a filter.
    private static void Filtered(CanvasContext2D g, int col, string? filter, int row = 2)
    {
        if (filter is not null)
        {
            g.Filter = filter;
        }

        int x = col * Cell;
        int y = row * Row;
        g.FillStyle = "#2563eb";
        g.FillRect(x + 14, y + 24, 50, 44);
        g.FillStyle = "#f59e0b";
        g.BeginPath();
        g.Arc(x + 105, y + 46, 22, 0, Math.PI * 2);
        g.Fill();
        g.FillStyle = "#dc2626";
        g.FillRect(x + 70, y + 60, 30, 14);
        g.Filter = "none";
    }

    private void DrawOpaque()
    {
        CanvasContext2D g = Opaque.GetContext2D(new CanvasContextSettings { Alpha = false });
        g.FillStyle = "rgba(255, 0, 0, 0.5)";
        g.FillRect(10, 10, 80, 50);
        g.ClearRect(30, 20, 20, 20);
        g.FillStyle = "#fff";
        g.Font = "11px sans-serif";
        g.FillText("alpha: false", 8, 80);
    }
}
