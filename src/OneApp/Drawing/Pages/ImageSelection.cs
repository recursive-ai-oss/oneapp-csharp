using System.Globalization;

namespace OneApp.Rendering;

/// <summary>A <c>source</c> element before an <c>img</c> inside a <c>picture</c>.</summary>
internal readonly record struct PictureSource(string? Type, string? Media, string? Srcset, string? Sizes);

/// <summary>What an <c>img</c> says about its picture.</summary>
internal readonly record struct ImageCandidates(string? Src, string? Srcset, string? Sizes, IReadOnlyList<PictureSource>? Sources);

/// <summary>The image chosen for an <c>img</c>: its address and the density the file is made for (2 for a <c>2x</c> picture).</summary>
internal readonly record struct ChosenImage(string Url, double Density);

/// <summary>
/// Picks the picture an <c>img</c> shows from <c>src</c>, <c>srcset</c>, <c>sizes</c> and the <c>source</c> elements of a <c>picture</c>, following HTML
/// "update the image data" and "select an image source from a source set": the lowest density that is at least the screen's, else the highest.
/// Media conditions understand width, height, orientation and resolution; one this does not know is false.
/// </summary>
internal static class ImageSelection
{
    // What the app can decode; a source whose type is something else (AVIF) is skipped, as a browser skips a type it does not support.
    private static readonly string[] SupportedTypes =
        ["image/png", "image/jpeg", "image/jpg", "image/webp", "image/gif", "image/bmp", "image/svg+xml", "image/x-icon", "image/vnd.microsoft.icon"];

    /// <summary>The picture to show, or null when the element names none.</summary>
    /// <param name="element">What the element says.</param>
    /// <param name="viewportWidth">The viewport in CSS px, for <c>sizes</c> and media conditions.</param>
    /// <param name="viewportHeight">The viewport height in CSS px.</param>
    /// <param name="density">The screen's device pixel ratio.</param>
    public static ChosenImage? Choose(in ImageCandidates element, double viewportWidth, double viewportHeight, double density)
    {
        if (element.Sources is { } sources)
        {
            foreach (var s in sources)
            {
                if (string.IsNullOrWhiteSpace(s.Srcset) || !TypeSupported(s.Type) || !MediaMatches(s.Media, viewportWidth, viewportHeight, density))
                {
                    continue;
                }

                if (Pick(s.Srcset, null, s.Sizes, viewportWidth, viewportHeight, density) is { } fromSource)
                {
                    return fromSource;
                }
            }
        }

        return Pick(element.Srcset, element.Src, element.Sizes, viewportWidth, viewportHeight, density);
    }

    private static ChosenImage? Pick(string? srcset, string? src, string? sizes, double vw, double vh, double dpr)
    {
        src = src?.Trim();
        var candidates = ParseSrcset(srcset);
        if (candidates.Count == 0)
        {
            return string.IsNullOrEmpty(src) ? null : new ChosenImage(src, 1);
        }

        var hasWidth = candidates.Exists(c => c.Width > 0);
        var sourceSize = hasWidth ? SourceSize(sizes, vw, vh, dpr) : 0;
        var list = new List<ChosenImage>(candidates.Count + 1);
        foreach (var c in candidates)
        {
            var d = c.Width > 0 ? c.Width / sourceSize : c.Density;
            if (d > 0 && double.IsFinite(d))
            {
                list.Add(new ChosenImage(c.Url, d));
            }
        }

        if (!string.IsNullOrEmpty(src) && !hasWidth && !list.Exists(c => c.Density == 1))
        {
            list.Add(new ChosenImage(src, 1));
        }

        if (list.Count == 0)
        {
            return string.IsNullOrEmpty(src) ? null : new ChosenImage(src, 1);
        }

        list.Sort((a, b) => a.Density.CompareTo(b.Density));
        foreach (var c in list)
        {
            if (c.Density >= dpr)
            {
                return c;
            }
        }

        return list[^1];
    }

    private readonly record struct Candidate(string Url, double Density, double Width);

    private static List<Candidate> ParseSrcset(string? text)
    {
        List<Candidate> result = [];
        if (string.IsNullOrWhiteSpace(text))
        {
            return result;
        }

        var i = 0;
        while (i < text.Length && result.Count < 256)
        {
            while (i < text.Length && (char.IsWhiteSpace(text[i]) || text[i] == ','))
            {
                i++;
            }

            if (i >= text.Length)
            {
                break;
            }

            var start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            var url = text[start..i];
            string descriptors;
            if (url[^1] == ',')
            {
                url = url.TrimEnd(',');
                descriptors = "";
            }
            else
            {
                var d = i;
                var depth = 0;
                while (i < text.Length && !(text[i] == ',' && depth == 0))
                {
                    depth += text[i] == '(' ? 1 : text[i] == ')' && depth > 0 ? -1 : 0;
                    i++;
                }

                descriptors = text[d..i];
            }

            if (url.Length > 0 && TryDescriptors(descriptors, out var density, out var width))
            {
                result.Add(new Candidate(url, density, width));
            }
        }

        return result;
    }

    private static bool TryDescriptors(string text, out double density, out double width)
    {
        density = 1;
        width = 0;
        var seenW = false;
        var seenX = false;
        foreach (var token in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var unit = token[^1];
            var number = token[..^1];
            if (unit == 'w' && !seenW && !seenX && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var w) && w > 0)
            {
                width = w;
                seenW = true;
            }
            else if (unit == 'x' && !seenX && !seenW && double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && x > 0 && double.IsFinite(x))
            {
                density = x;
                seenX = true;
            }
            else if (unit == 'h')
            {
                // A future-compatible height descriptor: ignored.
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>HTML "parse a sizes attribute": the first entry whose condition holds gives the slot width in CSS px; 100vw when none does.</summary>
    internal static double SourceSize(string? sizes, double vw, double vh, double dpr)
    {
        if (!string.IsNullOrWhiteSpace(sizes))
        {
            foreach (var entry in SplitTop(sizes, ','))
            {
                var e = entry.Trim();
                var split = LastLengthStart(e);
                if (split < 0)
                {
                    continue;
                }

                var condition = e[..split].Trim();
                if (TryLength(e[split..].Trim(), vw, vh, out var px) && px >= 0 && (condition.Length == 0 || Condition(condition, vw, vh, dpr)))
                {
                    return px > 0 ? px : vw;
                }
            }
        }

        return vw > 0 ? vw : 1;
    }

    // The value is the last whitespace-separated token outside parentheses; what comes before is the media condition.
    private static int LastLengthStart(string e)
    {
        var depth = 0;
        for (var i = e.Length - 1; i >= 0; i--)
        {
            depth += e[i] == ')' ? 1 : e[i] == '(' ? -1 : 0;
            if (depth == 0 && char.IsWhiteSpace(e[i]))
            {
                return i + 1;
            }
        }

        return 0;
    }

    private static bool TryLength(string text, double vw, double vh, out double px)
    {
        px = 0;
        var i = 0;
        while (i < text.Length && (char.IsAsciiDigit(text[i]) || text[i] is '.' or '-' or '+'))
        {
            i++;
        }

        if (i == 0 || !double.TryParse(text.AsSpan(0, i), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) || !double.IsFinite(n))
        {
            return false;
        }

        var unit = text[i..].Trim().ToLowerInvariant();
        double? scale = unit switch
        {
            "px" or "" when n == 0 || unit == "px" => 1,
            "em" or "rem" => 16,
            "vw" => vw / 100,
            "vh" => vh / 100,
            "vmin" => Math.Min(vw, vh) / 100,
            "vmax" => Math.Max(vw, vh) / 100,
            "pt" => 96.0 / 72,
            "cm" => 96 / 2.54,
            "mm" => 96 / 25.4,
            "in" => 96,
            _ => null,
        };
        if (scale is null)
        {
            return false;
        }

        px = n * scale.Value;
        return true;
    }

    private static bool TypeSupported(string? type)
    {
        if (string.IsNullOrWhiteSpace(type))
        {
            return true;
        }

        var t = type.Trim().ToLowerInvariant();
        return Array.IndexOf(SupportedTypes, t) >= 0;
    }

    /// <summary>A <c>media</c> attribute: a comma-separated list of queries; empty matches.</summary>
    internal static bool MediaMatches(string? media, double vw, double vh, double dpr)
    {
        if (string.IsNullOrWhiteSpace(media))
        {
            return true;
        }

        foreach (var query in SplitTop(media, ','))
        {
            var q = query.Trim();
            var negate = false;
            if (q.StartsWith("not ", StringComparison.OrdinalIgnoreCase))
            {
                negate = true;
                q = q[4..].TrimStart();
            }
            else if (q.StartsWith("only ", StringComparison.OrdinalIgnoreCase))
            {
                q = q[5..].TrimStart();
            }

            var typeOk = true;
            foreach (var type in new[] { "all", "screen", "print" })
            {
                if (q.StartsWith(type, StringComparison.OrdinalIgnoreCase) && (q.Length == type.Length || char.IsWhiteSpace(q[type.Length])))
                {
                    typeOk = type != "print";
                    q = q[type.Length..].TrimStart();
                    if (q.StartsWith("and ", StringComparison.OrdinalIgnoreCase))
                    {
                        q = q[4..].TrimStart();
                    }

                    break;
                }
            }

            var holds = typeOk && (q.Length == 0 || Condition(q, vw, vh, dpr));
            if (holds != negate)
            {
                return true;
            }
        }

        return false;
    }

    // condition = [not] term (("and" | "or") term)*; term = "(" feature | condition ")"
    private static bool Condition(string text, double vw, double vh, double dpr)
    {
        var t = text.Trim();
        if (t.StartsWith("not ", StringComparison.OrdinalIgnoreCase))
        {
            return !Condition(t[4..], vw, vh, dpr);
        }

        var parts = SplitWords(t);
        if (parts.Count == 0)
        {
            return false;
        }

        var result = Term(parts[0], vw, vh, dpr);
        for (var i = 1; i + 1 < parts.Count; i += 2)
        {
            var next = Term(parts[i + 1], vw, vh, dpr);
            result = parts[i].Equals("and", StringComparison.OrdinalIgnoreCase) ? result && next
                : parts[i].Equals("or", StringComparison.OrdinalIgnoreCase) ? result || next
                : false;
        }

        return result;
    }

    private static bool Term(string term, double vw, double vh, double dpr)
    {
        var t = term.Trim();
        if (t.Length < 2 || t[0] != '(' || t[^1] != ')')
        {
            return false;
        }

        var inner = t[1..^1].Trim();
        if (inner.StartsWith('(') || inner.StartsWith("not ", StringComparison.OrdinalIgnoreCase))
        {
            return Condition(inner, vw, vh, dpr);
        }

        return Feature(inner, vw, vh, dpr);
    }

    private static bool Feature(string f, double vw, double vh, double dpr)
    {
        // Range syntax: width >= 600px.
        foreach (var op in new[] { ">=", "<=", ">", "<", "=" })
        {
            var at = f.IndexOf(op, StringComparison.Ordinal);
            if (at > 0)
            {
                var name = f[..at].Trim().ToLowerInvariant();
                return Compare(name, op, f[(at + op.Length)..].Trim(), vw, vh, dpr);
            }
        }

        var colon = f.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0)
        {
            var bare = f.Trim().ToLowerInvariant();
            return bare is "width" or "height";
        }

        var feature = f[..colon].Trim().ToLowerInvariant();
        var value = f[(colon + 1)..].Trim();
        if (feature == "orientation")
        {
            return value.Equals(vh >= vw ? "portrait" : "landscape", StringComparison.OrdinalIgnoreCase);
        }

        if (feature.StartsWith("min-", StringComparison.Ordinal))
        {
            return Compare(feature[4..], ">=", value, vw, vh, dpr);
        }

        if (feature.StartsWith("max-", StringComparison.Ordinal))
        {
            return Compare(feature[4..], "<=", value, vw, vh, dpr);
        }

        return Compare(feature, "=", value, vw, vh, dpr);
    }

    private static bool Compare(string name, string op, string value, double vw, double vh, double dpr)
    {
        double actual;
        double wanted;
        switch (name)
        {
            case "width":
            case "device-width":
                actual = vw;
                if (!TryLength(value, vw, vh, out wanted))
                {
                    return false;
                }

                break;
            case "height":
            case "device-height":
                actual = vh;
                if (!TryLength(value, vw, vh, out wanted))
                {
                    return false;
                }

                break;
            case "resolution":
            case "-webkit-device-pixel-ratio":
            case "device-pixel-ratio":
                actual = dpr;
                if (!TryResolution(value, name != "resolution", out wanted))
                {
                    return false;
                }

                break;
            default:
                return false;
        }

        return op switch
        {
            ">=" => actual >= wanted,
            "<=" => actual <= wanted,
            ">" => actual > wanted,
            "<" => actual < wanted,
            _ => Math.Abs(actual - wanted) < 1e-9,
        };
    }

    private static bool TryResolution(string value, bool plainNumber, out double dppx)
    {
        dppx = 0;
        var v = value.Trim().ToLowerInvariant();
        var unit = 1.0;
        if (v.EndsWith("dppx", StringComparison.Ordinal))
        {
            v = v[..^4];
        }
        else if (v.EndsWith('x'))
        {
            v = v[..^1];
        }
        else if (v.EndsWith("dpi", StringComparison.Ordinal))
        {
            v = v[..^3];
            unit = 1 / 96.0;
        }
        else if (v.EndsWith("dpcm", StringComparison.Ordinal))
        {
            v = v[..^4];
            unit = 2.54 / 96;
        }
        else if (!plainNumber)
        {
            return false;
        }

        if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) || !double.IsFinite(n))
        {
            return false;
        }

        dppx = n * unit;
        return true;
    }

    // Splits at a separator outside parentheses.
    private static List<string> SplitTop(string text, char separator)
    {
        List<string> parts = [];
        var depth = 0;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            depth += text[i] == '(' ? 1 : text[i] == ')' && depth > 0 ? -1 : 0;
            if (text[i] == separator && depth == 0)
            {
                parts.Add(text[start..i]);
                start = i + 1;
            }
        }

        parts.Add(text[start..]);
        return parts;
    }

    // Whitespace-separated words, keeping a parenthesised group whole.
    private static List<string> SplitWords(string text)
    {
        List<string> words = [];
        var depth = 0;
        var start = -1;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (start < 0 && !char.IsWhiteSpace(c))
            {
                start = i;
            }

            depth += c == '(' ? 1 : c == ')' && depth > 0 ? -1 : 0;
            if (start >= 0 && depth == 0 && (i + 1 == text.Length || char.IsWhiteSpace(text[i + 1]) || (c == ')' && text[i + 1] == '(')))
            {
                words.Add(text[start..(i + 1)]);
                start = -1;
            }
        }

        return words;
    }
}
