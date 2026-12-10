using OnePlatform;
using RecursiveAI.OneHtml.Css;
using OneRender;
using OneRender.Interaction;
using OneRender.Painting;

namespace OneApp.Rendering;

// What the user's system tells the page: colour scheme, motion, transparency, contrast, forced colours, pointer and hover capabilities
// (Media Queries 5 sections 11 and 12), and the system colours behind them (CSS Color 4 section 6.2; CSS Color Adjust 1 sections 3 and 5.2).
internal sealed partial class PageScreen
{
    private MediaFeatures _media = MediaFeatures.Default;
    private SystemColorPalette? _systemColors;

    internal MediaFeatures Media => _media;

    /// <summary>
    /// Sets what the page's media queries and system colours answer. A page that exists restyles in place (the engine swaps its media
    /// environment the way it swaps the viewport), so focus, caret, scroll positions and typed values stay and <c>matchMedia</c> watches fire.
    /// </summary>
    internal void SetAppearance(SystemAppearance appearance)
    {
        var (media, colors) = Describe(appearance);
        _media = media;
        _systemColors = colors;
        if (Interactive is { } page && Draw is not null)
        {
            var outcome = page.SetMedia(media, colors);
            _paint = new PaintOptions(Math.Max(1.0, _width / (double)_scale), Math.Max(1.0, _height / (double)_scale))
            {
                Scroll = page.Page.Scroll,
                Images = PageImageSource,
                Fonts = _options.Fonts.Provider,
                DevicePixelRatio = _scale,
            };
            // Equal features restyle nothing and report nothing; otherwise the page is painted again.
            Apply(outcome == InputOutcome.None ? outcome : outcome | InputOutcome.Relaid);
        }
        else if (Interactive is null && Live is not null)
        {
            Live.Repaint();
            _changed = true;
        }
    }

    internal static (MediaFeatures Media, SystemColorPalette? Colors) Describe(SystemAppearance a)
    {
        var dark = a.ColorScheme == OnePlatform.ColorScheme.Dark;
        SystemColorPalette? colors = null;
        var forced = a.ForcedColors;
        if (forced)
        {
            // The engine takes the palette and the scheme from the host; the scheme follows the palette's canvas, as CSS Color Adjust 1 asks.
            if (a.ForcedPalette is { } p)
            {
                dark = Luminance(p.Canvas) < 0.5;
                colors = (dark ? SystemColorPalette.ForcedDark : SystemColorPalette.ForcedLight)
                    .With("Canvas", Argb(p.Canvas))
                    .With("CanvasText", Argb(p.CanvasText))
                    .With("Field", Argb(p.Canvas))
                    .With("FieldText", Argb(p.CanvasText))
                    .With("LinkText", Argb(p.LinkText))
                    .With("ActiveText", Argb(p.LinkText))
                    .With("VisitedText", Argb(p.LinkText))
                    .With("GrayText", Argb(p.GrayText))
                    .With("Highlight", Argb(p.Highlight))
                    .With("SelectedItem", Argb(p.Highlight))
                    .With("HighlightText", Argb(p.HighlightText))
                    .With("SelectedItemText", Argb(p.HighlightText))
                    .With("ButtonFace", Argb(p.ButtonFace))
                    .With("ButtonText", Argb(p.ButtonText))
                    .With("ButtonBorder", Argb(p.ButtonText));
            }
            else
            {
                colors = dark ? SystemColorPalette.ForcedDark : SystemColorPalette.ForcedLight;
            }
        }
        else if (a.AccentColor is { } accent)
        {
            colors = SystemColorPalette.Default
                .With("AccentColor", Argb(accent))
                .With("AccentColorText", Luminance(accent) < 0.5 ? 0xFFFFFFFFu : 0xFF000000u);
        }

        var media = new MediaFeatures
        {
            ColorScheme = dark ? PrefersColorScheme.Dark : PrefersColorScheme.Light,
            ReducedMotion = a.ReducedMotion ? PrefersReduced.Reduce : PrefersReduced.NoPreference,
            ReducedTransparency = a.ReducedTransparency ? PrefersReduced.Reduce : PrefersReduced.NoPreference,
            Contrast = a.Contrast switch
            {
                ContrastPreference.More => PrefersContrast.More,
                ContrastPreference.Less => PrefersContrast.Less,
                ContrastPreference.Custom => PrefersContrast.Custom,
                _ => forced ? PrefersContrast.Custom : PrefersContrast.NoPreference,
            },
            ForcedColors = forced,
            PrimaryPointer = Capability(a.PrimaryPointer),
            AnyPointer = Capability(a.AnyPointer),
            Hover = a.Hover ? HoverCapability.Hover : HoverCapability.None,
            AnyHover = a.AnyHover ? HoverCapability.Hover : HoverCapability.None,
        };
        return (media, colors);
    }

    // A device with a fine pointer reports fine even when it also has a coarse one; the primary pointer is a single value.
    private static PointerCapability Capability(PointerPrecision p) =>
        (p & PointerPrecision.Fine) != 0 ? PointerCapability.Fine : (p & PointerPrecision.Coarse) != 0 ? PointerCapability.Coarse : PointerCapability.None;

    private static uint Argb(SystemColor c) => 0xFF000000u | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;

    // Relative luminance of an sRGB colour (WCAG 2, the usual definition).
    private static double Luminance(SystemColor c)
    {
        static double Lin(byte v)
        {
            var s = v / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }
}
