namespace OneApp.Accessibility;

/// <summary>
/// What changed in the picture of the app since a point in time, as the bridges announce it: objects that changed (as they were before), objects
/// that appeared, objects that went away (as they were), and which object had the focus. Kept by <see cref="AtspiLive"/> until the bridge has
/// announced it, so several looks between two announcements are told as one change.
/// </summary>
internal sealed class AtspiChangeLog
{
    /// <summary>Objects that existed at the start and changed since: a copy of each as it was.</summary>
    public readonly Dictionary<int, AtspiNode> Before = [];

    /// <summary>Objects made since the start.</summary>
    public readonly Dictionary<int, AtspiNode> Added = [];

    /// <summary>Objects that existed at the start and are gone, as they were.</summary>
    public readonly Dictionary<int, AtspiNode> Removed = [];

    /// <summary>The object with the keyboard focus at the start.</summary>
    public AtspiNode? FocusedBefore;

    /// <summary>Whether <see cref="FocusedBefore"/> has been noted.</summary>
    public bool FocusNoted;

    public bool IsEmpty => Before.Count == 0 && Added.Count == 0 && Removed.Count == 0;

    /// <summary>Keeps a copy of an object as it is, before it is changed, and of the live regions and selection containers around it, whose reading and selected items depend on it.</summary>
    public void Touch(AtspiNode n)
    {
        TouchOne(n);
        for (var p = n.Parent; p is not null; p = p.Parent)
        {
            if (p.Live > 0 || (p.Interfaces & AtspiInterfaces.Selection) != 0)
            {
                TouchOne(p);
            }
        }
    }

    /// <summary>Keeps a copy of the application object as it is, before windows come or go: its list of children is what the bridges announce them from.</summary>
    public void TouchApplication(AtspiNode app)
    {
        if (!Before.ContainsKey(app.Id))
        {
            Before[app.Id] = app.Freeze();
        }
    }

    private void TouchOne(AtspiNode n)
    {
        if (!Added.ContainsKey(n.Id) && !Before.ContainsKey(n.Id) && !n.IsApplication)
        {
            Before[n.Id] = n.Freeze();
        }
    }

    public void NoteAdded(AtspiNode n)
    {
        if (Removed.Remove(n.Id, out var gone))
        {
            // The same object, taken away and made again within one change: to a client it changed.
            Before[n.Id] = gone;
        }
        else
        {
            Added[n.Id] = n;
        }
    }

    public void NoteRemoved(AtspiNode n)
    {
        if (Added.Remove(n.Id))
        {
            return;
        }

        Removed[n.Id] = Before.Remove(n.Id, out var was) ? was : n.Freeze();
    }

    /// <summary>Notes the focused object at the start, once.</summary>
    public void NoteFocus(AtspiNode? focused)
    {
        if (!FocusNoted)
        {
            FocusedBefore = focused;
            FocusNoted = true;
        }
    }

    /// <summary>What changed between the picture a bridge last announced (<paramref name="prev"/>, with <paramref name="pending"/> patched into it since, if any) and a picture built afresh.</summary>
    public static AtspiChangeLog Between(AtspiSnapshot prev, AtspiChangeLog? pending, AtspiSnapshot next)
    {
        AtspiNode? Base(int id)
        {
            if (pending is not null)
            {
                if (pending.Before.TryGetValue(id, out var b))
                {
                    return b;
                }

                if (pending.Added.ContainsKey(id))
                {
                    return null;
                }

                if (pending.Removed.TryGetValue(id, out var r))
                {
                    return r;
                }
            }

            return prev.ById.GetValueOrDefault(id);
        }

        var log = new AtspiChangeLog();
        foreach (var (id, n) in next.ById)
        {
            if (Base(id) is { } old)
            {
                log.Before[id] = old;
            }
            else
            {
                log.Added[id] = n;
            }
        }

        foreach (var id in prev.ById.Keys.Concat(pending?.Removed.Keys ?? Enumerable.Empty<int>()))
        {
            if (!next.ById.ContainsKey(id) && Base(id) is { } gone)
            {
                log.Removed[id] = gone;
            }
        }

        log.FocusedBefore = pending is { FocusNoted: true } ? pending.FocusedBefore : prev.Focused;
        log.FocusNoted = true;
        return log;
    }
}
