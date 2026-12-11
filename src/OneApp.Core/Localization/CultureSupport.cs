using System.Globalization;

namespace OneApp.Localization;

/// <summary>Finds culture data, and says whether the process has any.</summary>
public static class CultureSupport
{
    /// <summary>
    /// Whether this process can format dates and numbers for cultures other than the invariant one. It cannot when the app is built with invariant
    /// globalization (<c>InvariantGlobalization</c>): the strings, the direction and the language switch still work, but dates and numbers read as
    /// they do in the invariant culture.
    /// </summary>
    public static bool HasCultureData => !(AppContext.TryGetSwitch("System.Globalization.Invariant", out var on) && on);

    /// <summary>Gets a culture by tag, or the invariant culture when the process has no data for it.</summary>
    /// <param name="name">A BCP 47 tag such as <c>de-DE</c>.</param>
    /// <returns>The culture; never null.</returns>
    public static CultureInfo Get(string name)
    {
        try
        {
            return HasCultureData ? CultureInfo.GetCultureInfo(name) : CultureInfo.InvariantCulture;
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }

    /// <summary>Picks the best of the supported tags for a requested one: an exact match, then the same language (<c>ar-EG</c> takes <c>ar</c>), then the first tag.</summary>
    /// <param name="requested">The tag the person or system asked for; may be null or empty.</param>
    /// <param name="supported">The tags the app has strings for, the neutral one first.</param>
    /// <returns>One of <paramref name="supported"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="supported"/> is empty.</exception>
    public static string Best(string? requested, IReadOnlyList<string> supported)
    {
        ArgumentNullException.ThrowIfNull(supported);
        if (supported.Count == 0)
        {
            throw new ArgumentException("At least one supported culture is needed.", nameof(supported));
        }

        if (!string.IsNullOrEmpty(requested))
        {
            foreach (var s in supported)
            {
                if (string.Equals(s, requested, StringComparison.OrdinalIgnoreCase))
                {
                    return s;
                }
            }

            var language = requested.Split('-', '_')[0];
            foreach (var s in supported)
            {
                if (string.Equals(s.Split('-', '_')[0], language, StringComparison.OrdinalIgnoreCase))
                {
                    return s;
                }
            }
        }

        return supported[0];
    }
}
