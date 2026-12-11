using System.Runtime.Versioning;
using OneApp.Navigation;

namespace OneApp.Browser;

/// <summary>
/// Ties a <see cref="Router"/> to the browser's history: every push, replace and reset becomes a history entry with a real address, the browser's back
/// and forward buttons and the address bar's links move the router, and a page opened on a deep link starts on that screen. The app's page must be
/// served for every path under its base (the usual single-page-app rule), since each screen has its own address.
/// </summary>
/// <remarks>Opt-in: a component hosted inside someone else's page leaves the page's history alone unless the app attaches a router here.</remarks>
[SupportedOSPlatform("browser")]
public static class BrowserRouter
{
    private static Router? s_router;
    private static string s_base = "";
    private static bool s_applying;
    private static int s_stackCount;

    /// <summary>
    /// Connects a router to the page's history. The address shown is <paramref name="basePath"/> plus the router's URL. When the page was opened on an
    /// address under the base that names another screen than the router's current one, the router is reset to it first (a deep link). The page's title
    /// follows the current entry's <see cref="RouteEntry.Title"/>. Call once, on the UI thread, after the router is made; dispose to disconnect.
    /// </summary>
    /// <param name="router">The app's router.</param>
    /// <param name="basePath">Where the app lives on the site: <c>/</c> (the default) or a folder such as <c>/app</c>.</param>
    /// <returns>Disconnects the router from the history when disposed. Entries already added stay in the browser's history.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="router"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="basePath"/> does not start with <c>/</c>.</exception>
    /// <exception cref="InvalidOperationException">A router is already attached.</exception>
    public static IDisposable Attach(Router router, string basePath = "/")
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(basePath);
        if (basePath.Length == 0 || basePath[0] != '/')
        {
            throw new ArgumentException("The base path starts with '/'.", nameof(basePath));
        }

        if (s_router is not null)
        {
            throw new InvalidOperationException("A router is already attached to the history.");
        }

        s_router = router;
        s_base = basePath.TrimEnd('/');
        var (_, location) = ReadLocation();
        if (StripBase(location) is { } url && Router.TryNormalize(url, out var normal) && normal != router.Current.Url)
        {
            s_applying = true;
            try
            {
                router.Reset(normal);
            }
            finally
            {
                s_applying = false;
            }
        }

        Internal.Interop.HistoryReplace(router.Current.Id, Address(router.Current));
        s_stackCount = router.Stack.Count;
        router.Navigated += OnNavigated;
        router.TitleChanged += OnTitle;
        Internal.Interop.HistoryListen(true);
        return new Detach(router);
    }

    // The browser reports every entry change, including the ones this class caused with history.go; those arrive with the current entry's id and need nothing.
    internal static void Popped(int id, string location)
    {
        if (s_router is not { } router)
        {
            return;
        }

        s_applying = true;
        try
        {
            if (router.GoTo(id))
            {
                return;
            }

            var known = router.Stack.Concat(router.ForwardEntries).Any(e => e.Id == id);
            if (known)
            {
                // The guard refused: the browser has already moved, so the current screen goes back on top.
                Internal.Interop.HistoryPush(router.Current.Id, Address(router.Current));
                return;
            }

            // An entry this router never made (the page's first entry, or one from before a reload): follow its address.
            if (StripBase(location) is { } url && Router.TryNormalize(url, out var normal))
            {
                router.Reset(normal);
                Internal.Interop.HistoryReplace(router.Current.Id, Address(router.Current));
            }
        }
        finally
        {
            s_applying = false;
            s_stackCount = router.Stack.Count;
        }
    }

    private static void OnNavigated(NavigationEvent e)
    {
        var router = s_router!;
        var count = router.Stack.Count;
        var before = s_stackCount;
        s_stackCount = count;
        if (s_applying)
        {
            ShowTitle(e.Entry);
            return;
        }

        switch (e.Kind)
        {
            case NavigationKind.Push or NavigationKind.Reset:
                Internal.Interop.HistoryPush(e.Entry.Id, Address(e.Entry));
                break;
            case NavigationKind.Replace:
                Internal.Interop.HistoryReplace(e.Entry.Id, Address(e.Entry));
                break;
            case NavigationKind.Back or NavigationKind.Forward when count != before:
                Internal.Interop.HistoryGo(count - before);
                break;
        }

        ShowTitle(e.Entry);
    }

    private static void ShowTitle(RouteEntry entry)
    {
        if (entry.Title is { } title)
        {
            Internal.Interop.SetTitle(title);
        }
    }

    private static void OnTitle(RouteEntry entry)
    {
        if (entry.Title is { } title && s_router?.Current == entry)
        {
            Internal.Interop.SetTitle(title);
        }
    }

    private static string Address(RouteEntry entry) => (s_base.Length == 0 ? "" : s_base) + entry.Url;

    private static (int Id, string Location) ReadLocation()
    {
        var text = Internal.Interop.HistoryLocation();
        var space = text.IndexOf(' ', StringComparison.Ordinal);
        return space > 0 && int.TryParse(text.AsSpan(0, space), out var id) ? (id, text[(space + 1)..]) : (0, "/");
    }

    // The part of a page address below the app's base, or null when the address is outside it.
    private static string? StripBase(string location)
    {
        if (s_base.Length == 0)
        {
            return location;
        }

        if (!location.StartsWith(s_base, StringComparison.Ordinal))
        {
            return null;
        }

        var rest = location[s_base.Length..];
        return rest.Length == 0 ? "/" : rest[0] is '/' or '?' ? (rest[0] == '?' ? "/" + rest : rest) : null;
    }

    private sealed class Detach : IDisposable
    {
        private readonly Router _router;

        public Detach(Router router) => _router = router;

        public void Dispose()
        {
            if (!ReferenceEquals(s_router, _router))
            {
                return;
            }

            Internal.Interop.HistoryListen(false);
            _router.Navigated -= OnNavigated;
            _router.TitleChanged -= OnTitle;
            s_router = null;
        }
    }
}
