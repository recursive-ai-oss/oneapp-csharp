using OneApp.Rendering;
using OneRender.Interaction;
using OneUI.Canvas;
using OneUI.Components;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using UiEvent = OneUI.Components.DomEvent;

namespace OneApp.Components;

/// <summary>
/// Shows a OneUI component tree in a OneRender page. It is the native change-set sink: each commit of the component model edits a
/// <see cref="MutableDocument"/> that an <see cref="InteractivePage"/> follows, and DOM events the page raises go back to the
/// components' handlers.
/// </summary>
/// <remarks>
/// <para>
/// Events: one capturing listener per event type on the page's window sees every event, finds the nodes on its path that have a
/// component listener and delivers the event to each in turn, so <c>StopPropagation</c> and <c>PreventDefault</c> in a handler act on
/// the page's event as they do in a browser. The handlers of one node run as one batch, committed into the
/// page before the next node's handlers run and before the default action, also in the middle of the page's dispatch. Commands (focus, dialogs)
/// wait until the page has finished its input (<see cref="Settle"/>); a handler that needs its own changes laid out calls <c>Context.Commit()</c>
/// and then queries, which the engine allows from inside a handler. An event that the page raises while a commit is being applied (focus moving because
/// an element was removed) waits and is delivered when the commit is done, because the component model is not re-entered.
/// </para>
/// <para>
/// Focus: a <c>Focus</c> change runs the HTML focusing steps once the whole commit is applied.
/// Scrolling: the three scroll changes run in order against the layout the earlier changes left (see <c>ComponentHost.Scroll.cs</c>).
/// Everything here runs on the UI thread.
/// </para>
/// </remarks>
internal sealed partial class ComponentHost : IChangeSink, IDocumentQueries, IElementEvents, ICanvasHost, OneUI.Media.IMediaHost
{
    private readonly IElementInterop? _interop;
    private readonly ProxyAdapter? _proxies;
    private readonly MutableDocument _document;
    private readonly MutableNode _body;
    private readonly MutableNode _head;
    private readonly List<MutableNode> _nodes = [default, default];
    private readonly Dictionary<ulong, int> _ids = [];
    private readonly Dictionary<int, HashSet<string>> _listening = [];

    // Removing the focused element makes the page fire blur and focusout at it during the removal. They are held until the commit is
    // applied, and the removed nodes' listener sets stay here until they have been delivered.
    private readonly Dictionary<int, HashSet<string>> _removedListening = [];
    private readonly Dictionary<string, MutableNode> _sheets = [];
    private readonly Dictionary<string, string> _sheetOverrides = [];
    private readonly HashSet<string> _registered = [];
    private readonly Queue<(int[] Path, UiEvent Event)> _held = new();
    private readonly Queue<MutableNode> _focus = new();
    private readonly List<MutableNode> _staleNodes = [];
    private readonly List<MutableNode> _staleRoots = [];
    private PageScreen? _screen;
    private InteractivePage? _page;
    private int _applying;
    private bool _settling;

    /// <summary>Creates a host with an empty document and mounts <paramref name="root"/> into its body.</summary>
    /// <param name="root">The top-level component.</param>
    /// <param name="scheduler">The clock the components' timers use; null when the host has none.</param>
    /// <param name="interop">Takes part in custom elements' properties and listeners; null for none.</param>
    /// <param name="canvasFonts">The fonts canvas text is drawn with; null draws no text.</param>
    /// <param name="rejected">Told of each change the document refused for its value, including while <paramref name="root"/> mounts; null for none.</param>
    public ComponentHost(Component root, IUiScheduler? scheduler = null, IElementInterop? interop = null, Rendering.PageFonts? canvasFonts = null, Action<ChangeRejectedEventArgs>? rejected = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        Root = root;
        _rejected = rejected;
        _interop = interop;
        // The body is the container the component model calls node 1. Windows have no body margin: the app's own styles decide the spacing.
        _document = MutableDocument.Parse("<!DOCTYPE html><html><head><style>html,body{margin:0}</style></head><body></body></html>");
        _head = _document.DocumentElement.FirstChild;
        _body = _document.DocumentElement.LastChild;
        _nodes[ChangeSetProtocol.RootNode] = _body;
        _ids[_body.Key] = ChangeSetProtocol.RootNode;
        Context = new UiContext(this) { Scheduler = scheduler, ElementProxies = _proxies = interop is null ? null : new ProxyAdapter(this) };
        interop?.Attach(this);
        if (canvasFonts is not null)
        {
            // Components draw as they mount, before any window code could hand the fonts over.
            Canvases.TextFonts = canvasFonts.TextProvider;
        }

        Context.Mount(root);
    }

    /// <summary>The component context: the place to batch state changes and to read state by path.</summary>
    public UiContext Context { get; }

    /// <summary>The top-level component.</summary>
    public Component Root { get; }

    /// <summary>The document the components edit.</summary>
    public MutableDocument Document => _document;

    /// <summary>The stylesheets the components added, by scope key (the <c>data-oui-…</c> attribute their rules are scoped with), with their current text.</summary>
    public IEnumerable<KeyValuePair<string, string>> StyleSheets => _sheets.Select(s => new KeyValuePair<string, string>(s.Key, s.Value.Data));

    /// <summary>
    /// Replaces the text of a stylesheet a component added earlier, so the page restyles without rebuilding any component (hot reload).
    /// The text is also kept for a component that adds its stylesheet later: it gets this text instead of the one compiled into the app.
    /// </summary>
    /// <param name="key">The scope key.</param>
    /// <param name="css">The new, already scoped, stylesheet text.</param>
    /// <returns>True when a component's stylesheet with that key is in the page and its text changed.</returns>
    public bool ReplaceStyleSheet(string key, string css)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(css);
        _sheetOverrides[key] = css;
        if (!_sheets.TryGetValue(key, out var text) || text.Data == css)
        {
            return false;
        }

        text.SetData(css);
        Changed?.Invoke();
        return true;
    }

    /// <summary>The element the components render into: the document's body.</summary>
    internal MutableNode Body => _body;

    /// <summary>The component model's id for a node of the document, or 0 when the node was not made by a component.</summary>
    /// <param name="node">A node of <see cref="Document"/>.</param>
    public int NodeIdOf(MutableNode node) => !node.IsNull && _ids.TryGetValue(node.Key, out var id) ? id : 0;

    /// <summary>Raised after each commit is applied, so the window can draw it.</summary>
    public event Action? Changed;

    /// <summary>Sets a style property (a custom property, here) on the document's <c>html</c> element, where every element inherits it. UI thread.</summary>
    internal void SetRootStyle(string name, string value)
    {
        _document.DocumentElement.SetStyleProperty(name, value);
        Changed?.Invoke();
    }

    /// <summary>True when events or focus changes are waiting for <see cref="Settle"/>.</summary>
    public bool HasWork => _commands.Count > 0 || _removedListening.Count > 0 || _restoreFocus.Count > 0 || _held.Count > 0 || _focus.Count > 0 || _staleRoots.Count > 0 || HasBehaviorWork;

    /// <summary>Connects a (new) page: registers the event listeners the components asked for so far.</summary>
    public void Attach(PageScreen screen, InteractivePage page)
    {
        _screen = screen;
        _page = page;
        // Canvases drawn before the page existed could not be matched to their elements: the page asks for them again.
        if (_canvases is { } known)
        {
            known.AnnounceAll();
        }

        _registered.Clear();
        WatchBehaviors();
        foreach (var set in _listening.Values)
        {
            foreach (var type in set)
            {
                Register(type);
            }
        }
    }

    /// <inheritdoc/>
    public void Apply(ChangeSet changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.Version is < 1 or > ChangeSetProtocol.Version)
        {
            throw new ChangeSetException($"Change-set protocol {changes.Version} is not supported (1 to {ChangeSetProtocol.Version}).");
        }

        _applying++;
        try
        {
            List<Change>? late = null;
            foreach (var c in changes.Changes)
            {
                if (c.Kind is ChangeKind.SetProperty or ChangeKind.Focus)
                {
                    (late ??= []).Add(c);
                }
                else
                {
                    ApplyGuarded(c);
                }
            }

            if (late is not null)
            {
                foreach (var c in late)
                {
                    ApplyGuarded(c);
                }
            }
        }
        finally
        {
            _applying--;
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Does what had to wait until the commit was applied and the page's own input handling was done: delivers held events, moves focus,
    /// and frees removed subtrees. Runs again for what those steps cause.
    /// </summary>
    public void Settle()
    {
        if (_settling || _applying > 0)
        {
            return;
        }

        _settling = true;
        try
        {
            for (var guard = 0; guard < 10_000; guard++)
            {
                if (_commands.Count > 0)
                {
                    RunCommand(_commands.Dequeue());
                }
                else if (_held.Count > 0)
                {
                    var (path, e) = _held.Dequeue();
                    Deliver(path, e);
                }
                else if (_removedListening.Count > 0)
                {
                    _removedListening.Clear();
                    Context.ReleaseRemovedListeners();
                }
                else if (HasBehaviorWork)
                {
                    FlushToggles();
                }
                else if (_focus.Count > 0)
                {
                    var m = _focus.Dequeue();
                    if (!m.IsStale && _screen is not null && _page is not null)
                    {
                        _screen.FocusNode(m);
                    }
                }
                else if (_staleRoots.Count > 0)
                {
                    FreeRemoved();
                }
                else if (_restoreFocus.Count > 0)
                {
                    var m = _restoreFocus.Dequeue();
                    // The close event's handlers have run: focus goes back to the opener only if they left it nowhere.
                    if (!m.IsStale && _screen is not null && _page is not null && (_page.FocusedMutableNode.IsNull || _page.FocusedMutableNode.IsStale || _page.FocusedMutableNode.Key == _body.Key))
                    {
                        _screen.FocusNode(m);
                    }
                }
                else if (!DispatchEngineEvents())
                {
                    break;
                }
            }
        }
        finally
        {
            _settling = false;
        }
    }

    /// <summary>Answers the component model's proxy requests from the hook, with the element the host made for the node; one object per node.</summary>
    private sealed class ProxyAdapter(ComponentHost host) : IElementProxyHost
    {
        private readonly Dictionary<int, object> _proxies = [];

        /// <summary>The element is gone: drops its proxy, and disposes it when it is disposable, so a list that adds and removes rows does not grow this table.</summary>
        public void Forget(int node)
        {
            if (_proxies.Remove(node, out var proxy) && proxy is IDisposable d)
            {
                d.Dispose();
            }
        }

        public object GetProxy(int node, string tag)
        {
            if (_proxies.TryGetValue(node, out var known))
            {
                return known;
            }

            if (node <= 0 || node >= host._nodes.Count || host._nodes[node].IsNull)
            {
                throw new InvalidOperationException($"A proxy for '<{tag}>' was asked for before its element was created (node {node}).");
            }

            return _proxies[node] = host._interop!.GetProxy(host._nodes[node], tag);
        }
    }

    // A value the page cannot hold (too long, too many attributes, a name it refuses) is data the app supplied, not a fault of the producer: that one change is
    // dropped and reported, the page keeps what it had, and the rest of the commit still applies, so the page and the component model stay in step. Structural
    // faults (an unknown node, a wrong kind, a hierarchy the DOM forbids) stay exceptions: they are bugs in whatever produced the change set.
    private void ApplyGuarded(Change c)
    {
        try
        {
            if (_dead.Count > 0)
            {
                if (_dead.Contains(c.Node) || (c.Kind is ChangeKind.Insert or ChangeKind.Move && _dead.Contains(c.Other)))
                {
                    return; // the node was refused earlier in the run; nothing can be done to it
                }

                if (c.Before != 0 && _dead.Contains(c.Before))
                {
                    c = c with { Before = 0 };
                }
            }

            if (c.Kind == ChangeKind.Focus)
            {
                NoteCanvasFocus(c.Node);
                _focus.Enqueue(Get(c.Node));
            }
            else if (c.Kind == ChangeKind.SetProperty)
            {
                SetProperty(c);
            }
            else
            {
                ApplyOne(c);
            }
        }
        catch (RecursiveAI.OneHtml.Mutation.DomException ex)
        {
            if (ex.Kind is DomExceptionKind.HierarchyRequest or DomExceptionKind.NotFound or DomExceptionKind.WrongDocument or DomExceptionKind.StaleNode)
            {
                throw new ChangeSetException($"{c.Kind} on node {c.Node}: {ex.Message}");
            }

            Reject(c, LimitName(ex));
        }
        catch (FormatException)
        {
            Reject(c, "InvalidValue");
        }
    }

    // "MaxValueLength (1048576) would be exceeded." names the limit in its first word; other failures are named as the DOM names them.
    private static string LimitName(RecursiveAI.OneHtml.Mutation.DomException ex)
    {
        var message = ex.Message;
        if (ex.Kind == DomExceptionKind.LimitExceeded && message.StartsWith("Max", StringComparison.Ordinal))
        {
            var end = message.IndexOf(' ', StringComparison.Ordinal);
            return end > 0 ? message[..end] : message;
        }

        return ex.Name;
    }

    private void Reject(Change c, string limit)
    {
        var scroll = c.Kind is ChangeKind.ScrollIntoView or ChangeKind.ScrollTo or ChangeKind.ScrollBy;
        var name = scroll || c.Kind is ChangeKind.CreateElement or ChangeKind.CreateElementNS ? null : c.Name;
        var length = scroll ? (c.Name?.Length ?? 0) + (c.Value?.Length ?? 0) : c.Value?.Length ?? 0;
        if (c.Kind is ChangeKind.CreateElement or ChangeKind.CreateElementNS or ChangeKind.CreateText)
        {
            // The id is spent either way: ids are never reused, and later changes name it. A text keeps its place, empty; an element that cannot be made is
            // remembered so what refers to it is skipped.
            var kept = false;
            if (c.Kind == ChangeKind.CreateText)
            {
                try
                {
                    Add(c.Node, _document.CreateTextNode(""));
                    kept = true;
                }
                catch (RecursiveAI.OneHtml.Mutation.DomException)
                {
                    // the document is full: the node is dead as well
                }
            }

            if (!kept)
            {
                _nodes.Add(default);
                _dead.Add(c.Node);
            }
        }

        var text = $"{c.Kind} on node {c.Node}{(name is null ? "" : " '" + name + "'")} was refused ({limit}; value length {length}); the page keeps its previous state.";
        if (_warned.Add((c.Node, name)))
        {
            Console.Error.WriteLine("OneApp: " + text);
        }

        if (_rejected is { } report)
        {
            try
            {
                report(new ChangeRejectedEventArgs(c.Kind, c.Node, name, length, limit, text));
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // A handler that fails must not undo the rest of the commit.
            }
        }
    }

    private readonly Action<ChangeRejectedEventArgs>? _rejected;
    private readonly HashSet<int> _dead = [];
    private readonly HashSet<(int Node, string? Name)> _warned = [];

    private void ApplyOne(in Change c)
    {
        switch (c.Kind)
        {
            case ChangeKind.CreateElement:
                Add(c.Node, _document.CreateElement(c.Name!));
                break;
            case ChangeKind.CreateElementNS:
                if (c.Value != ChangeSetProtocol.SvgNamespace)
                {
                    throw new ChangeSetException($"Namespace '{c.Value}' is not supported; only SVG is.");
                }

                Add(c.Node, _document.CreateElement(c.Name!, ElementNamespace.Svg));
                break;
            case ChangeKind.CreateText:
                Add(c.Node, _document.CreateTextNode(c.Value ?? ""));
                break;
            case ChangeKind.Insert:
            case ChangeKind.Move:
                {
                    var parent = Get(c.Node);
                    var child = Get(c.Other);
                    var before = c.Before == 0 ? default : Get(c.Before);

                    // A node that only changes place stays in the page (DOM moveBefore, as the browser host does), so focus in it is kept.
                    if (c.Kind == ChangeKind.Move && parent.IsConnected && child.IsConnected)
                    {
                        parent.MoveBefore(child, before);
                    }
                    else
                    {
                        parent.InsertBefore(child, before);
                    }

                    break;
                }

            case ChangeKind.Remove:
                Remove(Get(c.Node), c.Node);
                break;
            case ChangeKind.SetAttribute:
                Get(c.Node).SetAttribute(c.Name!, c.Value ?? "");
                NoteAttribute(Get(c.Node), c.Name!);
                break;
            case ChangeKind.RemoveAttribute:
                Get(c.Node).RemoveAttribute(c.Name!);
                NoteAttribute(Get(c.Node), c.Name!);
                break;
            case ChangeKind.SetText:
                {
                    var n = Get(c.Node);
                    if (n.Kind != NodeKind.Text)
                    {
                        throw new ChangeSetException($"SetText on node {c.Node}, which is not a text node.");
                    }

                    n.SetData(c.Value ?? "");
                    break;
                }

            case ChangeKind.AddClass:
                Get(c.Node).AddClass(c.Name!);
                break;
            case ChangeKind.RemoveClass:
                Get(c.Node).RemoveClass(c.Name!);
                break;
            case ChangeKind.SetStyle:
                Get(c.Node).SetStyleProperty(c.Name!, c.Value ?? "");
                break;
            case ChangeKind.RemoveStyle:
                Get(c.Node).RemoveStyleProperty(c.Name!);
                break;
            case ChangeKind.AddListener when c.Node is ChangeSetProtocol.WindowNode or ChangeSetProtocol.DocumentNode:
                AddPageListener(c.Node, c.Name!);
                break;
            case ChangeKind.RemoveListener when c.Node is ChangeSetProtocol.WindowNode or ChangeSetProtocol.DocumentNode:
                RemovePageListener(c.Node, c.Name!);
                break;
            case ChangeKind.AddListener:
                {
                    Get(c.Node);
                    if (!_listening.TryGetValue(c.Node, out var set))
                    {
                        _listening[c.Node] = set = [];
                    }

                    set.Add(c.Name!);
                    Register(c.Name!);
                    if (IsCustom(c.Node))
                    {
                        _interop!.AddListener(_nodes[c.Node], c.Name!);
                    }

                    break;
                }

            case ChangeKind.RemoveListener:
                if (_listening.TryGetValue(c.Node, out var types))
                {
                    types.Remove(c.Name!);
                }

                if (IsCustom(c.Node))
                {
                    _interop!.RemoveListener(_nodes[c.Node], c.Name!);
                }

                break;
            case ChangeKind.AddStyleSheet:
                if (!_sheets.ContainsKey(c.Name!))
                {
                    var style = _document.CreateElement("style");
                    var text = _document.CreateTextNode(_sheetOverrides.TryGetValue(c.Name!, out var edited) ? edited : c.Value ?? "");
                    style.AppendChild(text);
                    _head.AppendChild(style);
                    _sheets[c.Name!] = text;
                }

                break;
            case ChangeKind.ScrollIntoView:
            case ChangeKind.ScrollTo:
            case ChangeKind.ScrollBy:
                ApplyScroll(c);
                break;
            case ChangeKind.ShowModal:
            case ChangeKind.ShowDialog:
            case ChangeKind.CloseDialog:
            case ChangeKind.ShowPopover:
            case ChangeKind.HidePopover:
            case ChangeKind.TogglePopover:
            case ChangeKind.RequestFullscreen:
                Get(c.Node);
                _commands.Enqueue(c);
                break;
            case ChangeKind.ExitFullscreen:
                _commands.Enqueue(c);
                break;
            default:
                throw new ChangeSetException($"Change kind {c.Kind} is not known.");
        }
    }

    // The window and the document are not nodes: several components may listen on them for the same type, so each type is counted, and the type
    // is listened for while any count is left. The page's own listener is the one every other event type already has (see Register).
    private readonly Dictionary<(int Node, string Type), int> _pageListenerCounts = [];

    /// <summary>Raised when a component starts listening for a type on the window or the document, so the window can start watching what raises it.</summary>
    internal event Action<string>? PageListenerAdded;

    private void AddPageListener(int node, string type)
    {
        _pageListenerCounts[(node, type)] = _pageListenerCounts.GetValueOrDefault((node, type)) + 1;
        if (!_listening.TryGetValue(node, out var set))
        {
            _listening[node] = set = [];
        }

        if (set.Add(type))
        {
            Register(type);
            PageListenerAdded?.Invoke(type);
        }
    }

    private void RemovePageListener(int node, string type)
    {
        if (!_pageListenerCounts.TryGetValue((node, type), out var count))
        {
            return;
        }

        if (count > 1)
        {
            _pageListenerCounts[(node, type)] = count - 1;
            return;
        }

        _pageListenerCounts.Remove((node, type));
        if (_listening.TryGetValue(node, out var set))
        {
            set.Remove(type);
        }
    }

    private bool PageListens(int node, string type) => _listening.TryGetValue(node, out var set) && set.Contains(type);

    private MutableNode Get(int id)
    {
        if (id <= 0 || id >= _nodes.Count || _nodes[id].IsNull)
        {
            throw new ChangeSetException($"Node {id} does not exist.");
        }

        return _nodes[id];
    }

    private void Add(int id, MutableNode node)
    {
        if (id != _nodes.Count)
        {
            // Ids are handed out in order and never reused, so a gap or a repeat is a producer fault.
            if (id < _nodes.Count && id > 0 && _nodes[id].IsNull)
            {
                throw new ChangeSetException($"Node {id} was already used and removed; ids are never reused.");
            }

            throw new ChangeSetException($"Node {id} was created out of order (expected {_nodes.Count}).");
        }

        _nodes.Add(node);
        _ids[node.Key] = id;
    }

    // The component model destroys the subtree; forget its ids now and free the document's nodes once the page has shown the removal.
    private void Remove(MutableNode node, int id)
    {
        if (id == ChangeSetProtocol.RootNode)
        {
            throw new ChangeSetException("The root container cannot be removed.");
        }

        node.Remove();
        var stack = new Stack<MutableNode>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (_ids.Remove(n.Key, out var nid))
            {
                _nodes[nid] = default;
                if (_listening.Remove(nid, out var kept))
                {
                    _removedListening[nid] = kept;
                }

                _mediaExtras.Remove(nid);
                _proxies?.Forget(nid);
                Canvases.Forget(nid);
            }

            _staleNodes.Add(n);
            for (var ch = n.FirstChild; !ch.IsNull; ch = ch.NextSibling)
            {
                stack.Push(ch);
            }
        }

        _staleRoots.Add(node);
    }

    private void FreeRemoved()
    {
        if (_staleRoots.Count == 0 || _page is null)
        {
            return;
        }

        // The page has to show the removal first: releasing a node it still has in its tree makes it build the page again.
        _page.Flush();
        foreach (var n in _staleNodes)
        {
            _page.ReleaseState(n);
        }

        foreach (var r in _staleRoots)
        {
            _document.Release(r);
        }

        _staleNodes.Clear();
        _staleRoots.Clear();
    }

    // A script's value and checked: the live state of a control, which the attribute no longer reflects once the user has edited it.
    private void SetProperty(in Change c)
    {
        var node = Get(c.Node);
        var value = c.Value ?? "";
        if (IsCustom(c.Node))
        {
            // The hook's element owns its properties, including ones named value or checked.
            _interop!.SetProperty(node, c.Name!, c.ValueKind switch
            {
                PropertyKind.Null => null,
                PropertyKind.Boolean => c.Number != 0,
                PropertyKind.Number => c.Number,
                _ => c.Value,
            });
            return;
        }

        if (c.Name == "returnValue" && node.Kind == NodeKind.Element && node.LocalName == "dialog")
        {
            _returnOverrides[node.Key] = c.Value ?? "";
            return;
        }

        if (c.Name is not ("value" or "checked"))
        {
            throw new ChangeSetException(c.Node < _nodes.Count && !_nodes[c.Node].IsNull && _nodes[c.Node].LocalName.Contains('-', StringComparison.Ordinal)
                ? $"Property '{c.Name}' of a custom element needs a hook: set AppOptions.ElementInterop (or AppWindowOptions.ElementInterop)."
                : $"Property '{c.Name}' is not supported (value and checked are, and returnValue on a dialog).");
        }

        var isChecked = c.Name == "checked" && value == "true";
        if (_page is null)
        {
            // Nothing is shown yet: the attribute is the control's initial state.
            if (c.Name == "value")
            {
                node.SetAttribute("value", value);
            }
            else if (isChecked)
            {
                node.SetAttribute("checked", "");
            }
            else
            {
                node.RemoveAttribute("checked");
            }

            return;
        }

        var n = _page.NodeOf(node);
        if (n.IsNull)
        {
            return;
        }

        if (c.Name == "value")
        {
            // Setting the same value would move the caret and drop the undo history.
            if (_page.GetValue(n) != value)
            {
                _page.SetValue(n, value);
            }
        }
        else if (_page.IsChecked(n) != isChecked)
        {
            _page.SetChecked(n, isChecked);
        }
    }

    // A hyphen in the tag name is what HTML requires of a custom element; the hook only hears about those.
    private bool IsCustom(int id) =>
        _interop is not null && id > 0 && id < _nodes.Count && !_nodes[id].IsNull && _nodes[id].Kind == NodeKind.Element && _nodes[id].LocalName.Contains('-', StringComparison.Ordinal);

    /// <inheritdoc/>
    public int TargetOf(MutableNode element) => !element.IsNull && _ids.TryGetValue(element.Key, out var id) ? id : 0;

    /// <inheritdoc/>
    public bool Raise(UiEvent e, bool bubbles = true)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Target <= 0 || e.Target >= _nodes.Count || _nodes[e.Target].IsNull)
        {
            return true;
        }

        var path = new List<int>();
        for (var n = _nodes[e.Target]; !n.IsNull; n = bubbles ? n.Parent : default)
        {
            if (_ids.TryGetValue(n.Key, out var id))
            {
                path.Add(id);
            }
        }

        if (_applying > 0)
        {
            // The component model is not re-entered while a commit is applied; the event follows when it is done.
            _held.Enqueue(([.. path], e));
            return true;
        }

        Deliver([.. path], e);
        Changed?.Invoke();
        return !e.DefaultPrevented;
    }

    private void Register(string type)
    {
        if (_page is null || !_registered.Add(type))
        {
            return;
        }

        _page.Events.AddEventListener(EventTarget.Window, type, OnPageEvent, new EventListenerOptions { Capture = true });
    }

    private static bool IsBoundaryEvent(string type) =>
        type is "mouseenter" or "mouseleave" or "mouseover" or "mouseout" or "pointerenter" or "pointerleave" or "pointerover" or "pointerout";

    private void OnPageEvent(OneRender.Interaction.DomEvent e)
    {
        if (_page is null)
        {
            return;
        }

        List<int> path = [];
        int target = 0;
        try
        {
            var first = true;
            var phasePath = e.ComposedPath();
            // The path runs from the target outwards; stop at the target alone for events that do not bubble.
            foreach (var t in phasePath)
            {
                if (!t.IsElement)
                {
                    continue;
                }

                if (!_ids.TryGetValue(_page.MutableNodeOf(t.Node).Key, out var id))
                {
                    continue;
                }

                if (first)
                {
                    target = id;
                    first = false;
                }

                if (_listening.TryGetValue(id, out var set) && set.Contains(e.Type))
                {
                    path.Add(id);
                }

                if (!e.Bubbles)
                {
                    break;
                }
            }
        }
        catch (ArgumentException)
        {
            // A node from a snapshot the page has left behind: nothing to deliver to.
            return;
        }

        if (target == ChangeSetProtocol.RootNode && e is OneRender.Interaction.KeyboardEvent)
        {
            // With nothing focused a key goes to the body (UI Events), which no template can put a handler on. The components' top elements
            // stand in for it, so a root element's on:keydown sees app-wide keys such as a palette shortcut.
            AddRootListeners(path, e.Type);
        }

        if (e.Type != "selectionchange")
        {
            AddDocumentAndWindow(path, e, ref target);
        }

        if (e.Type == "selectionchange" && target == 0)
        {
            // The document's selection changed: no template can put a handler on the document, so every component listening hears it.
            foreach (var (id, set) in _listening)
            {
                if (set.Contains(e.Type))
                {
                    path.Add(id);
                }
            }

            target = path.Count > 0 ? path[0] : 0;
        }

        if (path.Count == 0 || target == 0)
        {
            return;
        }

        var ui = Convert(e, target);
        if (ui is null)
        {
            return;
        }

        if (_applying > 0 || IsBoundaryEvent(e.Type))
        {
            // A boundary event is one of a run the page fires over a list of nodes it took before the first handler ran. A handler that changes
            // the page's structure (opening a tooltip on mouseenter) would leave the rest of the run on nodes from a snapshot the page has left, and
            // the page throws. These events cannot be cancelled in a way that matters to the page, so they are delivered once the run is over.
            _held.Enqueue(([.. path], ui));
            return;
        }

        // The handlers run now, so StopPropagation and PreventDefault reach the page's event, and their changes are committed as they are made:
        // the page applies a commit made during dispatch and keeps the event's path and default actions on the right nodes.
        Deliver([.. path], ui);
        TakeBack(e, ui);
        if (ui.DefaultPrevented && OneUI.Components.DomEvents.IsCancelable(e.Type))
        {
            e.PreventDefault();
        }

        // The page shows the handlers' edits before the event's own default action runs. Left pending, the page would show them in the middle
        // of that action (focus, a drag candidate), after it had named nodes of the numbering the edits replace, and the page would then
        // follow nodes that are no longer in its document. Shown inside the dispatch, it keeps the nodes the action holds findable.
        if (_page is not null && _page.HasPendingChanges)
        {
            _page.Flush();
        }
    }

    // DOM Standard, event paths: after the elements the event bubbles through, the document and then the window hear it. An event raised at the
    // window or the document itself starts there. A component's <document> or <window> listener has no node, so it takes the reserved ids.
    private void AddDocumentAndWindow(List<int> path, OneRender.Interaction.DomEvent e, ref int target)
    {
        var onDocument = PageListens(ChangeSetProtocol.DocumentNode, e.Type);
        var onWindow = PageListens(ChangeSetProtocol.WindowNode, e.Type);
        if (!onDocument && !onWindow)
        {
            return;
        }

        var at = e.Target;
        if (at.IsWindow)
        {
            if (onWindow)
            {
                path.Add(ChangeSetProtocol.WindowNode);
                target = ChangeSetProtocol.WindowNode;
            }

            return;
        }

        if (at.IsDocument)
        {
            if (onDocument)
            {
                path.Add(ChangeSetProtocol.DocumentNode);
                target = ChangeSetProtocol.DocumentNode;
            }

            if (onWindow && e.Bubbles)
            {
                path.Add(ChangeSetProtocol.WindowNode);
                target = target == 0 ? ChangeSetProtocol.DocumentNode : target;
            }

            return;
        }

        if (target != 0 && e.Bubbles)
        {
            if (onDocument)
            {
                path.Add(ChangeSetProtocol.DocumentNode);
            }

            if (onWindow)
            {
                path.Add(ChangeSetProtocol.WindowNode);
            }
        }
    }

    private void AddRootListeners(List<int> path, string type)
    {
        foreach (var child in _body.Children)
        {
            if (child.Kind == NodeKind.Element && _ids.TryGetValue(child.Key, out var id) && _listening.TryGetValue(id, out var set) && set.Contains(type))
            {
                path.Add(id);
            }
        }
    }

    private void Deliver(int[] path, UiEvent ui)
    {
        foreach (var id in path)
        {
            if ((!_listening.TryGetValue(id, out var set) && !_removedListening.TryGetValue(id, out set)) || !set.Contains(ui.Type))
            {
                continue;
            }

            Context.Dispatch(id, ui);
            if (ui.PropagationStopped)
            {
                break;
            }
        }
    }
}
