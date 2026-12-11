namespace OneApp.Localization;

/// <summary>The writing direction of a language, for the <c>dir</c> attribute and mirrored layouts.</summary>
public static class TextDirection
{
    private static readonly HashSet<string> RtlLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        "ar", "arc", "ckb", "dv", "fa", "he", "iw", "ks", "ps", "sd", "syr", "ug", "ur", "yi",
    };

    private static readonly HashSet<string> RtlScripts = new(StringComparer.OrdinalIgnoreCase)
    {
        "Arab", "Hebr", "Thaa", "Syrc", "Nkoo", "Adlm", "Rohg", "Mand", "Samr",
    };

    /// <summary>Whether text in this language runs right to left.</summary>
    /// <param name="cultureName">A BCP 47 tag such as <c>ar</c>, <c>he-IL</c> or <c>pa-Arab</c>. An empty or unknown tag is left to right.</param>
    /// <returns>True for a right-to-left language or script.</returns>
    public static bool IsRightToLeft(string? cultureName)
    {
        if (string.IsNullOrEmpty(cultureName))
        {
            return false;
        }

        var parts = cultureName.Split('-', '_');
        if (RtlLanguages.Contains(parts[0]))
        {
            // A right-to-left language written in a left-to-right script (Kurdish in Latin) is the rare exception.
            return !parts.Skip(1).Any(p => p.Length == 4 && char.IsAsciiLetter(p[0]) && !RtlScripts.Contains(p));
        }

        return parts.Skip(1).Any(p => p.Length == 4 && RtlScripts.Contains(p));
    }

    /// <summary>The value for the HTML <c>dir</c> attribute.</summary>
    /// <param name="cultureName">A BCP 47 tag.</param>
    /// <returns><c>rtl</c> or <c>ltr</c>.</returns>
    public static string Of(string? cultureName) => IsRightToLeft(cultureName) ? "rtl" : "ltr";
}
