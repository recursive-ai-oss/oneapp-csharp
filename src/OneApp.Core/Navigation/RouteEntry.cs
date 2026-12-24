using System.Diagnostics.CodeAnalysis;

namespace OneApp.Navigation;

/// <summary>
/// One place in the back stack: a URL, the screen it names and the values in it. An entry never changes after it is made except for its
/// <see cref="Title"/>; going back returns the very same entry, so a screen kept per entry (see <see cref="Id"/>) keeps its state.
/// </summary>
public sealed class RouteEntry
{
    private readonly Dictionary<string, string> _values;
    private readonly Dictionary<string, string> _query;
    private readonly List<KeyValuePair<string, string>> _pairs;

    internal RouteEntry(int id, string path, string name, Dictionary<string, string> values, List<KeyValuePair<string, string>> pairs)
    {
        Id = id;
        Path = path;
        Name = name;
        _values = values;
        _pairs = pairs;
        _query = [];
        foreach (var (key, value) in pairs)
        {
            _query[key] = value;
        }
    }

    /// <summary>A number that is unique to this entry for the life of its router and never reused. Key a list of screens by it.</summary>
    public int Id { get; }

    /// <summary>The normalised path: starts with <c>/</c>, no trailing slash (except the root), no empty segments.</summary>
    public string Path { get; }

    /// <summary>The screen's name from the <see cref="RouteTable"/>, or an empty string when no pattern matched (show a "not found" screen).</summary>
    public string Name { get; }

    /// <summary>The path and the query string, as a browser's address bar would show it after the origin. A name given more than once stays in it.</summary>
    public string Url => RouteUrl.Build(Path, _pairs);

    /// <summary>What the screen calls itself, for the window or page title and the announcement; set with <see cref="Router.SetTitle"/>. Null until set.</summary>
    public string? Title { get; internal set; }

    /// <summary>The value a pattern parameter captured, such as <c>id</c> in <c>/deployments/{id}</c>; an empty string when the pattern has no such parameter.</summary>
    /// <param name="name">The parameter name.</param>
    /// <returns>The percent-decoded value.</returns>
    public string Param(string name) => _values.TryGetValue(name, out var v) ? v : "";

    /// <summary>Reads a pattern parameter as a whole number.</summary>
    /// <param name="name">The parameter name.</param>
    /// <param name="value">The number.</param>
    /// <returns>Whether the parameter exists and is a base-10 integer.</returns>
    public bool TryGetInt(string name, out int value)
    {
        value = 0;
        return _values.TryGetValue(name, out var v) && int.TryParse(v, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    /// <summary>A value from the query string (<c>?tab=logs</c>), or null when it is absent. When a name repeats, the last one counts.</summary>
    /// <param name="name">The query name.</param>
    /// <returns>The percent-decoded value.</returns>
    public string? Query(string name) => _query.TryGetValue(name, out var v) ? v : null;

    /// <summary>The parameters the screen's pattern captured, percent-decoded.</summary>
    public IReadOnlyDictionary<string, string> Parameters => _values;

    /// <summary>The query values by name, in the order the names were first given. When a name repeats, the last value counts; <see cref="Url"/> keeps them all.</summary>
    public IReadOnlyDictionary<string, string> QueryValues => _query;

    /// <inheritdoc />
    public override string ToString() => Url;
}

internal static class RouteUrl
{
    internal const int MaxLength = 2048;
    internal const int MaxQueryPairs = 64;
    internal const int MaxSegments = 32;

    /// <summary>Checks and normalises a URL given as a path with an optional query: <c>/a/b?x=1</c>. A fragment is dropped.</summary>
    internal static bool TryParse(string? url, [NotNullWhen(true)] out string? path, out List<KeyValuePair<string, string>> query)
    {
        path = null;
        query = [];
        if (string.IsNullOrEmpty(url) || url.Length > MaxLength || url[0] != '/')
        {
            return false;
        }

        // "//host" would be a network-path reference, not a path of ours.
        if (url.Length > 1 && url[1] == '/')
        {
            return false;
        }

        foreach (var c in url)
        {
            if (c < 0x20 || c == 0x7f || c == '\\')
            {
                return false;
            }
        }

        var hash = url.IndexOf('#', StringComparison.Ordinal);
        if (hash >= 0)
        {
            url = url[..hash];
        }

        var q = url.IndexOf('?', StringComparison.Ordinal);
        var rawPath = q >= 0 ? url[..q] : url;
        var segments = rawPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length > MaxSegments)
        {
            return false;
        }

        foreach (var s in segments)
        {
            if (s is "." or ".." || Uri.UnescapeDataString(s) is "." or ".." || Uri.UnescapeDataString(s).Contains('/', StringComparison.Ordinal))
            {
                return false;
            }
        }

        if (q >= 0)
        {
            var pairs = url[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries);
            if (pairs.Length > MaxQueryPairs)
            {
                return false;
            }

            foreach (var pair in pairs)
            {
                var eq = pair.IndexOf('=', StringComparison.Ordinal);
                var key = Decode(eq >= 0 ? pair[..eq] : pair);
                query.Add(new(key, eq >= 0 ? Decode(pair[(eq + 1)..]) : ""));
            }
        }

        path = segments.Length == 0 ? "/" : "/" + string.Join('/', segments);
        return true;
    }

    private static string Decode(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));

    /// <summary>Turns a link the system delivered (<c>myapp://deployments/42?x=1</c>, <c>myapp:/deployments/42</c> or a plain path) into a router URL.</summary>
    internal static bool TryFromLink(string? link, [NotNullWhen(true)] out string? url)
    {
        url = null;
        if (string.IsNullOrEmpty(link) || link.Length > MaxLength)
        {
            return false;
        }

        if (link[0] == '/')
        {
            url = link;
            return true;
        }

        var colon = link.IndexOf(':', StringComparison.Ordinal);
        if (colon < 1 || !char.IsAsciiLetter(link[0]) || !link.AsSpan(0, colon).ToString().All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.'))
        {
            return false;
        }

        var rest = link[(colon + 1)..];
        var scheme = link.AsSpan(0, colon);
        if ((scheme.Equals("https", StringComparison.OrdinalIgnoreCase) || scheme.Equals("http", StringComparison.OrdinalIgnoreCase)) && rest.StartsWith("//", StringComparison.Ordinal))
        {
            // A web address names its server after "//": the path starts where that ends. A backslash ends it too in a browser; here the
            // path is then refused, as every backslash is.
            var end = rest.AsSpan(2).IndexOfAny("/?#\\");
            // As a browser, refuse an address whose server cannot be read ("http://[") rather than opening the root.
            if (end == 0 || !Uri.TryCreate(string.Concat(link.AsSpan(0, colon), "://", end < 0 ? rest.AsSpan(2) : rest.AsSpan(2, end), "/"), UriKind.Absolute, out _))
            {
                return false;
            }

            rest = end < 0 ? "" : rest[(end + 2)..];
        }

        // Elsewhere everything after "scheme:" and any run of slashes is the path: the first segment after "//" is a screen, as in most app links.
        url = "/" + rest.TrimStart('/');
        return true;
    }

    internal static string Build(string path, IReadOnlyCollection<KeyValuePair<string, string>> query) =>
        query.Count == 0 ? path : path + "?" + string.Join('&', query.Select(q => Uri.EscapeDataString(q.Key) + "=" + Uri.EscapeDataString(q.Value)));
}
