using System.Numerics;
using OneUI.Canvas;

namespace OneApp.Rendering;

// drawFocusIfNeeded: the platform's focus ring around a path when the element is focused (HTML Standard §4.12.5.1.5).
internal sealed partial class CanvasSurface
{
    // The ring is two strokes, a dark one with a light one just outside it, so it shows on any background; the widths are in bitmap pixels.
    private const double RingDark = 2;
    private const double RingLight = 1;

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
            var light = CanvasRaster.Stroke(figures, Matrix3x2.Identity, RingDark + (2 * RingLight), CanvasLineCap.Butt, CanvasLineJoin.Round, 10, [], 0);
            Composite(CanvasRaster.Fill(light, false, Width, Height), new SolidPaint(new Vector4(1, 1, 1, 1)));
            var dark = CanvasRaster.Stroke(figures, Matrix3x2.Identity, RingDark, CanvasLineCap.Butt, CanvasLineJoin.Round, 10, [], 0);
            Composite(CanvasRaster.Fill(dark, false, Width, Height), new SolidPaint(new Vector4(16 / 255f, 16 / 255f, 16 / 255f, 1)));
        }
        finally
        {
            _s = saved;
        }
    }
}
