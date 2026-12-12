using OneRender.Interaction;
using Change = OneUI.Components.Change;
using ChangeKind = OneUI.Components.ChangeKind;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using UiEvent = OneUI.Components.DomEvent;

namespace OneApp.Components;

// What HTML gives <details>, <dialog> and popovers beyond their markup. The engine draws them, and for dialogs and popovers it also does what a
// person's click or Escape does and raises the events the HTML Standard names; this host passes the component model's commands to it and runs
// <details>, whose toggle the page itself performs.
internal sealed partial class ComponentHost
{
    // toggle is queued as a task in HTML, so it follows the change that caused it instead of running inside it.
    private readonly Queue<MutableNode> _pendingToggles = new();

    // Details elements a click on their summary is about to change: the page does it after the handlers, so the toggle event waits to see it.
    private readonly List<(MutableNode Details, bool WasOpen)> _detailsWatch = [];

    // Dialog, popover and fullscreen commands from a commit run when it is settled, so a beforetoggle handler can still cancel what it is told of.
    private readonly Queue<Change> _commands = new();

    // Dialogs and popovers are the engine's (InteractivePage.ShowModal, ShowDialog, ShowPopover and the rest: beforetoggle and toggle, focus steps,
    // inertness, Escape, light dismissal, popovertarget, method=dialog). What stays here is the returnValue a component set as a property, which the
    // engine learns only when a close gives it one.
    private readonly Dictionary<ulong, MutableNode> _previousFocus = [];
    private readonly Queue<MutableNode> _restoreFocus = new();
    private readonly Dictionary<ulong, string> _returnOverrides = [];

    // The element a requestFullscreen asked for, and whether the window has gone fullscreen for it yet.
    private MutableNode _fullscreenNode;
    private bool _fullscreenActive;

    private bool HasBehaviorWork => _pendingToggles.Count > 0 || _detailsWatch.Count > 0;

    private void WatchBehaviors()
    {
        if (_page is null)
        {
            return;
        }

        // Bubbling listeners on the window run after the components' own handlers, so a handler that cancels the event keeps the default action away.
        _page.Events.AddEventListener(EventTarget.Window, "click", OnBehaviorClick);
        _page.Events.AddEventListener(EventTarget.Window, "close", OnDialogClosed, new EventListenerOptions { Capture = true });
        _page.Events.AddEventListener(EventTarget.Window, "keydown", OnCloseRequestKey);
    }

    // The order non-modal dialogs were opened in, so Escape closes the newest first (HTML, close watchers).
    private readonly Dictionary<ulong, long> _openedAt = [];
    private long _openCounter;

    // HTML, the dialog element's closedby attribute: "closerequest" and "any" make a close request (Escape) close the dialog, "none" keeps one from
    // doing it, and "auto" (also a missing or unknown value) means a modal dialog answers it and a non-modal one does not. The engine closes modal
    // dialogs and popovers itself; this adds the non-modal dialogs that ask for it and the modal ones that refuse.
    private void OnCloseRequestKey(OneRender.Interaction.DomEvent e)
    {
        if (_page is null || e.DefaultPrevented || e is not OneRender.Interaction.KeyboardEvent { Key: "Escape", Repeat: false } k
            || (k.Modifiers & (OneRender.Interaction.KeyModifiers.Control | OneRender.Interaction.KeyModifiers.Alt | OneRender.Interaction.KeyModifiers.Meta | OneRender.Interaction.KeyModifiers.Shift)) != 0)
        {
            return;
        }

        MutableNode newest = default;
        var newestAt = -1L;
        var engineHasOne = false;
        var refusing = false;
        var stack = new Stack<MutableNode>();
        stack.Push(_body);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n.Kind != NodeKind.Element)
            {
                continue;
            }

            if (n.LocalName == "dialog" && n.HasAttribute("open"))
            {
                var closedBy = n.GetAttribute("closedby")?.Trim().ToLowerInvariant();
                if (_page.IsModalElement(_page.NodeOf(n)))
                {
                    refusing |= closedBy == "none";
                    engineHasOne |= closedBy != "none";
                }
                else if (closedBy is "closerequest" or "any")
                {
                    var at = _openedAt.GetValueOrDefault(n.Key, 0L);
                    if (at > newestAt)
                    {
                        newest = n;
                        newestAt = at;
                    }
                }
            }
            else if (n.HasAttribute("popover") && IsShowing(n))
            {
                engineHasOne = true;
            }

            for (var c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                stack.Push(c);
            }
        }

        if (engineHasOne)
        {
            // An open modal dialog or auto popover is the engine's to close; a non-modal dialog waits its turn.
            return;
        }

        if (!newest.IsNull)
        {
            e.PreventDefault();
            _ = _page.RequestCloseDialog(_page.NodeOf(newest));
            Changed?.Invoke();
        }
        else if (refusing)
        {
            // A modal dialog with closedby="none" ignores the close request.
            e.PreventDefault();
        }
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
    private bool RaiseOn(MutableNode node, string type, bool cancelable, bool bubbles = false)
    {
        if (!_ids.TryGetValue(node.Key, out var id))
        {
            return true;
        }

        var e = new UiEvent(type) { Target = id };
        var delivered = Raise(e, bubbles);
        return !cancelable || delivered;
    }

    private void OnBehaviorClick(OneRender.Interaction.DomEvent e)
    {
        if (_page is null || e.DefaultPrevented || !e.Target.IsElement)
        {
            return;
        }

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
        }
    }

    // HTML, the dialog's close steps: a modal dialog gives focus back to the element that had it when it opened, wherever focus is by then. The engine
    // does that only when focus is still inside the dialog, so a click on the page behind the modal (which takes focus away from the dialog) leaves
    // nothing focused after Escape. The close event is the one point every way of closing passes through.
    private void OnDialogClosed(OneRender.Interaction.DomEvent e)
    {
        if (_page is null || !e.Target.IsElement)
        {
            return;
        }

        var dialog = _page.MutableNodeOf(e.Target.Node);
        _openedAt.Remove(dialog.Key);
        if (_previousFocus.Remove(dialog.Key, out var previous) && !previous.IsStale)
        {
            _restoreFocus.Enqueue(previous);
        }
    }

    // Delivers what the engine queued as tasks (toggle, close); true when that did something that needs another round of settling.
    private bool DispatchEngineEvents()
    {
        if (_page is null)
        {
            return false;
        }

        var outcome = _page.DispatchQueuedEvents();
        if (outcome != OneRender.Interaction.InputOutcome.None)
        {
            Changed?.Invoke();
        }

        return HasWork;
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

    private bool IsShowing(MutableNode popover) => _page is not null && !popover.IsNull && !popover.IsStale && _page.IsPopoverShowing(_page.NodeOf(popover));

    /// <summary>Shows or hides a popover as <c>showPopover()</c> and <c>hidePopover()</c> do; false when a <c>beforetoggle</c> handler cancelled showing it or the element cannot be one.</summary>
    internal bool SetPopover(MutableNode popover, bool show)
    {
        if (_page is null || popover.IsNull || popover.IsStale)
        {
            return false;
        }

        var node = _page.NodeOf(popover);
        if (_page.IsPopoverShowing(node) == show)
        {
            return true;
        }

        try
        {
            _ = show ? _page.ShowPopover(node) : _page.HidePopover(node);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            // Not a popover, or not in the document: the DOM methods throw too, and this is a command, not a handler's call.
            return false;
        }

        Changed?.Invoke();
        return !show || _page.IsPopoverShowing(node);
    }

    /// <summary>Whether a node is a dialog opened with <c>showModal()</c> and still open: it is in the top layer, so the accessibility tree reports it as modal.</summary>
    internal bool IsModalDialog(Node node) => _page is not null && !node.IsNull && _page.IsModalElement(node);

    /// <summary>The dialog's <c>returnValue</c>: what the last close gave the engine, else what a component set.</summary>
    private string ReturnValueOf(MutableNode dialog)
    {
        var fromEngine = _page is null ? "" : _page.GetReturnValue(_page.NodeOf(dialog));
        return fromEngine.Length > 0 ? fromEngine : _returnOverrides.GetValueOrDefault(dialog.Key, "");
    }

    /// <summary>Opens a <c>dialog</c> as <c>show()</c> or <c>showModal()</c> does. A modal one answers Escape with <c>cancel</c> and then closes.</summary>
    internal bool OpenDialog(MutableNode dialog, bool modal)
    {
        if (_page is null || dialog.IsNull || dialog.Kind != NodeKind.Element || dialog.LocalName != "dialog" || dialog.HasAttribute("open"))
        {
            return false;
        }

        var previous = _page.FocusedMutableNode;
        if (!previous.IsNull && !previous.IsStale)
        {
            _previousFocus[dialog.Key] = previous;
        }

        _openedAt[dialog.Key] = ++_openCounter;

        try
        {
            // show() and showModal() both raise beforetoggle (cancelable) and then toggle, and run the dialog focusing steps (HTML, the dialog steps).
            _ = modal ? _page.ShowModal(_page.NodeOf(dialog)) : _page.ShowDialog(_page.NodeOf(dialog));
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            _previousFocus.Remove(dialog.Key);
            return false;
        }

        Changed?.Invoke();
        if (!dialog.HasAttribute("open"))
        {
            // A beforetoggle handler cancelled it.
            _previousFocus.Remove(dialog.Key);
            return false;
        }

        return true;
    }

    /// <summary>Closes an open <c>dialog</c> as <c>close()</c> does: the <c>open</c> attribute goes and <c>close</c> follows.</summary>
    internal bool CloseDialog(MutableNode dialog, string? returnValue)
    {
        if (_page is null || dialog.IsNull || dialog.IsStale || !dialog.HasAttribute("open"))
        {
            return false;
        }

        // close() without an argument keeps the returnValue, which a component may have set as a property.
        returnValue ??= _returnOverrides.GetValueOrDefault(dialog.Key);
        _ = _page.CloseDialog(_page.NodeOf(dialog), returnValue);
        Changed?.Invoke();
        return true;
    }

    /// <summary>The element with this <c>id</c>, or a null node.</summary>
    internal MutableNode ElementById(string id) => FindById(id);

    private void RunCommand(Change c)
    {
        var node = c.Node > 0 && c.Node < _nodes.Count ? _nodes[c.Node] : default;
        if (c.Kind != ChangeKind.ExitFullscreen && (node.IsNull || node.IsStale))
        {
            return;
        }

        switch (c.Kind)
        {
            case ChangeKind.ShowModal:
                OpenDialog(node, true);
                break;
            case ChangeKind.ShowDialog:
                OpenDialog(node, false);
                break;
            case ChangeKind.CloseDialog:
                CloseDialog(node, c.Value);
                break;
            case ChangeKind.ShowPopover:
                SetPopover(node, true);
                break;
            case ChangeKind.HidePopover:
                SetPopover(node, false);
                break;
            case ChangeKind.TogglePopover:
                SetPopover(node, c.Value switch { "true" => true, "false" => false, _ => !IsShowing(node) });
                break;
            case ChangeKind.RequestFullscreen:
                RequestElementFullscreen(node);
                break;
            case ChangeKind.ExitFullscreen:
                if (!_fullscreenNode.IsNull && _screen?.FullscreenRequest is { } exit)
                {
                    exit(false);
                }

                break;
        }
    }

    private void RequestElementFullscreen(MutableNode element)
    {
        if (_screen?.FullscreenRequest is not { } request)
        {
            RaiseOn(element, "fullscreenerror", cancelable: false, bubbles: true);
            return;
        }

        _fullscreenNode = element;
        _fullscreenActive = false;
        if (!request(true))
        {
            _fullscreenNode = default;
            RaiseOn(element, "fullscreenerror", cancelable: false, bubbles: true);
        }
    }

    /// <summary>The window entered or left fullscreen: the element that asked hears <c>fullscreenchange</c> (Fullscreen API).</summary>
    internal void WindowFullscreenChanged(bool on)
    {
        if (_fullscreenNode.IsNull || _fullscreenActive == on)
        {
            return;
        }

        var node = _fullscreenNode;
        _fullscreenActive = on;
        if (!on)
        {
            _fullscreenNode = default;
        }

        if (!node.IsStale)
        {
            RaiseOn(node, "fullscreenchange", cancelable: false, bubbles: true);
        }
    }
}
