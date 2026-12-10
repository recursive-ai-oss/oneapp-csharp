using OneApp.Rendering;

namespace OneApp;

// Links, key hooks and opening addresses for one window.
public sealed partial class AppWindow
{
    /// <summary>
    /// Raised when a link of this page is followed (a click or Enter on an <c>&lt;a href&gt;</c> or <c>&lt;area href&gt;</c> that no listener cancelled),
    /// before the default action. Set <see cref="LinkActivation.Handled"/> to take the link over, or leave it for the defaults: an
    /// <c>http</c>, <c>https</c>, <c>mailto</c> or <c>tel</c> address goes to the system's handler (<see cref="OpenUrl"/>; turn that off with
    /// <see cref="AppOptions.OpenLinks"/>), and a <c>#fragment</c> scrolls its element into view. Raised on the UI thread. Not used on the browser
    /// path, where the browser follows links itself.
    /// </summary>
    public event Action<LinkActivation>? LinkActivated;

    /// <summary>
    /// Raised for every key press and release before the page sees it. Set <see cref="WindowKey.Handled"/> to keep the key from the page
    /// (no <c>keydown</c> reaches an element, and a character it would have typed is not typed). Use it for shortcuts that must win over the focused
    /// control. Raised on the UI thread.
    /// </summary>
    public event Action<WindowKey>? PreviewKey;

    /// <summary>
    /// Raised for every key press and release the page did not cancel (no listener called <c>preventDefault</c> on its <c>keydown</c>), whatever has
    /// focus, including nothing. Use it for app-wide shortcuts such as Ctrl+K or Ctrl+W that a focused text field has no use for. Setting
    /// <see cref="WindowKey.Handled"/> stops access keys (<c>accesskey</c>) from running for this key. Raised on the UI thread.
    /// </summary>
    public event Action<WindowKey>? KeyUnhandled;

    /// <summary>
    /// Raised when a form of this page is submitted (a submit button, Enter in a field, or <c>requestSubmit</c>) and no <c>submit</c> listener cancelled
    /// it. The page's <c>formdata</c> event has already run, so listeners that added or removed entries are reflected. The page sends nothing itself:
    /// the app does what it wants with <see cref="FormSubmission"/>. Raised on the UI thread. Not used on the browser path.
    /// </summary>
    public event Action<FormSubmission>? FormSubmitted;

    /// <summary>Opens an address in the system's handler, as <see cref="AppHost.OpenUrl"/> does.</summary>
    /// <param name="url">An absolute <c>http</c>, <c>https</c>, <c>mailto</c> or <c>tel</c> address.</param>
    /// <exception cref="ArgumentException"><paramref name="url"/> is not such an address.</exception>
    /// <exception cref="OnePlatform.MobileCapabilityException">This backend has no handler to give it to.</exception>
    /// <exception cref="OnePlatform.Shell.ShellUnavailableException">On a desktop, the portal or application that opens addresses is missing or does not answer.</exception>
    public void OpenUrl(string url) => _host.OpenUrl(url);

    // Called by the page when a link was followed. True when the link needs nothing more from the page.
    private bool OnLink(LinkSeed seed)
    {
        var args = new LinkActivation(this, seed.Href, seed.Target, seed.Resolved, seed.Kind, seed.Fragment);
        if (seed.Resolved is { } visited)
        {
            // The history records the link whatever an app handler then does with it; it is a no-op unless the app opted in.
            _host.VisitedLinks.Add(visited);
        }

        LinkActivated?.Invoke(args);
        _host.RaiseLinkActivated(args);
        if (args.Handled)
        {
            return true;
        }

        if (seed.Kind == LinkKind.External && _host.Options.OpenLinks)
        {
            _host.OpenLink(args.Url);
            return true;
        }

        return false;
    }

    private void AttachLinks()
    {
        _screen.LinkSink = OnLink;
        _screen.FormSink = (form, entries) =>
        {
            var list = new List<KeyValuePair<string, string>>(entries.Count);
            for (var i = 0; i < entries.Count; i++)
            {
                list.Add(entries[i]);
            }

            FormSubmitted?.Invoke(new FormSubmission(form.GetAttribute("id"), form.GetAttribute("action"), form.GetAttribute("method"), list));
        };
        if (_host.VisitedLinks.IsEnabled)
        {
            _screen.Visited = _host.VisitedLinks;
        }
    }

    // The shared history changed. Posted, since a link being followed adds to it while the page is still handling the click.
    internal void RefreshVisited() => _host.Post(() =>
    {
        if (!IsClosed)
        {
            _screen.VisitedChanged();
            DrawPending = true;
        }
    });

    /// <summary>The app's history of followed links, shared by every window; see <see cref="AppHost.VisitedLinks"/>.</summary>
    public VisitedLinks VisitedLinks => _host.VisitedLinks;
}
