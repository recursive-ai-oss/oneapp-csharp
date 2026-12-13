namespace OneApp.Accessibility;

/// <summary>
/// The picture of an app's accessibility objects that a bridge keeps, brought up to date at each look. A look patches the picture in place when
/// what changed is something it can follow object by object (form text, focus, edits OneHtml reports as changes of the accessibility tree) and
/// builds it afresh otherwise; either way the changes are noted for the bridge to announce, which is what a screen reader hears.
/// </summary>
internal sealed class AtspiLive(AppHost host, string appName, Func<string, int> idOf, bool lazy = false, int lazyMinimum = AtspiSnapshot.DefaultLazyMinimum, bool atspi = false)
{
    private AtspiChangeLog? _pending;

    /// <summary>The picture as it is now; null before the first look.</summary>
    public AtspiSnapshot? Current { get; private set; }

    /// <summary>How many looks patched the picture in place.</summary>
    public int Patches { get; private set; }

    /// <summary>How many looks built the whole picture (the first one included).</summary>
    public int Rebuilds { get; private set; }

    /// <summary>Why the latest look that built the whole picture did, or empty for the first.</summary>
    public string LastRebuildReason { get; private set; } = "";

    /// <summary>How many objects were worked out from the page since the start, by patches and builds together.</summary>
    public long ObjectsBuilt { get; private set; }

    /// <summary>Looks at the pages and brings <see cref="Current"/> up to date, noting what changed.</summary>
    public AtspiSnapshot Refresh()
    {
        if (Current is null)
        {
            Current = Build();
            _pending = new AtspiChangeLog();
            return Current;
        }

        var log = _pending ??= new AtspiChangeLog();
        var before = Current.ObjectsBuilt;
        string reason;
        try
        {
            if (Current.TryPatch(log, out reason))
            {
                Patches++;
                ObjectsBuilt += Current.ObjectsBuilt - before;
                return Current;
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // The picture may be half changed; it is thrown away, and the log says what was done to it up to here.
            reason = "patching failed: " + e.Message;
            ObjectsBuilt += Current.ObjectsBuilt - before;
        }

        var next = Build();
        if (lazy)
        {
            // Two pictures are compared object by object, so both have all their objects.
            Current.MakeAllObjects();
            next.MakeAllObjects();
        }

        _pending = AtspiChangeLog.Between(Current, log, next);
        Current = next;
        LastRebuildReason = reason;
        return next;
    }

    private AtspiSnapshot Build()
    {
        var s = AtspiSnapshot.Build(host, appName, idOf, lazy, lazyMinimum, atspi);
        Rebuilds++;
        ObjectsBuilt += s.ObjectsBuilt;
        return s;
    }

    /// <summary>What changed since the last call (or since the first look), and starts a new record.</summary>
    public AtspiChangeLog TakeChanges()
    {
        var p = _pending ?? new AtspiChangeLog();
        _pending = new AtspiChangeLog();
        return p;
    }

    /// <summary>Whether anything changed that has not been taken yet.</summary>
    public bool HasChanges => _pending is { } p && (!p.IsEmpty || p.FocusNoted);

    /// <summary>Forgets the picture, so the next look builds it and announces nothing.</summary>
    public void Reset()
    {
        Current = null;
        _pending = null;
    }
}
