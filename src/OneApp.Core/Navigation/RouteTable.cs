using System.Text;

namespace OneApp.Navigation;

/// <summary>
/// The names of an app's screens and the URL path each one answers to. A pattern is a path of segments: a literal (<c>/deployments</c>), a
/// parameter (<c>/deployments/{id}</c>) or, last, a tail that takes the rest of the path (<c>/docs/{*page}</c>). The first pattern that matches
/// a path wins, so list the specific ones first.
/// </summary>
/// <remarks>Build the table once at start; it is read-only to the router. Not thread-safe to change while a router uses it.</remarks>
public sealed class RouteTable
{
    private readonly List<(string Name, string Pattern, Segment[] Segments)> _routes = [];

    /// <summary>The names in the order they were added.</summary>
    public IEnumerable<string> Names => _routes.Select(r => r.Name);

    /// <summary>Adds a screen.</summary>
    /// <param name="name">A name for the screen, unique in the table; the app's templates compare it (<c>entry.Name == "detail"</c>).</param>
    /// <param name="pattern">The path pattern, starting with <c>/</c>.</param>
    /// <returns>This table, for chaining.</returns>
    /// <exception cref="ArgumentException">The name is empty or already used, or the pattern is malformed (does not start with <c>/</c>, has an empty or duplicate parameter name, or a <c>{*tail}</c> that is not last).</exception>
    public RouteTable Add(string name, string pattern)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(pattern);
        if (_routes.Exists(r => r.Name == name))
        {
            throw new ArgumentException($"A route named '{name}' is already in the table.", nameof(name));
        }

        _routes.Add((name, pattern, Compile(pattern)));
        return this;
    }

    /// <summary>Finds the screen for a normalised path.</summary>
    /// <param name="path">The path, as <see cref="RouteEntry.Path"/> holds it.</param>
    /// <param name="name">The screen's name, or an empty string when nothing matches.</param>
    /// <param name="values">The parameters the pattern captured (percent-decoded).</param>
    /// <returns>Whether a pattern matched.</returns>
    public bool TryMatch(string path, out string name, out Dictionary<string, string> values)
    {
        values = [];
        name = "";
        var parts = path == "/" ? [] : path.Split('/').AsSpan(1).ToArray();
        foreach (var (routeName, _, segments) in _routes)
        {
            values.Clear();
            if (Matches(segments, parts, values))
            {
                name = routeName;
                return true;
            }
        }

        values.Clear();
        return false;
    }

    /// <summary>Makes the URL of a screen by filling its pattern.</summary>
    /// <param name="name">The screen's name.</param>
    /// <param name="values">Parameter values by name; values for names the pattern does not have become the query string.</param>
    /// <returns>The URL, with every value percent-encoded.</returns>
    /// <exception cref="ArgumentException">There is no such screen, or a parameter of the pattern has no value.</exception>
    public string Url(string name, IEnumerable<KeyValuePair<string, string>> values)
    {
        var route = _routes.FirstOrDefault(r => r.Name == name);
        if (route.Segments is null)
        {
            throw new ArgumentException($"No route named '{name}'.", nameof(name));
        }

        var given = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (k, v) in values)
        {
            given[k] = v;
        }

        var path = new StringBuilder();
        foreach (var s in route.Segments)
        {
            if (s.Kind == SegmentKind.Literal)
            {
                path.Append('/').Append(s.Text);
                continue;
            }

            if (!given.Remove(s.Text, out var value))
            {
                throw new ArgumentException($"Route '{name}' ({route.Pattern}) needs a value for '{s.Text}'.", nameof(values));
            }

            if (s.Kind == SegmentKind.Tail)
            {
                foreach (var piece in value.Split('/', StringSplitOptions.RemoveEmptyEntries))
                {
                    path.Append('/').Append(Uri.EscapeDataString(piece));
                }
            }
            else
            {
                path.Append('/').Append(Uri.EscapeDataString(value));
            }
        }

        if (path.Length == 0)
        {
            path.Append('/');
        }

        var first = true;
        foreach (var (k, v) in given)
        {
            path.Append(first ? '?' : '&').Append(Uri.EscapeDataString(k)).Append('=').Append(Uri.EscapeDataString(v));
            first = false;
        }

        return path.ToString();
    }

    private static bool Matches(Segment[] pattern, string[] parts, Dictionary<string, string> values)
    {
        var i = 0;
        foreach (var s in pattern)
        {
            switch (s.Kind)
            {
                case SegmentKind.Tail:
                    values[s.Text] = string.Join('/', parts.Skip(i).Select(Uri.UnescapeDataString));
                    return true;
                case SegmentKind.Literal:
                    if (i >= parts.Length || !string.Equals(parts[i], s.Text, StringComparison.Ordinal))
                    {
                        return false;
                    }

                    break;
                default:
                    if (i >= parts.Length)
                    {
                        return false;
                    }

                    values[s.Text] = Uri.UnescapeDataString(parts[i]);
                    break;
            }

            i++;
        }

        return i == parts.Length;
    }

    private static Segment[] Compile(string pattern)
    {
        if (pattern.Length == 0 || pattern[0] != '/')
        {
            throw new ArgumentException($"A route pattern starts with '/': '{pattern}'.", nameof(pattern));
        }

        var result = new List<Segment>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var parts = pattern.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length; i++)
        {
            var p = parts[i];
            if (p.Length >= 2 && p[0] == '{' && p[^1] == '}')
            {
                var tail = p.Length > 2 && p[1] == '*';
                var text = p[(tail ? 2 : 1)..^1];
                if (text.Length == 0 || text.Contains('{', StringComparison.Ordinal) || text.Contains('}', StringComparison.Ordinal) || !names.Add(text))
                {
                    throw new ArgumentException($"A parameter in '{pattern}' has an empty, malformed or repeated name.", nameof(pattern));
                }

                if (tail && i != parts.Length - 1)
                {
                    throw new ArgumentException($"The tail parameter must be the last segment of '{pattern}'.", nameof(pattern));
                }

                result.Add(new Segment(tail ? SegmentKind.Tail : SegmentKind.Parameter, text));
            }
            else if (p.Contains('{', StringComparison.Ordinal) || p.Contains('}', StringComparison.Ordinal))
            {
                throw new ArgumentException($"A segment of '{pattern}' mixes text and a parameter; a parameter is a whole segment.", nameof(pattern));
            }
            else
            {
                result.Add(new Segment(SegmentKind.Literal, p));
            }
        }

        return [.. result];
    }

    private enum SegmentKind
    {
        Literal,
        Parameter,
        Tail,
    }

    private readonly record struct Segment(SegmentKind Kind, string Text);
}
