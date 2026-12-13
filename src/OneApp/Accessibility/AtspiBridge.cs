using System.Globalization;
using OnePlatform.DBus;

namespace OneApp.Accessibility;

/// <summary>
/// Offers an app's windows to assistive technology on Linux: finds the accessibility bus through the session bus, connects, registers the app with
/// the AT-SPI registry, answers the object interfaces, and announces what changes. Every call into it is on the host's UI thread, and when
/// the desktop has no accessibility bus (or does not want one) it holds one idle session-bus socket at most.
/// </summary>
internal sealed class AtspiBridge : IDisposable
{
    private const string BusService = "org.a11y.Bus";
    private const string BusPath = "/org/a11y/bus";

    private readonly AppHost _host;
    private readonly AccessibilityMode _mode;
    private readonly string _appName;
    private readonly Dictionary<string, int> _ids = [];
    private readonly Dictionary<int, AtspiInterfaces> _exported = [];
    private int _nextId = 1;
    private string? _sessionAddress;
    private DBusConnection? _session;
    private IDisposable? _statusWatch;
    private DBusConnection? _bus;
    private AtspiLive? _live;
    private bool _exportedAll;
    private bool _dirty;
    private bool _disposed;
    private DBusValue _registryRoot = NullRef;

    private AtspiBridge(AppHost host, AccessibilityMode mode, string appName)
    {
        _host = host;
        _mode = mode;
        _appName = appName;
        Status = new AccessibilityStatus(AccessibilityState.Off, AccessibilityReason.None, "");
    }

    public AccessibilityStatus Status { get; private set; }

    public event Action<AccessibilityStatus>? StatusChanged;

    public int ApplicationId { get; set; }

    public int Looks { get; private set; }

    /// <summary>What looking at the pages cost so far (for tests): looks that patched the picture, looks that built it, objects worked out, and why the last build was needed.</summary>
    internal (int Patches, int Rebuilds, long ObjectsBuilt, string Reason) Work => _live is null ? (0, 0, 0, "") : (_live.Patches, _live.Rebuilds, _live.ObjectsBuilt, _live.LastRebuildReason);

    public AtspiSnapshot Snapshot
    {
        get
        {
            if (_live?.Current is null || _dirty)
            {
                Refresh();
            }

            return _live!.Current!;
        }
    }

    public string UniqueName => _bus?.UniqueName ?? "";

    public static DBusValue NullRef => DBusValue.FromStruct(DBusValue.FromString(""), DBusValue.FromObjectPath(Atspi.NullPath));

    public static AtspiBridge Start(AppHost host, AccessibilityMode mode, string appName, string? sessionBus)
    {
        var b = new AtspiBridge(host, mode, appName) { _sessionAddress = sessionBus };
        b.Begin();
        return b;
    }

    public void MarkDirty() => _dirty = true;

    /// <summary>Looks at the pages again if anything changed since the last look, and announces the differences. Does nothing when idle.</summary>
    public void Flush()
    {
        if (_dirty && _bus is not null && !_disposed)
        {
            Refresh();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _statusWatch?.Dispose();
        _bus?.Dispose();
        _session?.Dispose();
        _bus = null;
        _session = null;
    }

    private void Set(AccessibilityState state, AccessibilityReason reason, string detail)
    {
        Status = new AccessibilityStatus(state, reason, detail);
        StatusChanged?.Invoke(Status);
    }

    private void Begin()
    {
        if (_mode == AccessibilityMode.Off)
        {
            Set(AccessibilityState.Off, AccessibilityReason.Disabled, "AppOptions.Accessibility is Off.");
            return;
        }

        if (!OperatingSystem.IsLinux())
        {
            Set(AccessibilityState.Unavailable, AccessibilityReason.UnsupportedPlatform, "The accessibility bridge exists on Linux and macOS only so far.");
            return;
        }

        try
        {
            _session = _sessionAddress is null ? DBusConnection.ConnectSession(_host.Post) : DBusConnection.Connect(_sessionAddress, _host.Post);
        }
        catch (DBusException ex)
        {
            Set(AccessibilityState.Unavailable, AccessibilityReason.NoSessionBus, "No session bus, so no accessibility bus: " + ex.Message);
            return;
        }

        string address;
        try
        {
            address = _session.Call(DBusMessage.MethodCall(BusService, BusPath, BusService, "GetAddress"), TimeSpan.FromSeconds(3)).Body[0].GetString();
        }
        catch (Exception ex) when (ex is DBusException or TimeoutException)
        {
            _session.Dispose();
            _session = null;
            Set(AccessibilityState.Unavailable, AccessibilityReason.NoAccessibilityBus,
                "The session bus has no " + BusService + " (AT-SPI is not running on this desktop): " + ex.Message);
            return;
        }

        if (_mode == AccessibilityMode.Auto && !Requested())
        {
            Set(AccessibilityState.Waiting, AccessibilityReason.NotRequested, "The desktop has not asked for assistive technology; the app registers when it does.");
            try
            {
                _statusWatch = _session.Subscribe(
                    new DBusMatchRule { Sender = BusService, Path = BusPath, Interface = "org.freedesktop.DBus.Properties", Member = "PropertiesChanged" },
                    _ => TryActivate());
            }
            catch (DBusException)
            {
                // Without the watch the app stays off until restarted; the status already says why.
            }

            return;
        }

        Activate(address);
    }

    private bool Requested()
    {
        foreach (var name in new[] { "IsEnabled", "ScreenReaderEnabled" })
        {
            try
            {
                var r = _session!.Call(DBusMessage.MethodCall(BusService, BusPath, "org.freedesktop.DBus.Properties", "Get",
                    [DBusValue.FromString("org.a11y.Status"), DBusValue.FromString(name)]), TimeSpan.FromSeconds(3));
                if (r.Body[0].GetVariant().GetBoolean())
                {
                    return true;
                }
            }
            catch (Exception ex) when (ex is DBusException or TimeoutException)
            {
            }
        }

        return false;
    }

    private void TryActivate()
    {
        if (_disposed || _bus is not null || _session is null || !Requested())
        {
            return;
        }

        try
        {
            var address = _session.Call(DBusMessage.MethodCall(BusService, BusPath, BusService, "GetAddress"), TimeSpan.FromSeconds(3)).Body[0].GetString();
            Activate(address);
        }
        catch (Exception ex) when (ex is DBusException or TimeoutException)
        {
            Set(AccessibilityState.Unavailable, AccessibilityReason.NoAccessibilityBus, "The accessibility bus went away: " + ex.Message);
        }
    }

    private void Activate(string address)
    {
        try
        {
            _bus = DBusConnection.Connect(address, _host.Post);
        }
        catch (DBusException ex)
        {
            Set(AccessibilityState.Unavailable, AccessibilityReason.ConnectionFailed, "Could not connect to the accessibility bus at " + address + ": " + ex.Message);
            return;
        }

        var bus = _bus;
        bus.Closed += why => _host.Post(() => Lost(bus, why));
        bus.Export(Atspi.RootPath, new AccessibleHandler(this, 0));
        bus.Export(Atspi.RootPath, new ApplicationHandler(this));
        bus.Export(Atspi.CachePath, new CacheHandler(this));
        _exported[0] = AtspiInterfaces.None;
        _ = RegisterAsync(bus);
    }

    private async Task RegisterAsync(DBusConnection bus)
    {
        try
        {
            var r = await bus.CallAsync("org.a11y.atspi.Registry", Atspi.RootPath, "org.a11y.atspi.Socket", "Embed",
                DBusValue.FromStruct(DBusValue.FromString(bus.UniqueName), DBusValue.FromObjectPath(Atspi.RootPath))).ConfigureAwait(true);
            if (_disposed || _bus != bus)
            {
                return;
            }

            _registryRoot = r.Body[0];
            Refresh();
            Set(AccessibilityState.Active, AccessibilityReason.None, "");
        }
        catch (Exception ex) when (ex is DBusException or TimeoutException or ArgumentOutOfRangeException or InvalidOperationException)
        {
            if (_bus == bus)
            {
                _bus = null;
                bus.Dispose();
                Set(AccessibilityState.Unavailable, AccessibilityReason.ConnectionFailed, "The AT-SPI registry refused the app: " + ex.Message);
            }
        }
    }

    private void Lost(DBusConnection bus, Exception? why)
    {
        if (_disposed || _bus != bus)
        {
            return;
        }

        _bus = null;
        _exported.Clear();
        _live?.Reset();
        _exportedAll = false;
        Set(AccessibilityState.Unavailable, AccessibilityReason.ConnectionLost, "The accessibility bus connection ended" + (why is null ? "." : ": " + why.Message));
    }

    // Numbers are handed out once per key and never reused, so a reference a client holds never starts to mean another object.
    private int IdOf(string key)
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

    public AtspiNode Resolve(int id)
    {
        var snap = Snapshot;
        if (snap.ById.TryGetValue(id, out var n))
        {
            return n;
        }

        // A number handed out before that this picture has no object for may be a child not made yet (the picture was built again since): every
        // child is made then, once, and the number is looked up again.
        if (snap.HasLazy && _exported.ContainsKey(id))
        {
            snap.MakeAllObjects();
            if (snap.ById.TryGetValue(id, out n))
            {
                return n;
            }
        }

        throw new DBusErrorException("org.freedesktop.DBus.Error.UnknownObject", "No accessible object " + id.ToString(CultureInfo.InvariantCulture));
    }

    public DBusValue Ref(AtspiNode n)
    {
        ExportIfLive(n);
        return DBusValue.FromStruct(DBusValue.FromString(UniqueName), DBusValue.FromObjectPath(n.Path));
    }

    // An object made as a client asked for it is exported the first time it is handed out: its path is the one it will keep.
    private void ExportIfLive(AtspiNode n)
    {
        if (_bus is { } bus && !_disposed && n.Id != 0 && _live?.Current is { } now && ReferenceEquals(now.ById.GetValueOrDefault(n.Id), n)
            && (!_exported.TryGetValue(n.Id, out var have) || have != n.Interfaces))
        {
            ExportNode(bus, n);
        }
    }

    public DBusValue ParentRef(AtspiNode n) => n.Parent is { } p ? Ref(p) : _registryRoot;

    /// <summary>One object in the form the registry's cache uses: (node, application, parent, index in parent, child count, interfaces, name, role, description, states).</summary>
    public DBusValue CacheItem(AtspiNode n) => DBusValue.FromStruct(
        Ref(n),
        Ref(Snapshot.Root),
        ParentRef(n),
        DBusValue.FromInt32(n.IndexInParent),
        DBusValue.FromInt32(n.ChildCount),
        DBusValue.FromStrings(AccessibleHandler.Interfaces(n)),
        DBusValue.FromString(n.Name),
        DBusValue.FromUInt32(n.Role),
        DBusValue.FromString(n.Description),
        DBusValue.FromArray("u", [DBusValue.FromUInt32((uint)n.States), DBusValue.FromUInt32((uint)(n.States >> 32))]));

    public static string TextOf(AtspiNode n) => n.Role == Atspi.PasswordText ? new string('\u2022', n.Text.Length) : n.Text;

    // ---- Building, exporting and announcing ----

    private void Refresh()
    {
        _dirty = false;
        Looks++;
        var bus = _bus;
        foreach (var w in _host.Windows)
        {
            if (!w.IsClosed)
            {
                w.EnsurePage();
            }
        }

        _live ??= new AtspiLive(_host, _appName, IdOf, lazy: true, atspi: true);
        var next = _live.Refresh();
        if (bus is null)
        {
            _live.TakeChanges();
            return;
        }

        var log = _live.TakeChanges();
        var everything = !_exportedAll;
        _exportedAll = true;
        if (everything)
        {
            foreach (var n in next.ById.Values)
            {
                if (n.Id != 0 && (!_exported.TryGetValue(n.Id, out var have) || have != n.Interfaces))
                {
                    ExportNode(bus, n);
                }
            }

            return;
        }

        // New objects are exported; one that changed is exported again only if a client has it (an object made as it was asked for, and not handed out, has no one to tell).
        foreach (var n in log.Added.Keys.Concat(log.Before.Keys).Distinct().Select(id => next.ById.GetValueOrDefault(id)).OfType<AtspiNode>())
        {
            if (n.Id != 0 && (log.Added.ContainsKey(n.Id) ? !_exported.TryGetValue(n.Id, out var had) || had != n.Interfaces : _exported.TryGetValue(n.Id, out var have) && have != n.Interfaces))
            {
                ExportNode(bus, n);
            }
        }

        try
        {
            foreach (var n in log.Added.Keys.OrderBy(id => id).Select(id => next.ById.GetValueOrDefault(id)).OfType<AtspiNode>())
            {
                bus.EmitSignal(Atspi.CachePath, Atspi.ICache, "AddAccessible", CacheItem(n));
            }

            Announce(bus, log, next);
        }
        catch (DBusException)
        {
            // The bus went away mid-announcement; Closed reports it.
        }

        foreach (var (id, gone) in log.Removed)
        {
            if (id == 0 || next.ById.ContainsKey(id) || !_exported.ContainsKey(id))
            {
                continue;
            }

            try
            {
                bus.EmitSignal(Atspi.CachePath, Atspi.ICache, "RemoveAccessible", Ref(gone));
            }
            catch (DBusException)
            {
            }

            bus.Unexport(Atspi.PathPrefix + id.ToString(CultureInfo.InvariantCulture));
            _exported.Remove(id);
        }
    }

    private void ExportNode(DBusConnection bus, AtspiNode n)
    {
        var path = n.Path;
        bus.Unexport(path);
        bus.Export(path, new AccessibleHandler(this, n.Id));
        var i = n.Interfaces;
        if ((i & AtspiInterfaces.Component) != 0)
        {
            bus.Export(path, new ComponentHandler(this, n.Id));
        }

        if ((i & AtspiInterfaces.Action) != 0)
        {
            bus.Export(path, new ActionHandler(this, n.Id));
        }

        if ((i & AtspiInterfaces.Text) != 0)
        {
            bus.Export(path, new TextHandler(this, n.Id));
        }

        if ((i & AtspiInterfaces.EditableText) != 0)
        {
            bus.Export(path, new EditableTextHandler(this, n.Id));
        }

        if ((i & AtspiInterfaces.Value) != 0)
        {
            bus.Export(path, new ValueHandler(this, n.Id));
        }

        (AtspiInterfaces Flag, Func<AtspiBridge, int, DBusInterfaceHandler> Make)[] more =
        [
            (AtspiInterfaces.Selection, (b, id) => new SelectionHandler(b, id)),
            (AtspiInterfaces.Table, (b, id) => new TableHandler(b, id)),
            (AtspiInterfaces.TableCell, (b, id) => new TableCellHandler(b, id)),
            (AtspiInterfaces.Hypertext, (b, id) => new HypertextHandler(b, id)),
            (AtspiInterfaces.Hyperlink, (b, id) => new HyperlinkHandler(b, id)),
            (AtspiInterfaces.Image, (b, id) => new ImageHandler(b, id)),
        ];
        foreach (var (flag, make) in more)
        {
            if ((i & flag) != 0)
            {
                bus.Export(path, make(this, n.Id));
            }
        }

        _exported[n.Id] = i;
    }

    private static void Event(DBusConnection bus, AtspiNode n, string iface, string member, string minor, int d1, int d2, DBusValue any) =>
        bus.EmitSignal(n.Path, iface, member, DBusValue.FromString(minor), DBusValue.FromInt32(d1), DBusValue.FromInt32(d2),
            DBusValue.FromVariant(any), DBusValue.FromEmptyOptions());

    private static void ObjectEvent(DBusConnection bus, AtspiNode n, string member, string minor, int d1, int d2, DBusValue any) =>
        Event(bus, n, Atspi.IEventObject, member, minor, d1, d2, any);

    // Compares two looks at the app and sends what a screen reader needs: windows coming and going, children added and removed, names, states
    // (focus among them), and text changes and caret moves of text fields.
    private void Announce(DBusConnection bus, AtspiChangeLog log, AtspiSnapshot next)
    {
        var zero = DBusValue.FromInt32(0);
        foreach (var (id, old) in log.Before.OrderBy(p => p.Key))
        {
            // Only objects a client can know are told of: an object made as it was asked for has been handed out, one that was not has not.
            if (!next.ById.TryGetValue(id, out var n) || !_exported.ContainsKey(id))
            {
                continue;
            }

            AnnounceChildren(bus, n, old, zero);

            if (n.Name != old.Name)
            {
                ObjectEvent(bus, n, "PropertyChange", "accessible-name", 0, 0, DBusValue.FromString(n.Name));
            }

            if (n.Description != old.Description)
            {
                ObjectEvent(bus, n, "PropertyChange", "accessible-description", 0, 0, DBusValue.FromString(n.Description));
            }

            if (n.Role != old.Role)
            {
                ObjectEvent(bus, n, "PropertyChange", "accessible-role", (int)n.Role, 0, zero);
            }

            if ((n.Interfaces & AtspiInterfaces.Value) != 0 && n.ValueNow != old.ValueNow)
            {
                ObjectEvent(bus, n, "PropertyChange", "accessible-value", 0, 0, DBusValue.FromDouble(n.ValueNow));
            }

            var changed = n.States ^ old.States;
            for (var s = 1; changed != 0 && s < 64; s++)
            {
                if ((changed & Atspi.Bit(s)) == 0)
                {
                    continue;
                }

                var on = n.Has(s);
                ObjectEvent(bus, n, "StateChanged", Atspi.StateName(s), on ? 1 : 0, 0, zero);
                if (s == Atspi.Focused && on)
                {
                    Event(bus, n, Atspi.IEventFocus, "Focus", "", 0, 0, zero);
                }

                if (n.IsFrame && s == Atspi.Active)
                {
                    Event(bus, n, Atspi.IEventWindow, on ? "Activate" : "Deactivate", "", 0, 0, zero);
                }
            }

            if ((n.Interfaces & AtspiInterfaces.Text) != 0)
            {
                TextEvents(bus, n, old);
            }

            if ((n.Interfaces & old.Interfaces & AtspiInterfaces.Selection) != 0 && SelectedIds(n) != (old.FrozenSelection ?? SelectedIds(old)))
            {
                ObjectEvent(bus, n, "SelectionChanged", "", 0, 0, zero);
            }
        }

        LiveRegions(bus, log, next);

        // An object that appears already focused (a dialog's button, a field the page focused) is announced as focused.
        foreach (var n in log.Added.Keys.OrderBy(id => id).Select(id => next.ById.GetValueOrDefault(id)).OfType<AtspiNode>())
        {
            if (n.Has(Atspi.Focused))
            {
                ObjectEvent(bus, n, "StateChanged", "focused", 1, 0, zero);
                Event(bus, n, Atspi.IEventFocus, "Focus", "", 0, 0, zero);
            }

            if (n.IsFrame && n.Has(Atspi.Active))
            {
                Event(bus, n, Atspi.IEventWindow, "Activate", "", 0, 0, zero);
            }
        }
    }

    // The most children one holder's change tells of. A holder of very many children that changed wholesale is not told child by child.
    private const int MaxChildEvents = 64;

    // Tells of the children an object gained and lost. For a holder whose children are made as they are asked for, only the ones a client can know
    // are told of: lost children that were made, and new ones that are made now (a few).
    private void AnnounceChildren(DBusConnection bus, AtspiNode n, AtspiNode old, DBusValue zero)
    {
        if (!old.FrozenLazy && n.Lazy is null)
        {
            if (n.Children.Count == old.Children.Count && n.Children.Select(c => c.Id).SequenceEqual(old.Children.Select(c => c.Id)))
            {
                return;
            }

            var oldIds = old.Children.Select(c => c.Id).ToHashSet();
            var newIds = n.Children.Select(c => c.Id).ToHashSet();
            for (var i = old.Children.Count - 1; i >= 0; i--)
            {
                if (!newIds.Contains(old.Children[i].Id))
                {
                    ObjectEvent(bus, n, "ChildrenChanged", "remove", i, 0, Ref(old.Children[i]));
                    if (old.Children[i].IsFrame)
                    {
                        Event(bus, old.Children[i], Atspi.IEventWindow, "Destroy", "", 0, 0, zero);
                    }
                }
            }

            for (var i = 0; i < n.Children.Count; i++)
            {
                if (!oldIds.Contains(n.Children[i].Id))
                {
                    ObjectEvent(bus, n, "ChildrenChanged", "add", i, 0, Ref(n.Children[i]));
                    if (n.Children[i].IsFrame)
                    {
                        Event(bus, n.Children[i], Atspi.IEventWindow, "Create", "", 0, 0, zero);
                    }
                }
            }

            return;
        }

        if (old.FrozenLazy && n.Lazy is not null && n.ChildrenVersion == old.ChildrenVersion)
        {
            return;
        }

        // The old children a client can have seen, with the place each had.
        var seen = old.FrozenLazy ? old.FrozenMade! : old.Children;
        var removed = 0;
        foreach (var c in seen.OrderByDescending(c => old.FrozenLazy ? c.LazyIndex : old.Children.IndexOf(c)))
        {
            var kept = _live?.Current?.ById.GetValueOrDefault(c.Id);
            if (kept is not null && ReferenceEquals(kept.Parent, n))
            {
                continue;
            }

            if (_exported.ContainsKey(c.Id) && removed++ < MaxChildEvents)
            {
                ObjectEvent(bus, n, "ChildrenChanged", "remove", old.FrozenLazy ? c.LazyIndex : old.Children.IndexOf(c), 0, Ref(c));
            }
        }

        // The new children: for a lazy holder those whose element was not a child before.
        HashSet<ulong>? before = null;
        HashSet<int>? beforeIds = null;
        if (old.FrozenLazy)
        {
            before = [.. old.FrozenSources!.Select(m => m.Key)];
        }
        else
        {
            beforeIds = old.Children.Select(c => c.Id).ToHashSet();
        }

        var added = 0;
        for (var i = 0; i < n.ChildCount && added < MaxChildEvents; i++)
        {
            var key = n.Lazy is { } lazy ? lazy.SourceAt(i).Key : n.ChildAt(i)!.Source.Key;
            var isNew = before is not null ? !before.Contains(key) : !beforeIds!.Contains(n.ChildAt(i)!.Id);
            if (isNew && n.ChildAt(i) is { } child)
            {
                added++;
                ObjectEvent(bus, n, "ChildrenChanged", "add", i, 0, Ref(child));
            }
        }
    }

    private static string SelectedIds(AtspiNode container) => AtspiSnapshot.SelectedIds(container);

    // WAI-ARIA live regions: what a region says is announced as AT-SPI's Announcement event, which carries the text and its politeness, so a
    // reader speaks it without having to work out what changed from child and text events.
    private static void LiveRegions(DBusConnection bus, AtspiChangeLog log, AtspiSnapshot next)
    {
        foreach (var (region, say) in LiveAnnouncements.Compute(log, next))
        {
            Event(bus, region, Atspi.IEventObject, "Announcement", "", region.Live, 0, DBusValue.FromString(say));
        }
    }

    private static void TextEvents(DBusConnection bus, AtspiNode n, AtspiNode old)
    {
        var a = TextOf(old);
        var b = TextOf(n);
        if (a != b)
        {
            var p = 0;
            while (p < a.Length && p < b.Length && a[p] == b[p])
            {
                p++;
            }

            var s = 0;
            while (s < a.Length - p && s < b.Length - p && a[a.Length - 1 - s] == b[b.Length - 1 - s])
            {
                s++;
            }

            var removed = a[p..(a.Length - s)];
            var added = b[p..(b.Length - s)];
            if (removed.Length > 0)
            {
                ObjectEvent(bus, n, "TextChanged", "delete", p, removed.Length, DBusValue.FromString(removed));
            }

            if (added.Length > 0)
            {
                ObjectEvent(bus, n, "TextChanged", "insert", p, added.Length, DBusValue.FromString(added));
            }
        }

        if ((n.IsTextControl || n.IsEditingHost) && n.Has(Atspi.Focused))
        {
            if (n.Caret != old.Caret || (n.Has(Atspi.Focused) && !old.Has(Atspi.Focused)))
            {
                ObjectEvent(bus, n, "TextCaretMoved", "", n.Caret, 0, DBusValue.FromInt32(0));
            }

            if (n.SelectionStart != old.SelectionStart || n.SelectionEnd != old.SelectionEnd)
            {
                ObjectEvent(bus, n, "TextSelectionChanged", "", 0, 0, DBusValue.FromInt32(0));
            }
        }
    }

    // ---- What the handlers ask the page to do, always as the page's own input ----

    public static (int X, int Y, int W, int H) Extents(AtspiNode n, uint coordType)
    {
        var b = n.Box;
        var win = n.Window;
        if (coordType == 0 && win is not null)
        {
            return (b.X + win.Window.X, b.Y + win.Window.Y, b.W, b.H);
        }

        if (coordType == 2 && n.Parent is { } p && !p.IsApplication)
        {
            return (b.X - p.Box.X, b.Y - p.Box.Y, b.W, b.H);
        }

        return b;
    }

    public static bool Contains(AtspiNode n, int x, int y, uint coordType)
    {
        var e = Extents(n, coordType);
        return x >= e.X && y >= e.Y && x < e.X + e.W && y < e.Y + e.H;
    }

    public static AtspiNode? At(AtspiNode n, int x, int y, uint coordType)
    {
        if (!Contains(n, x, y, coordType))
        {
            return null;
        }

        if (n.Lazy is not null && coordType != 2)
        {
            // Window pixels are what the page's boxes are in.
            var (lx, ly) = coordType == 0 && n.Window is { } win ? (x - win.Window.X, y - win.Window.Y) : (x, y);
            if (n.ChildAtPoint(lx, ly) is { } found)
            {
                return At(found, x, y, coordType) ?? n;
            }
        }

        for (var i = n.Children.Count - 1; i >= 0; i--)
        {
            if (At(n.Children[i], x, y, coordType) is { } hit)
            {
                return hit;
            }
        }

        return n;
    }

    public bool GrabFocus(AtspiNode n) => PageActions.GrabFocus(n, MarkDirty);

    public bool DoAction(AtspiNode n) => PageActions.Press(n, MarkDirty);

    public bool ReplaceText(AtspiNode n, string text, int caret) => PageActions.ReplaceText(n, text, caret, MarkDirty);

    public bool SetSelection(AtspiNode n, int start, int end) => PageActions.SetSelection(n, start, end, MarkDirty);

    public bool Edit(AtspiNode n, int start, int end, string text, int caret) => PageActions.Edit(n, start, end, text, caret, MarkDirty);

    public bool Clipboard(AtspiNode n, string action, int start, int end, int pos) => PageActions.Clipboard(n, action, start, end, pos, MarkDirty);
}
