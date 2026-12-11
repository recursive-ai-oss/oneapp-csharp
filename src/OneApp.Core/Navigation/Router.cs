namespace OneApp.Navigation;

/// <summary>Why the current entry changed.</summary>
public enum NavigationKind
{
    /// <summary>The router was created on its first entry.</summary>
    Initial,

    /// <summary>A new entry went on top of the stack.</summary>
    Push,

    /// <summary>The current entry was swapped for another; the stack is as deep as before.</summary>
    Replace,

    /// <summary>The stack was emptied and a new entry started it (a top-level destination such as a tab).</summary>
    Reset,

    /// <summary>One or more entries came off the top of the stack.</summary>
    Back,

    /// <summary>An entry that Back had left was returned to.</summary>
    Forward,
}

/// <summary>A navigation that has happened.</summary>
/// <param name="Kind">What kind of move it was.</param>
/// <param name="Entry">The entry now shown.</param>
/// <param name="Previous">The entry that was shown before; null for <see cref="NavigationKind.Initial"/>.</param>
public readonly record struct NavigationEvent(NavigationKind Kind, RouteEntry Entry, RouteEntry? Previous);

/// <summary>A navigation about to happen, offered to <see cref="Router.Guard"/>.</summary>
/// <param name="Kind">What kind of move it is.</param>
/// <param name="From">The entry being left.</param>
/// <param name="ToUrl">Where it goes.</param>
public readonly record struct NavigationRequest(NavigationKind Kind, RouteEntry From, string ToUrl);

/// <summary>
/// The screens an app has been through: a back stack with the current screen on top, a forward list, and the moves between them. It knows
/// nothing about drawing. The app shows the entries of <see cref="Stack"/> (one component per <see cref="RouteEntry.Id"/>, only the top visible),
/// and the host connects the system's ways back to <see cref="Back"/>: the phone back gesture, the mouse's back button, Alt+Left or Command+[
/// natively, and the browser's history in the browser.
/// </summary>
/// <remarks>Use it from the UI thread only. Handlers of <see cref="Navigated"/> may navigate again; they see the router already updated.</remarks>
public sealed class Router
{
    /// <summary>The most entries the stack keeps; a push beyond it drops the oldest.</summary>
    public const int MaxDepth = 32;

    private readonly List<RouteEntry> _stack = [];
    private readonly List<RouteEntry> _forward = [];
    private int _nextId = 1;

    /// <summary>Starts a router on one entry.</summary>
    /// <param name="routes">The app's screens.</param>
    /// <param name="initialUrl">The first URL, a path with an optional query (<c>/deployments?status=failed</c>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="routes"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="initialUrl"/> is not a valid path.</exception>
    public Router(RouteTable routes, string initialUrl = "/")
    {
        ArgumentNullException.ThrowIfNull(routes);
        Routes = routes;
        _stack.Add(Make(initialUrl));
        Stack = [.. _stack];
        Entries = Stack;
    }

    /// <summary>The app's screens.</summary>
    public RouteTable Routes { get; }

    /// <summary>The entry on top: the screen the person is on.</summary>
    public RouteEntry Current => _stack[^1];

    /// <summary>The entries from the oldest to <see cref="Current"/>: the way back. A new list instance after every change, so it can be bound to as state.</summary>
    public IReadOnlyList<RouteEntry> Stack { get; private set; }

    /// <summary>
    /// The stack followed by the forward entries: every screen whose state is worth keeping, so Back and Forward both return to a screen as it was left.
    /// Show these (one component per <see cref="RouteEntry.Id"/>, only <see cref="Current"/> visible); an entry leaves the list when a new push empties the forward entries.
    /// A new list instance after every change, so it can be bound to as state.
    /// </summary>
    public IReadOnlyList<RouteEntry> Entries { get; private set; }

    /// <summary>The entries Back left, nearest first. Any other navigation empties it.</summary>
    public IReadOnlyList<RouteEntry> ForwardEntries => _forward;

    /// <summary>Whether <see cref="Back"/> has an entry to return to.</summary>
    public bool CanGoBack => _stack.Count > 1;

    /// <summary>Whether <see cref="Forward"/> has an entry to return to.</summary>
    public bool CanGoForward => _forward.Count > 0;

    /// <summary>Raised after every change of the current entry (not for the first one: read <see cref="Current"/> after creating the router).</summary>
    public event Action<NavigationEvent>? Navigated;

    /// <summary>Raised when <see cref="SetTitle"/> changes the current entry's title.</summary>
    public event Action<RouteEntry>? TitleChanged;

    /// <summary>
    /// Asked before every move except the first; returning false cancels it, and the navigating call returns false. Use it to keep a form with
    /// unsaved changes. It is not asked for moves the system already made (a browser's back button) in a way that cannot be undone: there the
    /// router puts the old entry back after the fact.
    /// </summary>
    public Func<NavigationRequest, bool>? Guard { get; set; }

    /// <summary>Makes the URL of a named screen; see <see cref="RouteTable.Url"/>.</summary>
    /// <param name="name">The screen.</param>
    /// <param name="values">Parameter values, as (name, value) pairs.</param>
    /// <returns>The URL.</returns>
    /// <exception cref="ArgumentException">No such screen, or a parameter without a value.</exception>
    public string Url(string name, params (string Name, string Value)[] values) =>
        Routes.Url(name, values.Select(v => new KeyValuePair<string, string>(v.Name, v.Value)));

    /// <summary>Goes to a screen on top of the current one. The current entry stays in the stack. Going to the URL already shown does nothing.</summary>
    /// <param name="url">A path with an optional query.</param>
    /// <returns>False when the guard refused or the URL is the current one; true when the stack changed.</returns>
    /// <exception cref="ArgumentException">The URL is not a valid path (see <see cref="TryNormalize"/>).</exception>
    public bool Push(string url) => Move(NavigationKind.Push, url);

    /// <summary>Swaps the current entry for another screen, so Back skips the old one.</summary>
    /// <param name="url">A path with an optional query.</param>
    /// <returns>False when the guard refused; true otherwise.</returns>
    /// <exception cref="ArgumentException">The URL is not a valid path.</exception>
    public bool Replace(string url) => Move(NavigationKind.Replace, url);

    /// <summary>Goes to a top-level destination: the stack and the forward list are emptied, so Back has nowhere to go from here.</summary>
    /// <param name="url">A path with an optional query.</param>
    /// <returns>False when the guard refused; true otherwise.</returns>
    /// <exception cref="ArgumentException">The URL is not a valid path.</exception>
    public bool Reset(string url) => Move(NavigationKind.Reset, url);

    /// <summary>Returns to the entry below the current one.</summary>
    /// <returns>False when there is none or the guard refused.</returns>
    public bool Back() => CanGoBack && GoToIndex(_stack.Count - 2);

    /// <summary>Returns to the entry Back last left.</summary>
    /// <returns>False when there is none or the guard refused.</returns>
    public bool Forward()
    {
        if (_forward.Count == 0)
        {
            return false;
        }

        var target = _forward[0];
        if (!Allowed(NavigationKind.Forward, target.Url))
        {
            return false;
        }

        var before = Current;
        _forward.RemoveAt(0);
        _stack.Add(target);
        Commit(NavigationKind.Forward, before);
        return true;
    }

    /// <summary>
    /// Moves to an entry that is already in the stack or the forward list, by <see cref="RouteEntry.Id"/>: how the browser's history reports a
    /// jump of several pages at once. The entries between are kept for going forward again.
    /// </summary>
    /// <param name="id">The entry's id.</param>
    /// <returns>True when the entry is current after the call (it already was, or it was reached); false for an unknown id or when the guard refused.</returns>
    public bool GoTo(int id)
    {
        if (Current.Id == id)
        {
            return true;
        }

        var index = _stack.FindIndex(e => e.Id == id);
        if (index >= 0)
        {
            return GoToIndex(index);
        }

        var f = _forward.FindIndex(e => e.Id == id);
        if (f < 0)
        {
            return false;
        }

        var target = _forward[f];
        if (!Allowed(NavigationKind.Forward, target.Url))
        {
            return false;
        }

        var before = Current;
        // The entries in front of the target come onto the stack too, oldest first, as a browser's history does.
        for (var i = 0; i <= f; i++)
        {
            _stack.Add(_forward[i]);
        }

        _forward.RemoveRange(0, f + 1);
        Commit(NavigationKind.Forward, before);
        return true;
    }

    /// <summary>Goes where a link points: a path, or a link with the app's scheme (<c>myapp://deployments/42</c>), as the system or a launch delivers it. The link is untrusted: a malformed one is ignored.</summary>
    /// <param name="link">The link text.</param>
    /// <returns>True when the link named a valid URL and the router moved (pushed) there; false when it was malformed, already current or refused by the guard.</returns>
    public bool Open(string? link) => RouteUrl.TryFromLink(link, out var url) && TryNormalize(url, out _) && Push(url);

    /// <summary>Sets the title of the current entry (what the screen calls itself).</summary>
    /// <param name="title">The title; null clears it.</param>
    public void SetTitle(string? title)
    {
        if (Current.Title == title)
        {
            return;
        }

        Current.Title = title;
        TitleChanged?.Invoke(Current);
    }

    /// <summary>Checks a URL without navigating.</summary>
    /// <param name="url">The URL.</param>
    /// <param name="normalised">The URL as the router would hold it.</param>
    /// <returns>Whether it is a valid path with an optional query: it starts with one <c>/</c>, is at most 2048 characters, has no control characters or backslashes, no <c>.</c> or <c>..</c> segment and at most 32 segments and 64 query pairs.</returns>
    public static bool TryNormalize(string? url, out string normalised)
    {
        normalised = "";
        if (!RouteUrl.TryParse(url, out var path, out var query))
        {
            return false;
        }

        normalised = RouteUrl.Build(path, query);
        return true;
    }

    private RouteEntry Make(string url)
    {
        if (!RouteUrl.TryParse(url, out var path, out var query))
        {
            throw new ArgumentException($"'{Clip(url)}' is not a valid route URL: it must be a path starting with one '/', with no '.' or '..' segments, control characters or backslashes.", nameof(url));
        }

        Routes.TryMatch(path, out var name, out var values);
        return new RouteEntry(_nextId++, path, name, values, query);
    }

    private static string Clip(string? s) => s is null ? "" : s.Length <= 80 ? s : s[..80] + "...";

    private bool Allowed(NavigationKind kind, string toUrl) => Guard?.Invoke(new NavigationRequest(kind, Current, toUrl)) != false;

    private bool Move(NavigationKind kind, string url)
    {
        var entry = Make(url);
        if (kind == NavigationKind.Push && entry.Url == Current.Url)
        {
            return false;
        }

        if (!Allowed(kind, entry.Url))
        {
            return false;
        }

        var before = Current;
        _forward.Clear();
        switch (kind)
        {
            case NavigationKind.Replace:
                _stack[^1] = entry;
                break;
            case NavigationKind.Reset:
                _stack.Clear();
                _stack.Add(entry);
                break;
            default:
                _stack.Add(entry);
                if (_stack.Count > MaxDepth)
                {
                    _stack.RemoveAt(0);
                }

                break;
        }

        Commit(kind, before);
        return true;
    }

    private bool GoToIndex(int index)
    {
        if (!Allowed(NavigationKind.Back, _stack[index].Url))
        {
            return false;
        }

        var before = Current;
        // The entries that leave go to the forward list, nearest first.
        for (var i = _stack.Count - 1; i > index; i--)
        {
            _forward.Insert(0, _stack[i]);
        }

        _stack.RemoveRange(index + 1, _stack.Count - index - 1);
        Commit(NavigationKind.Back, before);
        return true;
    }

    private void Commit(NavigationKind kind, RouteEntry previous)
    {
        Stack = [.. _stack];
        Entries = [.. _stack, .. _forward];
        Navigated?.Invoke(new NavigationEvent(kind, Current, previous));
    }
}
