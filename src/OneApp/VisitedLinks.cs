namespace OneApp;

/// <summary>
/// The app's history of followed links, which is what a page's <c>:visited</c> rules paint from. It is off unless the app opts in with
/// <see cref="AppOptions.TrackVisitedLinks"/> (it is a privacy setting: a history on disk or on screen is something a user should expect), and it
/// lives in memory only; the app decides whether to save it, through <see cref="Addresses"/>, and to fill it back with <see cref="Add"/>.
/// </summary>
/// <remarks>
/// <para>Privacy limits: only the engine reads it, and only to choose colours. A page's script cannot ask whether a link is visited:
/// <c>getComputedStyle</c>, selectors and layout answer as if no link were visited, and only colour properties of <c>:visited</c> rules apply
/// (HTML Standard 4.16.3 and Selectors 4 section 8.3 describe the same restriction). One history is shared by every window of the app, so a page
/// shows a link as visited when any window followed it. Addresses are compared whole, fragment included, after resolving against the page's base
/// address. The history is never sent anywhere. Pages without a base address have no resolved address for a relative link, so those links are
/// never recorded or shown as visited. Not used on the browser path, where the browser keeps its own history.</para>
/// <para>All members must be called on the UI thread.</para>
/// </remarks>
public sealed class VisitedLinks
{
    private readonly HashSet<string> _set = new(StringComparer.Ordinal);
    private readonly List<string> _order = [];
    private readonly bool _enabled;

    internal VisitedLinks(bool enabled) => _enabled = enabled;

    /// <summary>Whether the history records and answers. False unless <see cref="AppOptions.TrackVisitedLinks"/> is set.</summary>
    public bool IsEnabled => _enabled;

    /// <summary>The number of addresses in the history.</summary>
    public int Count => _set.Count;

    /// <summary>The addresses in the order they were added, normalized as an absolute URI string.</summary>
    public IReadOnlyList<string> Addresses => _order;

    /// <summary>Raised after the history changed, on the UI thread.</summary>
    public event Action? Changed;

    /// <summary>Adds an address, for an app that restores a saved history or marks a link it followed itself. Followed links are added by the app host.</summary>
    /// <param name="url">An absolute address; anything else is ignored.</param>
    /// <returns>True when it was new. False when the history is off, the address is not absolute or it was already there.</returns>
    public bool Add(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (!_enabled || Normalize(url) is not { } key || !_set.Add(key))
        {
            return false;
        }

        _order.Add(key);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Whether an address is in the history.</summary>
    /// <param name="url">An absolute address.</param>
    public bool Contains(string url) => _enabled && Normalize(url) is { } key && _set.Contains(key);

    /// <summary>Forgets every address. Pages stop showing links as visited.</summary>
    public void Clear()
    {
        if (_set.Count == 0)
        {
            return;
        }

        _set.Clear();
        _order.Clear();
        Changed?.Invoke();
    }

    private static string? Normalize(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.AbsoluteUri : null;
}
