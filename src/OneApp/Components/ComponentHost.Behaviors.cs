using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using UiEvent = OneUI.Components.DomEvent;

namespace OneApp.Components;

// What HTML gives <details>, <dialog> and popovers beyond their markup: the engine draws them and keeps their state for selectors, and this
// host does what a person's click or Escape does to them and raises the events the HTML Standard names (toggle, beforetoggle, cancel, close).
internal sealed partial class ComponentHost
{
    // Elements that hide again on Escape, the most recently shown last (HTML, close watchers: a close request closes the newest first).
    private readonly List<(MutableNode Element, bool Dialog)> _layers = [];

    // toggle is queued as a task in HTML, so it follows the change that caused it instead of running inside it.
    private readonly Queue<MutableNode> _pendingToggles = new();

    // Details elements a click on their summary is about to change: the page does it after the handlers, so the toggle event waits to see it.
    private readonly List<(MutableNode Details, bool WasOpen)> _detailsWatch = [];

    private bool HasBehaviorWork => _pendingToggles.Count > 0 || _detailsWatch.Count > 0;

    private void WatchBehaviors()
    {
        if (_page is null)
        {
            return;
        }

        // Bubbling listeners on the window run after the components' own handlers, so a handler that cancels the event keeps the default action away.
        _page.Events.AddEventListener(EventTarget.Window, "click", OnBehaviorClick);
        _page.Events.AddEventListener(EventTarget.Window, "keydown", OnBehaviorKey);
    }

    // A change to the open attribute of a details element is a toggle (HTML, "details notification task steps").
    private void NoteAttribute(MutableNode node, string name)
    {
        if (name == "open" && node.Kind == NodeKind.Element && node.LocalName == "details")
        {
            _pendingToggles.Enqueue(node);
        }
    }

    private void FlushToggles()
    {
        if (_detailsWatch.Count > 0)
        {
            // HTML: a details element whose open attribute changed raises toggle; one that a click left as it was (a handler cancelled it) does not.
            var watched = _detailsWatch.ToArray();
            _detailsWatch.Clear();
            foreach (var (details, was) in watched)
            {
                if (!details.IsStale && details.HasAttribute("open") != was)
                {
                    _pendingToggles.Enqueue(details);
                }
            }
        }

        while (_pendingToggles.Count > 0)
        {
            var node = _pendingToggles.Dequeue();
            if (!node.IsStale)
            {
                RaiseOn(node, "toggle", cancelable: false);
            }
        }
    }

    // Raises a non-bubbling element event at the component that owns the element; false when a handler cancelled it.
    private bool RaiseOn(MutableNode node, string type, bool cancelable)
    {
        if (!_ids.TryGetValue(node.Key, out var id))
        {
            return true;
        }

        var e = new UiEvent(type) { Target = id };
        var delivered = Raise(e, bubbles: false);
        return !cancelable || delivered;
    }

    private void OnBehaviorClick(OneRender.Interaction.DomEvent e)
    {
        if (_page is null || e.DefaultPrevented || !e.Target.IsElement)
        {
            return;
        }

        _layers.RemoveAll(l => l.Element.IsStale);

        var node = _page.MutableNodeOf(e.Target.Node);
        for (var n = node; !n.IsNull && n.Kind == NodeKind.Element; n = n.Parent)
        {
            if (n.LocalName == "summary" && IsDetailsSummary(n))
            {
                // The page opens and closes the details element itself (as the default action of the click, after the handlers). What is left
                // to do here is the toggle event, once the page has done it.
                _detailsWatch.Add((n.Parent, n.Parent.HasAttribute("open")));
                return;
            }

            if (n.LocalName == "button" && !n.HasAttribute("disabled") && n.GetAttribute("popovertarget") is { Length: > 0 } target
                && FindById(target) is { IsNull: false } popover && popover.HasAttribute("popover"))
            {
                var action = n.GetAttribute("popovertargetaction");
                var open = IsShowing(popover);
                if ((action is not "show" && open) || (action is not "hide" && !open))
                {
                    SetPopover(popover, !open);
                }

                return;
            }
        }

        // Light dismiss (HTML, popover=auto): a click outside every open auto popover closes them, newest first.
        for (var i = _layers.Count - 1; i >= 0; i--)
        {
            var (el, dialog) = _layers[i];
            if (!dialog && el.GetAttribute("popover") is not "manual" && !IsInside(el, node) && !IsInvokerOf(node, el))
            {
                SetPopover(el, false);
            }
        }
    }

    private void OnBehaviorKey(OneRender.Interaction.DomEvent e)
    {
        _layers.RemoveAll(l => l.Element.IsStale);
        if (e.DefaultPrevented || e is not KeyboardEvent { Key: "Escape" } || _layers.Count == 0)
        {
            return;
        }

        // A close request goes to the newest layer that listens for one: manual popovers do not.
        for (var i = _layers.Count - 1; i >= 0; i--)
        {
            var (el, dialog) = _layers[i];
            if (dialog)
            {
                // HTML, dialog close request: cancel is cancelable, and when it is cancelled the dialog stays.
                if (RaiseOn(el, "cancel", cancelable: true))
                {
                    CloseDialog(el, null);
                }

                e.PreventDefault();
                return;
            }

            if (el.GetAttribute("popover") is not "manual")
            {
                SetPopover(el, false);
                e.PreventDefault();
                return;
            }
        }
    }

    private static bool IsDetailsSummary(MutableNode summary)
    {
        var details = summary.Parent;
        if (details.IsNull || details.Kind != NodeKind.Element || details.LocalName != "details")
        {
            return false;
        }

        // The first summary child is the one that toggles (HTML, the details element).
        for (var c = details.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == NodeKind.Element && c.LocalName == "summary")
            {
                return c.Key == summary.Key;
            }
        }

        return false;
    }

    private MutableNode FindById(string id)
    {
        var stack = new Stack<MutableNode>();
        stack.Push(_body);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n.Kind == NodeKind.Element && n.GetAttribute("id") == id)
            {
                return n;
            }

            for (var c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                stack.Push(c);
            }
        }

        return default;
    }

    /// <summary>Whether the popover is showing.</summary>
    internal bool IsPopoverShowing(MutableNode popover) => IsShowing(popover);

    private bool IsShowing(MutableNode popover) => _layers.Exists(l => !l.Dialog && l.Element.Key == popover.Key);

    private static bool IsInvokerOf(MutableNode node, MutableNode popover)
    {
        var id = popover.GetAttribute("id");
        for (var n = node; !n.IsNull && n.Kind == NodeKind.Element; n = n.Parent)
        {
            if (id is { Length: > 0 } && n.GetAttribute("popovertarget") == id)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Shows or hides a popover as <c>showPopover()</c> and <c>hidePopover()</c> do; false when a <c>beforetoggle</c> handler cancelled showing it.</summary>
    internal bool SetPopover(MutableNode popover, bool show)
    {
        if (_page is null || popover.IsNull || IsShowing(popover) == show)
        {
            return true;
        }

        // HTML: beforetoggle can cancel only the showing of a popover.
        if (!RaiseOn(popover, "beforetoggle", cancelable: show) && show)
        {
            return false;
        }

        if (show)
        {
            _layers.Add((popover, false));
        }
        else
        {
            _layers.RemoveAll(l => l.Element.Key == popover.Key);
        }

        _page.SetPopoverOpen(_page.NodeOf(popover), show);
        _pendingToggles.Enqueue(popover);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Opens a <c>dialog</c> as <c>show()</c> or <c>showModal()</c> does. A modal one answers Escape with <c>cancel</c> and then closes.</summary>
    internal bool OpenDialog(MutableNode dialog, bool modal)
    {
        if (_page is null || dialog.IsNull || dialog.Kind != NodeKind.Element || dialog.LocalName != "dialog" || dialog.HasAttribute("open"))
        {
            return false;
        }

        dialog.SetAttribute("open", "");
        if (modal)
        {
            _layers.Add((dialog, true));
            _page.SetModal(_page.NodeOf(dialog), true);
        }

        Changed?.Invoke();
        return true;
    }

    /// <summary>Closes an open <c>dialog</c> as <c>close()</c> does: the <c>open</c> attribute goes and <c>close</c> follows.</summary>
    internal bool CloseDialog(MutableNode dialog, string? returnValue)
    {
        if (_page is null || dialog.IsNull || !dialog.HasAttribute("open"))
        {
            return false;
        }

        dialog.RemoveAttribute("open");
        if (_layers.RemoveAll(l => l.Element.Key == dialog.Key) > 0)
        {
            _page.SetModal(_page.NodeOf(dialog), false);
        }

        _ = returnValue;
        // HTML queues the close event as a task.
        RaiseOn(dialog, "close", cancelable: false);
        Changed?.Invoke();
        return true;
    }

    /// <summary>The element with this <c>id</c>, or a null node.</summary>
    internal MutableNode ElementById(string id) => FindById(id);
}
