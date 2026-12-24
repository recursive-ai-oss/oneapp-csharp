using System.Runtime.CompilerServices;
using RecursiveAI.OneHtml.Mutation;
using OneRender;
using OneRender.Interaction;
using RecursiveAI.OneHtml;

namespace OneApp.Rendering;

// Following links, scrolling to fragments, and access keys. All of it is the page's default behaviour: it runs after the click or key was
// dispatched and nothing cancelled it, the way a browser's activation behaviour does.
internal sealed partial class PageScreen
{
    private (string Href, string? Target)? _pendingLink;
    private bool _followingLink;

    /// <summary>
    /// Told when a link is followed. Returns true when the link was dealt with (an app handler took it, or the default opened it) so the page does
    /// nothing more; false leaves the default to the page (scrolling a fragment into view).
    /// </summary>
    internal Func<LinkSeed, bool>? LinkSink { get; set; }

    /// <summary>Told when a form is submitted and no <c>submit</c> listener cancelled it, after <c>formdata</c> has run: the form and its entries.</summary>
    internal Action<Node, FormEntries>? FormSink { get; set; }

    /// <summary>The page's own address a link is resolved against, as <see cref="DocumentBase"/> gives it.</summary>
    internal string? LinkBase => DocumentBase();

    /// <summary>True when the last <see cref="Key"/> call ended with a listener cancelling the key (its default action did not run).</summary>
    internal bool LastKeyPrevented { get; private set; }

    // A click that reaches the window unprevented on a link (or inside one): remember it, and follow it once the click has finished dispatching, so a
    // link that scrolls or opens does not do so in the middle of the event.
    private void WatchLinks(InteractivePage page)
    {
        page.FormSubmitted += (form, entries) => FormSink?.Invoke(form, entries);
        // What the click activates is settled before any listener runs (DOM, dispatch), and HTML still follows an a element that has left the
        // document, so the link is noted on the way down. An area element must still be in the document.
        var links = new ConditionalWeakTable<DomEvent, FollowedElement>();
        page.Events.AddEventListener(EventTarget.Window, "click", e =>
        {
            for (var n = e.Target.IsElement ? e.Target.Node : default; !n.IsNull; n = n.Parent)
            {
                if (n.IsElement && n.LocalName is "a" or "area" && page.GetAttribute(n, "href") is not null)
                {
                    links.AddOrUpdate(e, new FollowedElement(page.MutableNodeOf(n), n.LocalName == "area"));
                    break;
                }
            }
        }, new EventListenerOptions { Capture = true });
        page.Events.AddEventListener(EventTarget.Window, "click", e =>
        {
            if (!links.TryGetValue(e, out var l) || e.DefaultPrevented || (l.Area && !l.Node.IsConnected))
            {
                return;
            }

            // The address is read when the link is followed, after the listeners; one that took the href away stops it.
            if (l.Node.GetAttribute("href") is { } href)
            {
                _pendingLink = (href, l.Node.GetAttribute("target"));
            }
        });
    }

    private sealed record FollowedElement(MutableNode Node, bool Area);

    private InputOutcome FollowPendingLink(InteractivePage page)
    {
        if (_pendingLink is not { } link || _followingLink)
        {
            return InputOutcome.None;
        }

        _pendingLink = null;
        _followingLink = true;
        try
        {
            var seed = LinkSeed.From(link.Href, link.Target, DocumentBase());
            var taken = LinkSink?.Invoke(seed) == true;
            if (page.HasPendingChanges)
            {
                // A hook that changed the app's state edited the document. The page must show that first: the nodes found below belong to the
                // page as it is now, and showing the edit later builds a new page under them.
                page.Flush();
            }

            if (taken || seed.Kind != LinkKind.Fragment)
            {
                return InputOutcome.None;
            }

            return GoToFragment(page, seed.Fragment);
        }
        finally
        {
            _followingLink = false;
        }
    }

    /// <summary>
    /// HTML §7.4.6.3 (scroll to the fragment): the element whose <c>id</c> is the fragment, else an <c>a</c> whose <c>name</c> is, is scrolled to the
    /// top of every scroll container above it, and focused when it is focusable; <c>#</c> and <c>#top</c> (when nothing has that id) scroll to the top.
    /// </summary>
    internal static InputOutcome GoToFragment(InteractivePage page, string fragment)
    {
        var outcome = InputOutcome.None;
        var target = FindFragmentTarget(page, fragment);
        if (!target.IsNull && page.RevealHiddenUntilFound(target))
        {
            // hidden=until-found content around the target is shown first (beforematch fires), so there is something to scroll to (HTML rendering
            // 15.3.3). Showing it builds the page again, so the target is looked up again.
            outcome |= InputOutcome.Relaid;
            target = FindFragmentTarget(page, fragment);
        }

        if (target.IsNull)
        {
            if (fragment.Length == 0 || fragment.Equals("top", StringComparison.OrdinalIgnoreCase))
            {
                if (page.ScrollViewportTo(0, 0))
                {
                    outcome |= InputOutcome.Scrolled;
                }
            }

            return outcome;
        }

        if (page.ScrollIntoView(target, new ScrollIntoViewOptions { Block = ScrollLogicalPosition.Start, Inline = ScrollLogicalPosition.Nearest }))
        {
            outcome |= InputOutcome.Scrolled;
        }

        // A focusable target takes focus without scrolling again; any other target becomes the sequential focus navigation starting point, so the
        // next Tab continues from it (HTML 7.4.6.3, scroll to the fragment).
        outcome |= page.Focus(target, FocusReason.Script, scrollIntoView: false);
        if (!page.FocusedElement.Equals(target))
        {
            // The focusing steps fall back to the viewport: the link that was clicked no longer holds focus.
            outcome |= page.Blur();
            page.SetNavigationStart(target);
        }

        return outcome;
    }

    private static Node FindFragmentTarget(InteractivePage page, string fragment)
    {
        if (fragment.Length == 0)
        {
            return default;
        }

        var byId = page.FindElement(fragment);
        if (!byId.IsNull && page.GetAttribute(byId, "id") == fragment)
        {
            return byId;
        }

        foreach (var a in page.Page.Document.Root.QuerySelectorAll("a[name]"))
        {
            if (page.GetAttribute(a, "name") == fragment)
            {
                return a;
            }
        }

        return default;
    }

    // ---- access keys (HTML §6.7.3) ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// Runs the access key <paramref name="key"/> (one character, compared without regard to case): the first element with an <c>accesskey</c> that lists it
    /// and is rendered and enabled, or the next one after the focused element when that element has it. Elements that have an activation behaviour
    /// (links, buttons, checkboxes, summaries, labels) are focused and clicked; the others are focused. True when an element took the key.
    /// </summary>
    internal bool RunAccessKey(string key)
    {
        if (Interactive is not { } p || key.Length == 0)
        {
            return false;
        }

        var matches = new List<Node>();
        foreach (var el in p.Page.Document.Root.QuerySelectorAll("[accesskey]"))
        {
            if (p.GetAttribute(el, "accesskey") is { } keys && ListsKey(keys, key) && IsUsableForAccessKey(p, el))
            {
                matches.Add(el);
            }
        }

        if (matches.Count == 0)
        {
            return false;
        }

        var pick = matches[0];
        var at = matches.FindIndex(m => m.Equals(p.FocusedElement));
        if (at >= 0)
        {
            pick = matches[(at + 1) % matches.Count];
        }

        var outcome = p.Focus(pick, FocusReason.Keyboard, scrollIntoView: true);
        if (HasActivationBehavior(p, pick))
        {
            outcome |= p.Click(pick, _now);
        }

        Apply(outcome);
        return true;
    }

    // accesskey is an ordered set of space-separated single-character tokens (HTML §6.7.3); the user's key matches a token ignoring case.
    private static bool ListsKey(string keys, string key)
    {
        foreach (var token in keys.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.Length == key.Length && token.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // An element that is not rendered, or is a disabled control, ignores its access key.
    private static bool IsUsableForAccessKey(InteractivePage p, Node el)
    {
        if (el.LocalName is "button" or "input" or "select" or "textarea" or "fieldset" && p.GetAttribute(el, "disabled") is not null)
        {
            return false;
        }

        var box = p.Layout.GetBoundingClientRect(el);
        return box.Width > 0 || box.Height > 0;
    }

    private static bool HasActivationBehavior(InteractivePage p, Node el)
    {
        switch (el.LocalName)
        {
            case "a" or "area":
                return p.GetAttribute(el, "href") is not null;
            case "button" or "summary" or "label":
                return true;
            case "input":
                var type = (p.GetAttribute(el, "type") ?? "text").ToLowerInvariant();
                return type is "button" or "submit" or "reset" or "image" or "checkbox" or "radio" or "color" or "file";
            default:
                return false;
        }
    }
}

/// <summary>
/// What a followed link is, worked out from its <c>href</c>, <c>target</c> and the page's base address, before it is shown to the app as
/// <see cref="LinkActivation"/>.
/// </summary>
internal sealed class LinkSeed
{
    private LinkSeed(string href, string? target, string? resolved, LinkKind kind, string fragment)
    {
        Href = href;
        Target = target;
        Resolved = resolved;
        Kind = kind;
        Fragment = fragment;
    }

    public string Href { get; }

    public string? Target { get; }

    public string? Resolved { get; }

    public LinkKind Kind { get; }

    public string Fragment { get; }

    public static LinkSeed From(string rawHref, string? target, string? documentBase)
    {
        var href = rawHref.Trim();
        // A same-document fragment: "#x" always; "page#x" when page is the base address itself (URL standard: equal but for the fragment).
        if (href.StartsWith('#'))
        {
            return new LinkSeed(rawHref, target, documentBase is null ? null : WithoutFragment(documentBase) + href, LinkKind.Fragment, Decode(href[1..]));
        }

        var resolved = ResourceAddress.Resolve(documentBase, href);
        if (documentBase is not null && href.Contains('#') && Uri.TryCreate(resolved, UriKind.Absolute, out var full)
            && string.Equals(WithoutFragment(resolved), WithoutFragment(documentBase), StringComparison.Ordinal))
        {
            return new LinkSeed(rawHref, target, resolved, LinkKind.Fragment, Decode(full.Fragment.TrimStart('#')));
        }

        if (Uri.TryCreate(resolved, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto" or "tel")
        {
            return new LinkSeed(rawHref, target, uri.AbsoluteUri, LinkKind.External, "");
        }

        return new LinkSeed(rawHref, target, resolved, LinkKind.Other, "");
    }

    private static string WithoutFragment(string url)
    {
        var at = url.IndexOf('#');
        return at < 0 ? url : url[..at];
    }

    private static string Decode(string fragment)
    {
        try
        {
            return Uri.UnescapeDataString(fragment);
        }
        catch (UriFormatException)
        {
            return fragment;
        }
    }
}
