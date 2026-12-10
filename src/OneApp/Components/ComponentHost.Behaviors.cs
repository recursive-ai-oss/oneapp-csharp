using OneRender.Interaction;
using Change = OneUI.Components.Change;
using ChangeKind = OneUI.Components.ChangeKind;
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

    // Dialog, popover and fullscreen commands from a commit run when it is settled, so a beforetoggle handler can still cancel what it is told of.
    private readonly Queue<Change> _commands = new();

    // Dialogs that were just opened and still have to take focus, and what had focus before each one opened (HTML, dialog focusing steps).
    private readonly Queue<MutableNode> _dialogFocus = new();
    private readonly Dictionary<ulong, MutableNode> _previousFocus = [];
    private readonly Dictionary<ulong, string> _returnValues = [];
    private readonly HashSet<ulong> _dialogTabindex = [];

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
            // HTML, showPopover: showing an auto popover hides the other auto popovers that do not contain it.
            if (popover.GetAttribute("popover") is not "manual")
            {
                foreach (var (other, dialog) in _layers.ToArray())
                {
                    if (!dialog && other.GetAttribute("popover") is not "manual" && !IsInside(other, popover))
                    {
                        SetPopover(other, false);
                    }
                }
            }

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

    /// <summary>Whether a node is a dialog opened with <c>showModal()</c> and still open: it is in the top layer, so the accessibility tree reports it as modal.</summary>
    internal bool IsModalDialog(Node node)
    {
        if (_page is null || node.IsNull)
        {
            return false;
        }

        var key = _page.MutableNodeOf(node).Key;
        return _layers.Exists(l => l.Dialog && l.Element.Key == key && !l.Element.IsStale);
    }

    /// <summary>Opens a <c>dialog</c> as <c>show()</c> or <c>showModal()</c> does. A modal one answers Escape with <c>cancel</c> and then closes.</summary>
    internal bool OpenDialog(MutableNode dialog, bool modal)
    {
        if (_page is null || dialog.IsNull || dialog.Kind != NodeKind.Element || dialog.LocalName != "dialog" || dialog.HasAttribute("open"))
        {
            return false;
        }

        dialog.SetAttribute("open", "");
        var previous = _page.FocusedMutableNode;
        if (!previous.IsNull && !previous.IsStale)
        {
            _previousFocus[dialog.Key] = previous;
        }

        _dialogFocus.Enqueue(dialog);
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
        if (_dialogTabindex.Remove(dialog.Key))
        {
            dialog.RemoveAttribute("tabindex");
        }

        if (_layers.RemoveAll(l => l.Element.Key == dialog.Key) > 0)
        {
            _page.SetModal(_page.NodeOf(dialog), false);
        }

        if (returnValue is not null)
        {
            _returnValues[dialog.Key] = returnValue;
        }

        if (_previousFocus.Remove(dialog.Key, out var previous) && !previous.IsStale)
        {
            _focus.Enqueue(previous);
        }

        // HTML queues the close event as a task.
        RaiseOn(dialog, "close", cancelable: false);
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

    // HTML, dialog focusing steps: the first element marked autofocus, else the first one the Tab key would reach, inside the dialog.
    private void FocusInsideDialog(MutableNode dialog)
    {
        if (_page is null || dialog.IsStale || !dialog.HasAttribute("open"))
        {
            return;
        }

        var stack = new Stack<MutableNode>();
        stack.Push(dialog);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n.Kind == NodeKind.Element && !n.Equals(dialog) && n.HasAttribute("autofocus"))
            {
                _screen?.FocusNode(n);
                return;
            }

            // Pushed in reverse so the first child is looked at first.
            var children = new List<MutableNode>();
            for (var ch = n.FirstChild; !ch.IsNull; ch = ch.NextSibling)
            {
                children.Add(ch);
            }

            for (var i = children.Count - 1; i >= 0; i--)
            {
                stack.Push(children[i]);
            }
        }

        foreach (var n in _page.GetTabOrder())
        {
            var m = _page.MutableNodeOf(n);
            if (!m.Equals(dialog) && IsInside(dialog, m))
            {
                _screen?.FocusNode(m);
                return;
            }
        }

        // Nothing inside takes focus: the dialog itself does, with a focus ring (HTML, dialog focusing steps). It is not focusable by default, so it gets
        // tabindex -1 for as long as it is open.
        if (!dialog.HasAttribute("tabindex"))
        {
            dialog.SetAttribute("tabindex", "-1");
            _dialogTabindex.Add(dialog.Key);
        }

        _screen?.FocusNode(dialog, focusVisible: true);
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
