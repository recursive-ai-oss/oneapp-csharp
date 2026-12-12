using OnePlatform.Accessibility;

namespace OneApp.Accessibility;

/// <summary>
/// Offers an app's windows to the platform's own accessibility service (macOS: NSAccessibility, Windows: UI Automation, iOS: UIAccessibility, Android: an accessibility node provider) through <see cref="WindowAccessibility"/>. Each window
/// gets a provider that answers from one picture of the app's pages, the same picture the AT-SPI bridge uses. The picture is built when a client first
/// asks and again only after something changed and a client has asked since; while no client is connected nothing is built and nothing is compared.
/// Every call is on the host's thread; on a phone the system's questions arrive on its own UI thread and the bridge hands them to this one, as a
/// work item of the host's event pump, so an action may run while the host is stepping.
/// </summary>
internal sealed class PlatformAccessibility : IDisposable
{
    private readonly AppHost _host;
    private readonly AccessibilityMode _mode;
    private readonly string _appName;
    private readonly bool _requireSupport;
    private readonly Dictionary<string, int> _ids = [];
    private readonly Dictionary<int, WindowProvider> _providers = [];
    private int _nextId = 1;
    private readonly AtspiLive _live;
    private bool _announcedReady;
    private bool _dirty = true;
    private bool _disposed;

    public PlatformAccessibility(AppHost host, AccessibilityMode mode, string appName, bool requireSupport = true)
    {
        _host = host;
        _mode = mode;
        _appName = appName;
        _requireSupport = requireSupport;
        _live = new AtspiLive(host, appName, IdOf, lazy: true);
        Status = mode == AccessibilityMode.Off
            ? new AccessibilityStatus(AccessibilityState.Off, AccessibilityReason.Disabled, "AppOptions.Accessibility is Off.")
            : mode == AccessibilityMode.On
                ? new AccessibilityStatus(AccessibilityState.Active, AccessibilityReason.None, "")
                : new AccessibilityStatus(AccessibilityState.Waiting, AccessibilityReason.NotRequested, "No assistive technology has connected yet; the windows are built for it when one does.");
    }

    /// <summary>Whether this platform's own accessibility service is served through <see cref="WindowAccessibility"/> (macOS, Windows, iOS, Android) rather than AT-SPI.</summary>
    /// <param name="onPhone">Whether the app runs on a phone or tablet.</param>
    internal static bool UsesPlatformBridge(bool onPhone) => onPhone || OperatingSystem.IsMacOS() || OperatingSystem.IsWindows();

    public AccessibilityStatus Status { get; private set; }

    public event Action<AccessibilityStatus>? StatusChanged;

    /// <summary>How many times the pages were looked at again (for tests: an idle app, or one nobody is watching, must not).</summary>
    public int Looks { get; private set; }

    /// <summary>The provider of a window, or null when it has none (accessibility off, or the platform has no bridge).</summary>
    public IAccessibilityProvider? ProviderOf(AppWindow window) => _providers.GetValueOrDefault(window.Window.Id);

    /// <summary>Gives a window its provider. Does nothing when accessibility is off or the platform cannot show one.</summary>
    public void Attach(AppWindow window)
    {
        if (_mode == AccessibilityMode.Off || _disposed || _providers.ContainsKey(window.Window.Id))
        {
            return;
        }

        var access = window.Window.Accessibility;
        if (_requireSupport && !access.IsSupported)
        {
            if (_providers.Count == 0 && Status.State != AccessibilityState.Unavailable)
            {
                Set(new AccessibilityStatus(AccessibilityState.Unavailable, AccessibilityReason.UnsupportedPlatform, "This window system has no accessibility bridge."));
            }

            return;
        }

        var provider = new WindowProvider(this, window);
        _providers[window.Window.Id] = provider;
        access.Activated += OnActivated;
        access.Provider = provider;
        _dirty = true;
    }

    public void MarkDirty() => _dirty = true;

    // A client's request is answered inside the operating system's own event handling, which is no event of ours: without a nudge the loop
    // would keep sleeping and the page's change would not be announced until the next input.
    private void ActionDone()
    {
        _dirty = true;
        _host.Post(static () => { });
    }

    /// <summary>Compares the pages with the last picture and tells the platform what changed, when a client is connected and anything changed.</summary>
    public void Flush()
    {
        if (_disposed)
        {
            return;
        }

        if (!AnyActive())
        {
            // Nobody is looking: drop the picture so the next client gets a fresh one, and compare nothing.
            _live.Reset();
            _announcedReady = false;
            _dirty = true;
            return;
        }

        // A client's own question may already have brought the picture up to date; what clients were last told about is kept apart (the change
        // log), so that change is still announced.
        if (!_dirty && !_live.HasChanges)
        {
            return;
        }

        var next = Snapshot;
        if (!_announcedReady)
        {
            _announcedReady = true;
            _live.TakeChanges();
            return;
        }

        var log = _live.TakeChanges();
        var touched = new HashSet<WindowProvider>();
        foreach (var change in AccessibilityDiff.Compare(log, next))
        {
            if (change.Window is null || !_providers.TryGetValue(change.Window.Window.Id, out var p))
            {
                continue;
            }

            var access = change.Window.Window.Accessibility;
            switch (change.Kind)
            {
                case AccessibilityNotificationKind.FocusChanged: access.NotifyFocusChanged(change.Id); break;
                case AccessibilityNotificationKind.StructureChanged: access.NotifyStructureChanged(change.Id); break;
                case AccessibilityNotificationKind.NameChanged: access.NotifyNameChanged(change.Id); break;
                case AccessibilityNotificationKind.ValueChanged: access.NotifyValueChanged(change.Id); break;
                case AccessibilityNotificationKind.StatesChanged: access.NotifyStatesChanged(change.Id); break;
                case AccessibilityNotificationKind.SelectionChanged: access.NotifySelectionChanged(change.Id); break;
                case AccessibilityNotificationKind.LiveRegionChanged: access.NotifyLiveRegionChanged(change.Id); break;
                case AccessibilityNotificationKind.Announcement:
                    access.Announce(change.Text ?? "", change.Assertive ? AnnouncementPriority.Assertive : AnnouncementPriority.Polite);
                    break;
            }

            touched.Add(p);
        }

        foreach (var p in touched)
        {
            p.Window.Window.Accessibility.Flush();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var p in _providers.Values)
        {
            if (!p.Window.IsClosed)
            {
                p.Window.Window.Accessibility.Activated -= OnActivated;
                p.Window.Window.Accessibility.Provider = null;
            }
        }

        _providers.Clear();
        _live.Reset();
    }

    internal AtspiSnapshot Snapshot => _live.Current is null || _dirty ? Rebuild() : _live.Current;

    /// <summary>What changed in the picture since the last call, after bringing it up to date (for tests; announcing is <see cref="Flush"/>'s).</summary>
    internal AtspiChangeLog TakeChanges()
    {
        _ = Snapshot;
        return _live.TakeChanges();
    }

    /// <summary>What looking at the pages cost so far (for tests): looks that patched the picture, looks that built it, objects worked out, and why the last build was needed.</summary>
    internal (int Patches, int Rebuilds, long ObjectsBuilt, string Reason) Work => (_live.Patches, _live.Rebuilds, _live.ObjectsBuilt, _live.LastRebuildReason);

    // Numbers are handed out once per key and never reused, so an id a client holds never starts to mean another node.
    internal int IdOf(string key)
    {
        if (key == "app")
        {
            return 0;
        }

        if (!_ids.TryGetValue(key, out var id))
        {
            _ids[key] = id = checked(_nextId++);
        }

        return id;
    }

    private AtspiSnapshot Rebuild()
    {
        _dirty = false;
        Looks++;
        foreach (var w in _host.Windows)
        {
            if (!w.IsClosed)
            {
                w.EnsurePage();
            }
        }

        var snap = _live.Refresh();

        // The first picture a client sees is the one later changes are compared with.
        if (!_announcedReady && AnyActive())
        {
            _announcedReady = true;
            _live.TakeChanges();
        }

        return snap;
    }

    private bool AnyActive()
    {
        foreach (var p in _providers.Values)
        {
            if (!p.Window.IsClosed && p.Window.Window.Accessibility.IsActive)
            {
                return true;
            }
        }

        return false;
    }

    private void OnActivated()
    {
        if (Status.State == AccessibilityState.Waiting)
        {
            Set(new AccessibilityStatus(AccessibilityState.Active, AccessibilityReason.None, ""));
        }
    }

    private void Set(AccessibilityStatus status)
    {
        Status = status;
        StatusChanged?.Invoke(status);
    }

    /// <summary>One window's view of the shared picture.</summary>
    private sealed class WindowProvider(PlatformAccessibility owner, AppWindow window) : IAccessibilityProvider
    {
        public AppWindow Window { get; } = window;

        public int RootId => owner.IdOf("w" + Window.Window.Id + "/doc");

        // An object by its number. A number handed out before that the picture does not have may be a child not made yet (the picture was built again
        // since): every child is made then, once, and the number is looked up again.
        private AtspiNode? Find(int id)
        {
            var snap = owner.Snapshot;
            if (snap.ById.TryGetValue(id, out var n))
            {
                return n;
            }

            if (!snap.HasLazy || id <= 0 || id >= owner._nextId)
            {
                return null;
            }

            snap.MakeAllObjects();
            return snap.ById.GetValueOrDefault(id);
        }

        private AtspiNode? Live(int id) =>
            !Window.IsClosed && Find(id) is { } n && n.Window == Window && !n.IsFrame && !n.IsApplication ? n : null;

        public AccessibleNode? GetNode(int id)
        {
            if (Live(id) is not { } n)
            {
                return null;
            }

            var node = AccessibilityMap.ToNode(n);

            // The find bar is the window's own and sits beside the document in the picture. A platform provider has one root, the document, so the
            // bar is offered as its last child: a client walking the window from the root finds the bar after the page, where it is drawn over it.
            if (id == RootId && FindBar() is { } bar)
            {
                return node with { Children = [.. node.Children, bar.Id] };
            }

            return n == FindBar() ? node with { ParentId = RootId } : node;
        }

        public int GetChildCount(int id) => Live(id) is { } n ? n.ChildCount + (id == RootId && FindBar() is not null ? 1 : 0) : 0;

        public int GetChildId(int id, int index)
        {
            if (Live(id) is not { } n || index < 0)
            {
                return 0;
            }

            if (index < n.ChildCount && n.ChildAt(AccessibilityMap.PictureIndex(n, index)) is { } child)
            {
                return child.Id;
            }

            return index == n.ChildCount && id == RootId && FindBar() is { } bar ? bar.Id : 0;
        }

        // A client walks siblings in order, so a made child knows its place, and any other is found by a search that starts where the last one was.
        private AtspiNode? _hintParent;
        private int _hintIndex;

        public int GetIndexInParent(int id)
        {
            if (id == RootId || Live(id) is not { } n)
            {
                return -1;
            }

            if (FindBar() is { } bar && n == bar)
            {
                return GetChildCount(RootId) - 1;
            }

            var parent = n.Parent;
            if (parent is null)
            {
                return -1;
            }

            if (parent.Lazy is not null && n.LazyIndex >= 0)
            {
                return AccessibilityMap.ClientIndex(parent, n.LazyIndex);
            }

            if (_hintParent == parent)
            {
                for (var d = 0; d < 3; d++)
                {
                    var i = _hintIndex + (d == 0 ? 0 : d == 1 ? 1 : -1);
                    if (parent.ChildAt(i) == n)
                    {
                        _hintIndex = i;
                        return AccessibilityMap.ClientIndex(parent, i);
                    }
                }
            }

            _hintParent = parent;
            _hintIndex = parent.Children.IndexOf(n);
            return AccessibilityMap.ClientIndex(parent, _hintIndex);
        }

        private AtspiNode? FindBar() =>
            owner.Snapshot.ById.TryGetValue(owner.IdOf("w" + Window.Window.Id + "/find"), out var bar) && bar.Window == Window ? bar : null;

        public int FocusedId => owner.Snapshot.Focused is { } f && f.Window == Window ? f.Id : 0;

        public int HitTest(float x, float y) =>
            (FindBar() is { } bar ? Deepest(bar, x, y) : null)?.Id
            ?? (Find(RootId) is { } root ? Deepest(root, x, y)?.Id : null)
            ?? 0;

        public bool Perform(int id, AccessibleAction action, in AccessibleActionArgs args)
        {
            if (Window.IsClosed || Find(id) is not { } n || n.Window != Window || n.IsFrame)
            {
                return false;
            }

            var changed = owner.ActionDone;
            switch (action)
            {
                case AccessibleAction.Press when (n.Interfaces & AtspiInterfaces.Action) != 0:
                    return PageActions.Press(n, changed);
                case AccessibleAction.Focus:
                    return PageActions.GrabFocus(n, changed);
                case AccessibleAction.Increment or AccessibleAction.Decrement when (n.Interfaces & AtspiInterfaces.Value) != 0:
                    return PageActions.Step(n, action == AccessibleAction.Increment, changed);
                case AccessibleAction.SetValue when args.Text is { } text && (n.Interfaces & AtspiInterfaces.EditableText) != 0:
                    return PageActions.ReplaceText(n, text, text.Length, changed);
                case AccessibleAction.SetSelection:
                    return PageActions.SetSelection(n, args.Start, args.End, changed);
                case AccessibleAction.Expand when n.Has(Atspi.Collapsed):
                case AccessibleAction.Collapse when n.Has(Atspi.Expanded):
                    return PageActions.Press(n, changed);
                default:
                    return false;
            }
        }

        // Children of an object with very many are mostly laid out one after another, so the one at a point is found by halving the list on their
        // tops, which makes only the few it looks at. When that finds none (the children overlap or are not in order) the caller looks at all of them.
        private static AtspiNode? ChildAtPoint(AtspiNode n, float x, float y)
        {
            int lo = 0, hi = n.ChildCount - 1, at = -1;
            while (lo <= hi)
            {
                var mid = lo + (hi - lo) / 2;
                if (n.ChildAt(mid) is not { } m)
                {
                    return null;
                }

                if (m.Box.Y <= y)
                {
                    at = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            for (var i = at; i >= 0 && i > at - 3; i--)
            {
                if (n.ChildAt(i) is { } c && x >= c.Box.X && y >= c.Box.Y && x < c.Box.X + c.Box.W && y < c.Box.Y + c.Box.H)
                {
                    return c;
                }
            }

            return null;
        }

        private static AtspiNode? Deepest(AtspiNode n, float x, float y)
        {
            if (x < n.Box.X || y < n.Box.Y || x >= n.Box.X + n.Box.W || y >= n.Box.Y + n.Box.H)
            {
                return null;
            }

            if (n.Lazy is not null && ChildAtPoint(n, x, y) is { } found)
            {
                return Deepest(found, x, y) ?? n;
            }

            for (var i = n.Children.Count - 1; i >= 0; i--)
            {
                if (Deepest(n.Children[i], x, y) is { } hit)
                {
                    return hit;
                }
            }

            return n;
        }
    }
}
