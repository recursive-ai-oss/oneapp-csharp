namespace OneApp.Rendering;

/// <summary>The writing systems system fallback chooses fonts for.</summary>
internal enum FallbackScript
{
    Other,
    Han,
    Kana,
    Hangul,
    Arabic,
    Hebrew,
    Devanagari,
    Bengali,
    Gurmukhi,
    Gujarati,
    Oriya,
    Tamil,
    Telugu,
    Kannada,
    Malayalam,
    Sinhala,
    Thai,
    Lao,
    Khmer,
    Myanmar,
    Tibetan,
    Georgian,
    Armenian,
    Ethiopic,
    Greek,
    Cyrillic,
    Symbols,
    Math,
    Emoji,
}

/// <summary>
/// Which installed font supplies a character no listed family covers: a script for the code point, a language for Han, then the
/// platform's own fonts for that script in a fixed order. The order is documented in <c>docs/fonts.md</c>.
/// </summary>
internal static class ScriptFallback
{
    /// <summary>The script of a code point, by Unicode block.</summary>
    public static FallbackScript ScriptOf(int cp)
    {
        if (cp >= 0x1F000 && cp <= 0x1FAFF && !(cp >= 0x1F100 && cp <= 0x1F1FF) || cp is 0x2B50 or 0x2B55 or 0x231A or 0x231B or 0x23E9 or 0x23F0 or 0x23F3 || cp is >= 0x1F1E6 and <= 0x1F1FF)
        {
            return FallbackScript.Emoji;
        }

        return cp switch
        {
            >= 0x0370 and <= 0x03FF or >= 0x1F00 and <= 0x1FFF => FallbackScript.Greek,
            >= 0x0400 and <= 0x052F or >= 0x1C80 and <= 0x1C8F or >= 0x2DE0 and <= 0x2DFF or >= 0xA640 and <= 0xA69F => FallbackScript.Cyrillic,
            >= 0x0530 and <= 0x058F or >= 0xFB13 and <= 0xFB17 => FallbackScript.Armenian,
            >= 0x0590 and <= 0x05FF or >= 0xFB1D and <= 0xFB4F => FallbackScript.Hebrew,
            >= 0x0600 and <= 0x06FF or >= 0x0750 and <= 0x077F or >= 0x08A0 and <= 0x08FF or >= 0xFB50 and <= 0xFDFF or >= 0xFE70 and <= 0xFEFF => FallbackScript.Arabic,
            >= 0x0900 and <= 0x097F or >= 0xA8E0 and <= 0xA8FF => FallbackScript.Devanagari,
            >= 0x0980 and <= 0x09FF => FallbackScript.Bengali,
            >= 0x0A00 and <= 0x0A7F => FallbackScript.Gurmukhi,
            >= 0x0A80 and <= 0x0AFF => FallbackScript.Gujarati,
            >= 0x0B00 and <= 0x0B7F => FallbackScript.Oriya,
            >= 0x0B80 and <= 0x0BFF => FallbackScript.Tamil,
            >= 0x0C00 and <= 0x0C7F => FallbackScript.Telugu,
            >= 0x0C80 and <= 0x0CFF => FallbackScript.Kannada,
            >= 0x0D00 and <= 0x0D7F => FallbackScript.Malayalam,
            >= 0x0D80 and <= 0x0DFF => FallbackScript.Sinhala,
            >= 0x0E00 and <= 0x0E7F => FallbackScript.Thai,
            >= 0x0E80 and <= 0x0EFF => FallbackScript.Lao,
            >= 0x0F00 and <= 0x0FFF => FallbackScript.Tibetan,
            >= 0x1000 and <= 0x109F => FallbackScript.Myanmar,
            >= 0x10A0 and <= 0x10FF or >= 0x1C90 and <= 0x1CBF => FallbackScript.Georgian,
            >= 0x1100 and <= 0x11FF or >= 0x3130 and <= 0x318F or >= 0xA960 and <= 0xA97F or >= 0xAC00 and <= 0xD7FF or >= 0xFFA0 and <= 0xFFDC => FallbackScript.Hangul,
            >= 0x1200 and <= 0x139F or >= 0x2D80 and <= 0x2DDF or >= 0xAB00 and <= 0xAB2F => FallbackScript.Ethiopic,
            >= 0x1780 and <= 0x17FF or >= 0x19E0 and <= 0x19FF => FallbackScript.Khmer,
            >= 0x3040 and <= 0x30FF or >= 0x31F0 and <= 0x31FF or >= 0xFF66 and <= 0xFF9F or 0x1B000 or 0x1B001 => FallbackScript.Kana,
            >= 0x2E80 and <= 0x2FDF or >= 0x3000 and <= 0x303F or >= 0x3100 and <= 0x312F or >= 0x3200 and <= 0x4DBF or >= 0x4E00 and <= 0x9FFF or >= 0xF900 and <= 0xFAFF
                or >= 0xFE30 and <= 0xFE4F or >= 0xFF00 and <= 0xFFEF or >= 0x20000 and <= 0x3FFFF => FallbackScript.Han,
            >= 0x2200 and <= 0x22FF or >= 0x27C0 and <= 0x27EF or >= 0x2980 and <= 0x2AFF or >= 0x1D400 and <= 0x1D7FF => FallbackScript.Math,
            >= 0x2190 and <= 0x21FF or >= 0x2300 and <= 0x23FF or >= 0x2400 and <= 0x27BF or >= 0x2800 and <= 0x28FF or >= 0x2B00 and <= 0x2BFF or >= 0x1F100 and <= 0x1F1FF => FallbackScript.Symbols,
            _ => FallbackScript.Other,
        };
    }

    /// <summary>Which language's forms Han characters take: <c>ja</c>, <c>ko</c>, <c>zh-Hans</c>, <c>zh-Hant</c> or <c>zh-HK</c>.</summary>
    /// <param name="language">The element's BCP 47 language tag, or null.</param>
    /// <param name="script">The script of the character; kana implies Japanese and hangul Korean whatever the tag says.</param>
    public static string HanLanguage(string? language, FallbackScript script)
    {
        if (script == FallbackScript.Kana)
        {
            return "ja";
        }

        if (script == FallbackScript.Hangul)
        {
            return "ko";
        }

        var tag = (language ?? string.Empty).Replace('_', '-').ToLowerInvariant();
        if (tag.Length == 0)
        {
            tag = System.Globalization.CultureInfo.CurrentUICulture.Name.ToLowerInvariant();
        }

        var parts = tag.Split('-');
        switch (parts[0])
        {
            case "ja":
                return "ja";
            case "ko":
                return "ko";
            case "zh":
                if (parts.Contains("hk") || parts.Contains("mo"))
                {
                    return "zh-HK";
                }

                if (parts.Contains("hant") || parts.Contains("tw"))
                {
                    return "zh-Hant";
                }

                return "zh-Hans";
            default:
                return "zh-Hans";
        }
    }

    /// <summary>
    /// The installed families to try, in order, for a script (and for Han, a language). Names of the running platform come first, then the
    /// other platforms' (a font folder copied from elsewhere still works), then the free families found on Linux and Android.
    /// </summary>
    public static IReadOnlyList<string> Families(FallbackScript script, string? hanLanguage)
    {
        var list = new List<string>();
        void Add(params string[] names) => list.AddRange(names);

        string[] win, mac, unix;
        switch (script)
        {
            case FallbackScript.Han or FallbackScript.Kana or FallbackScript.Hangul:
                (win, mac, unix) = hanLanguage switch
                {
                    "ja" => (
                        new[] { "Yu Gothic UI", "Yu Gothic", "Meiryo UI", "Meiryo", "MS UI Gothic", "MS Gothic" },
                        new[] { "Hiragino Sans", "Hiragino Kaku Gothic ProN", "Osaka" },
                        new[] { "Noto Sans CJK JP", "Noto Sans JP", "Source Han Sans JP", "IPAexGothic", "IPAPGothic", "TakaoPGothic", "VL PGothic", "Noto Serif CJK JP" }),
                    "ko" => (
                        new[] { "Malgun Gothic", "Gulim" },
                        new[] { "Apple SD Gothic Neo", "AppleGothic" },
                        new[] { "Noto Sans CJK KR", "Noto Sans KR", "Source Han Sans KR", "NanumGothic", "UnDotum", "Noto Serif CJK KR" }),
                    "zh-Hant" => (
                        new[] { "Microsoft JhengHei UI", "Microsoft JhengHei", "PMingLiU" },
                        new[] { "PingFang TC", "Heiti TC", "STHeiti" },
                        new[] { "Noto Sans CJK TC", "Noto Sans TC", "Source Han Sans TC", "AR PL UMing TW", "Noto Serif CJK TC" }),
                    "zh-HK" => (
                        new[] { "Microsoft JhengHei UI", "Microsoft JhengHei", "PMingLiU" },
                        new[] { "PingFang HK", "PingFang TC", "Heiti TC" },
                        new[] { "Noto Sans CJK HK", "Noto Sans HK", "Noto Sans CJK TC", "Source Han Sans HK", "Noto Serif CJK HK" }),
                    _ => (
                        new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimSun", "DengXian" },
                        new[] { "PingFang SC", "Heiti SC", "STHeiti" },
                        new[] { "Noto Sans CJK SC", "Noto Sans SC", "Source Han Sans SC", "WenQuanYi Zen Hei", "WenQuanYi Micro Hei", "Noto Serif CJK SC", "Droid Sans Fallback" }),
                };
                break;
            case FallbackScript.Arabic:
                (win, mac, unix) = (["Segoe UI", "Tahoma", "Arial", "Times New Roman"], ["Geeza Pro", "Al Bayan", "Arial"], ["Noto Sans Arabic", "Noto Naskh Arabic", "Noto Kufi Arabic", "Amiri", "DejaVu Sans", "KacstOne"]);
                break;
            case FallbackScript.Hebrew:
                (win, mac, unix) = (["Segoe UI", "Arial", "Times New Roman"], ["Arial Hebrew", "Lucida Grande", "Arial"], ["Noto Sans Hebrew", "DejaVu Sans", "Liberation Sans"]);
                break;
            case FallbackScript.Devanagari: (win, mac, unix) = IndicNames("Mangal", "Devanagari", "Kohinoor Devanagari"); break;
            case FallbackScript.Bengali: (win, mac, unix) = IndicNames("Vrinda", "Bengali", "Kohinoor Bangla", "Bangla Sangam MN"); break;
            case FallbackScript.Gurmukhi: (win, mac, unix) = IndicNames("Raavi", "Gurmukhi", "Gurmukhi Sangam MN"); break;
            case FallbackScript.Gujarati: (win, mac, unix) = IndicNames("Shruti", "Gujarati", "Gujarati Sangam MN"); break;
            case FallbackScript.Oriya: (win, mac, unix) = IndicNames("Kalinga", "Oriya", "Oriya Sangam MN"); break;
            case FallbackScript.Tamil: (win, mac, unix) = IndicNames("Latha", "Tamil", "Tamil Sangam MN"); break;
            case FallbackScript.Telugu: (win, mac, unix) = IndicNames("Gautami", "Telugu", "Telugu Sangam MN"); break;
            case FallbackScript.Kannada: (win, mac, unix) = IndicNames("Tunga", "Kannada", "Kannada Sangam MN"); break;
            case FallbackScript.Malayalam: (win, mac, unix) = IndicNames("Kartika", "Malayalam", "Malayalam Sangam MN"); break;
            case FallbackScript.Sinhala: (win, mac, unix) = IndicNames("Iskoola Pota", "Sinhala", "Sinhala Sangam MN"); break;
            case FallbackScript.Thai:
                (win, mac, unix) = (["Leelawadee UI", "Leelawadee", "Tahoma"], ["Thonburi", "Ayuthaya"], ["Noto Sans Thai", "Noto Serif Thai", "Loma", "Garuda", "Norasi", "Waree", "Tlwg Typo"]);
                break;
            case FallbackScript.Lao:
                (win, mac, unix) = (["Leelawadee UI", "DokChampa"], ["Lao Sangam MN"], ["Noto Sans Lao", "Noto Serif Lao"]);
                break;
            case FallbackScript.Khmer:
                (win, mac, unix) = (["Leelawadee UI", "Khmer UI", "DaunPenh"], ["Khmer Sangam MN"], ["Noto Sans Khmer", "Noto Serif Khmer"]);
                break;
            case FallbackScript.Myanmar:
                (win, mac, unix) = (["Myanmar Text"], ["Myanmar Sangam MN", "Myanmar MN"], ["Noto Sans Myanmar", "Padauk"]);
                break;
            case FallbackScript.Tibetan:
                (win, mac, unix) = (["Microsoft Himalaya"], ["Kailasa"], ["Noto Serif Tibetan", "Noto Sans Tibetan", "Jomolhari"]);
                break;
            case FallbackScript.Georgian:
                (win, mac, unix) = (["Sylfaen", "Segoe UI"], ["Helvetica Neue", "Arial"], ["Noto Sans Georgian", "DejaVu Sans"]);
                break;
            case FallbackScript.Armenian:
                (win, mac, unix) = (["Sylfaen", "Segoe UI"], ["Mshtakan", "Helvetica Neue"], ["Noto Sans Armenian", "DejaVu Sans"]);
                break;
            case FallbackScript.Ethiopic:
                (win, mac, unix) = (["Nyala", "Ebrima"], ["Kefa"], ["Noto Sans Ethiopic", "Abyssinica SIL"]);
                break;
            case FallbackScript.Greek or FallbackScript.Cyrillic:
                (win, mac, unix) = (["Segoe UI", "Arial", "Times New Roman"], ["Helvetica Neue", "Arial"], ["Noto Sans", "DejaVu Sans", "Liberation Sans"]);
                break;
            case FallbackScript.Math:
                (win, mac, unix) = (["Cambria Math", "Segoe UI Symbol"], ["STIX Two Math", "STIXGeneral", "Apple Symbols"], ["Noto Sans Math", "STIX Two Math", "STIXGeneral", "DejaVu Sans", "Noto Sans Symbols 2", "Noto Sans Symbols2"]);
                break;
            case FallbackScript.Symbols:
                (win, mac, unix) = (["Segoe UI Symbol", "Segoe UI Emoji", "Cambria Math"], ["Apple Symbols", "Menlo", "Apple Color Emoji"], ["Noto Sans Symbols", "Noto Sans Symbols 2", "Noto Sans Symbols2", "DejaVu Sans", "OpenSymbol"]);
                break;
            case FallbackScript.Emoji:
                (win, mac, unix) = (["Segoe UI Emoji"], ["Apple Color Emoji"], ["Noto Color Emoji", "Twemoji Mozilla", "Twitter Color Emoji", "EmojiOne Color", "Noto Emoji", "Noto Sans Symbols 2", "Noto Sans Symbols2"]);
                break;
            default:
                (win, mac, unix) = (["Segoe UI", "Arial"], ["Helvetica Neue", "Arial"], ["Noto Sans", "DejaVu Sans", "Liberation Sans"]);
                break;
        }

        if (OperatingSystem.IsWindows())
        {
            Add(win);
            Add(mac);
            Add(unix);
        }
        else if (OperatingSystem.IsMacOS() || OperatingSystem.IsIOS())
        {
            Add(mac);
            Add(win);
            Add(unix);
        }
        else
        {
            Add(unix);
            Add(mac);
            Add(win);
        }

        return list;
    }

    private static (string[] Win, string[] Mac, string[] Unix) IndicNames(string windows, string script, string? macFirst = null, string? macSecond = null)
    {
        var mac = new List<string>();
        if (macFirst is not null)
        {
            mac.Add(macFirst);
        }

        mac.Add(macSecond ?? (script + " Sangam MN"));
        return (["Nirmala UI", windows], [.. mac], ["Noto Sans " + script, "Noto Serif " + script, "Lohit " + script, "Mukta"]);
    }

    /// <summary>The OS/2 <c>ulUnicodeRange</c> bit a code point belongs to, or -1 when this table has no entry for it.</summary>
    public static int UnicodeRangeBit(int cp)
    {
        if (cp > 0xFFFF)
        {
            return cp switch
            {
                >= 0x1D400 and <= 0x1D7FF => 89,
                >= 0x1D100 and <= 0x1D1FF => 88,
                _ => 57,
            };
        }

        return cp switch
        {
            <= 0x7F => 0,
            <= 0xFF => 1,
            <= 0x17F => 2,
            <= 0x24F => 3,
            <= 0x2AF => 4,
            <= 0x2FF => 5,
            <= 0x36F => 6,
            <= 0x3FF => 7,
            <= 0x52F => 9,
            <= 0x58F => 10,
            <= 0x5FF => 11,
            <= 0x6FF => 13,
            >= 0x700 and <= 0x74F => 71,
            >= 0x780 and <= 0x7BF => 72,
            >= 0x7C0 and <= 0x7FF => 14,
            >= 0x900 and <= 0x97F => 15,
            >= 0x980 and <= 0x9FF => 16,
            >= 0xA00 and <= 0xA7F => 17,
            >= 0xA80 and <= 0xAFF => 18,
            >= 0xB00 and <= 0xB7F => 19,
            >= 0xB80 and <= 0xBFF => 20,
            >= 0xC00 and <= 0xC7F => 21,
            >= 0xC80 and <= 0xCFF => 22,
            >= 0xD00 and <= 0xD7F => 23,
            >= 0xD80 and <= 0xDFF => 73,
            >= 0xE00 and <= 0xE7F => 24,
            >= 0xE80 and <= 0xEFF => 25,
            >= 0xF00 and <= 0xFFF => 70,
            >= 0x1000 and <= 0x109F => 74,
            >= 0x10A0 and <= 0x10FF => 26,
            >= 0x1100 and <= 0x11FF => 28,
            >= 0x1200 and <= 0x139F => 75,
            >= 0x1780 and <= 0x17FF => 80,
            >= 0x1E00 and <= 0x1EFF => 29,
            >= 0x1F00 and <= 0x1FFF => 30,
            >= 0x2000 and <= 0x206F => 31,
            >= 0x2070 and <= 0x209F => 32,
            >= 0x20A0 and <= 0x20CF => 33,
            >= 0x2100 and <= 0x214F => 35,
            >= 0x2150 and <= 0x218F => 36,
            >= 0x2190 and <= 0x21FF => 37,
            >= 0x2200 and <= 0x22FF => 38,
            >= 0x2300 and <= 0x23FF => 39,
            >= 0x2460 and <= 0x24FF => 42,
            >= 0x2500 and <= 0x257F => 43,
            >= 0x2580 and <= 0x259F => 44,
            >= 0x25A0 and <= 0x25FF => 45,
            >= 0x2600 and <= 0x26FF => 46,
            >= 0x2700 and <= 0x27BF => 47,
            >= 0x2800 and <= 0x28FF => 82,
            >= 0x3000 and <= 0x303F => 48,
            >= 0x3040 and <= 0x309F => 49,
            >= 0x30A0 and <= 0x30FF => 50,
            >= 0x3100 and <= 0x312F => 51,
            >= 0x3130 and <= 0x318F => 52,
            >= 0x3200 and <= 0x32FF => 54,
            >= 0x3300 and <= 0x33FF => 55,
            >= 0x3400 and <= 0x4DBF => 59,
            >= 0x4E00 and <= 0x9FFF => 59,
            >= 0xAC00 and <= 0xD7AF => 56,
            >= 0xE000 and <= 0xF8FF => 60,
            >= 0xF900 and <= 0xFAFF => 61,
            >= 0xFB00 and <= 0xFB4F => 62,
            >= 0xFB50 and <= 0xFDFF => 63,
            >= 0xFE70 and <= 0xFEFF => 67,
            >= 0xFF00 and <= 0xFFEF => 68,
            _ => -1,
        };
    }
}
