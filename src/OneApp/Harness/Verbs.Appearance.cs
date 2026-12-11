using OnePlatform;

namespace OneApp.Harness;

// The system's appearance as the app sees it, and a way to change it for a test without touching the machine's settings.
internal sealed partial class Verbs
{
    private Verb AppearanceVerb => new("appearance",
        "Reads, and with arguments changes, the appearance the app sees. Changes go through the platform's appearance override, so nothing on the machine changes: "
        + "'colorScheme' (light|dark), 'reducedMotion', 'reducedTransparency', 'forcedColors' (booleans), 'contrast' (none|more|less|custom), 'textScale' (number, 1 = normal), "
        + "'pointer' (fine|coarse|none, sets pointer and any-pointer), 'hover' (boolean, sets hover and any-hover), 'anyPointer' (none|fine|coarse|both) and 'anyHover' (boolean), which are applied after those two and set any-pointer and any-hover alone (a desktop with a touchscreen: pointer fine, anyPointer both), 'accentColor' (#rrggbb, the AccentColor system colour; empty clears it), 'reset' (true: follow the system again). "
        + "'appColorScheme' (system|light|dark) sets the app's own choice, as AppHost.ColorScheme does; 'windowColorScheme' sets the addressed window's. "
        + "Returns {system, window, media, textZoom, source}: the system's values (with any override), what the window shows after the app's and window's choices, "
        + "and the media features the page answers its @media rules with right now.",
        Schema(Props(
            OneOf("colorScheme", "The system's colour scheme.", "light", "dark"),
            Prop("reducedMotion", "boolean", "The system's reduced-motion setting."),
            Prop("reducedTransparency", "boolean", "The system's reduced-transparency setting."),
            Prop("forcedColors", "boolean", "Forced colours (high-contrast mode) on or off."),
            OneOf("contrast", "The system's contrast preference.", "none", "more", "less", "custom"),
            Prop("textScale", "number", "The system's text scale; 1 is normal."),
            OneOf("pointer", "The primary pointer: fine (mouse), coarse (finger), none.", "fine", "coarse", "none"),
            Prop("hover", "boolean", "Whether the primary pointer can hover."),
            OneOf("anyPointer", "What any attached pointing device is, apart from the primary one: none, fine, coarse or both.", "none", "fine", "coarse", "both"),
            Prop("anyHover", "boolean", "Whether any attached pointing device can hover."),
            Prop("accentColor", "string", "The system's accent colour as #rrggbb; an empty string clears it."),
            Prop("reset", "boolean", "True to drop every override and follow the system."),
            OneOf("appColorScheme", "The app's own colour scheme choice.", "system", "light", "dark"),
            OneOf("windowColorScheme", "The addressed window's own colour scheme choice.", "system", "light", "dark"))),
        true,
        a =>
        {
            var platform = _host.Platform;
            var changed = false;
            if (a.Bool("reset") == true)
            {
                platform.OverrideAppearance(null);
                changed = true;
            }

            var next = platform.Appearance;
            var edited = false;
            if (a.Choice("colorScheme", "light", "dark") is { } scheme)
            {
                next = next with { ColorScheme = scheme == "dark" ? OnePlatform.ColorScheme.Dark : OnePlatform.ColorScheme.Light };
                edited = true;
            }

            if (a.Bool("reducedMotion") is { } motion)
            {
                next = next with { ReducedMotion = motion };
                edited = true;
            }

            if (a.Bool("reducedTransparency") is { } transparency)
            {
                next = next with { ReducedTransparency = transparency };
                edited = true;
            }

            if (a.Bool("forcedColors") is { } forced)
            {
                next = next with { ForcedColors = forced };
                edited = true;
            }

            if (a.Choice("contrast", "none", "more", "less", "custom") is { } contrast)
            {
                next = next with { Contrast = contrast switch { "more" => ContrastPreference.More, "less" => ContrastPreference.Less, "custom" => ContrastPreference.Custom, _ => ContrastPreference.NoPreference } };
                edited = true;
            }

            if (a.Number("textScale") is { } textScale)
            {
                if (!double.IsFinite(textScale) || textScale <= 0)
                {
                    throw HarnessException.Invalid("'appearance': 'textScale' must be a positive number.");
                }

                next = next with { TextScale = textScale };
                edited = true;
            }

            if (a.Choice("pointer", "fine", "coarse", "none") is { } pointer)
            {
                var precision = pointer switch { "coarse" => PointerPrecision.Coarse, "none" => PointerPrecision.None, _ => PointerPrecision.Fine };
                next = next with { PrimaryPointer = precision, AnyPointer = precision };
                edited = true;
            }

            if (a.Bool("hover") is { } hover)
            {
                next = next with { Hover = hover, AnyHover = hover };
                edited = true;
            }

            if (a.Choice("anyPointer", "none", "fine", "coarse", "both") is { } anyPointer)
            {
                var any = anyPointer switch { "coarse" => PointerPrecision.Coarse, "fine" => PointerPrecision.Fine, "both" => PointerPrecision.Fine | PointerPrecision.Coarse, _ => PointerPrecision.None };
                next = next with { AnyPointer = any };
                edited = true;
            }

            if (a.Bool("anyHover") is { } anyHover)
            {
                next = next with { AnyHover = anyHover };
                edited = true;
            }

            if (a.String("accentColor") is { } accent)
            {
                if (accent.Length == 0)
                {
                    next = next with { AccentColor = null };
                }
                else if (SystemColor.TryParse(accent, out var color))
                {
                    next = next with { AccentColor = color };
                }
                else
                {
                    throw HarnessException.Invalid("'appearance': 'accentColor' must be #rrggbb.");
                }

                edited = true;
            }

            if (edited)
            {
                platform.OverrideAppearance(next);
                changed = true;
            }

            if (a.Choice("appColorScheme", "system", "light", "dark") is { } app)
            {
                _host.ColorScheme = ParseScheme(app);
            }

            if (a.Choice("windowColorScheme", "system", "light", "dark") is { } window)
            {
                W.ColorScheme = ParseScheme(window);
            }

            if (changed)
            {
                // The change event is also queued; following now lets this reply show the page that results, and the event then finds nothing left to do.
                _host.FollowAppearance(raise: true);
            }

            W.EnsurePage();
            return new VerbResult(AppearanceJson(platform));
        });

    private static ColorSchemePreference ParseScheme(string word) => word switch { "light" => ColorSchemePreference.Light, "dark" => ColorSchemePreference.Dark, _ => ColorSchemePreference.System };

    private string AppearanceJson(PlatformApp platform)
    {
        using var o = new JsonOut();
        var w = o.Writer;
        w.WriteStartObject();
        w.WritePropertyName("system");
        WriteAppearance(w, platform.Appearance);
        w.WritePropertyName("window");
        WriteAppearance(w, W.Appearance);
        w.WriteString("appColorScheme", Word(_host.ColorScheme));
        w.WriteString("windowColorScheme", Word(W.ColorScheme));
        w.WriteNumber("textZoom", W.TextZoom);
        var source = platform.AppearanceSource;
        w.WriteStartObject("source");
        w.WriteString("name", source.Source);
        w.WriteBoolean("live", source.IsLive);
        w.WriteString("reason", source.Reason);
        w.WriteEndObject();
        w.WritePropertyName("media");
        if (W.Page is { } page)
        {
            var m = page.MediaEnvironment;
            w.WriteStartObject();
            w.WriteString("prefersColorScheme", m.ColorScheme.ToString().ToLowerInvariant());
            w.WriteString("prefersReducedMotion", m.ReducedMotion.ToString().ToLowerInvariant());
            w.WriteString("prefersReducedTransparency", m.ReducedTransparency.ToString().ToLowerInvariant());
            w.WriteString("prefersContrast", m.Contrast.ToString().ToLowerInvariant());
            w.WriteBoolean("forcedColors", m.ForcedColors);
            w.WriteString("pointer", m.PrimaryPointer.ToString().ToLowerInvariant());
            w.WriteString("anyPointer", m.AnyPointer.ToString().ToLowerInvariant());
            w.WriteString("hover", m.Hover.ToString().ToLowerInvariant());
            w.WriteString("anyHover", m.AnyHover.ToString().ToLowerInvariant());
            w.WriteNumber("width", m.Width);
            w.WriteNumber("height", m.Height);
            w.WriteNumber("resolution", m.DevicePixelRatio);
            w.WriteEndObject();
        }
        else
        {
            w.WriteNullValue();
        }

        w.WriteEndObject();
        return o.Finish();
    }

    // The verb's own words, which 'anyPointer' accepts back: a device set with both kinds is "both".
    private static string PointerNames(PointerPrecision p) => p switch
    {
        PointerPrecision.None => "none",
        PointerPrecision.Coarse => "coarse",
        PointerPrecision.Fine => "fine",
        _ => "both",
    };

    private static string Word(ColorSchemePreference p) => p.ToString().ToLowerInvariant();

    private static void WriteAppearance(System.Text.Json.Utf8JsonWriter w, SystemAppearance a)
    {
        w.WriteStartObject();
        w.WriteString("colorScheme", a.ColorScheme.ToString().ToLowerInvariant());
        w.WriteBoolean("reducedMotion", a.ReducedMotion);
        w.WriteBoolean("reducedTransparency", a.ReducedTransparency);
        w.WriteString("contrast", a.Contrast.ToString());
        w.WriteBoolean("forcedColors", a.ForcedColors);
        w.WriteString("accentColor", a.AccentColor?.ToHex());
        w.WriteNumber("textScale", a.TextScale);
        w.WriteString("pointer", a.PrimaryPointer.ToString().ToLowerInvariant());
        w.WriteString("anyPointer", PointerNames(a.AnyPointer));
        w.WriteBoolean("hover", a.Hover);
        w.WriteBoolean("anyHover", a.AnyHover);
        w.WriteEndObject();
    }
}
