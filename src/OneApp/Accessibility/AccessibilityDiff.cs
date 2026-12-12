using OnePlatform.Accessibility;

namespace OneApp.Accessibility;

/// <summary>One thing a client should hear about: what kind, which node, and which window's tree it is in.</summary>
internal readonly record struct AccessibilityChange(AccessibilityNotificationKind Kind, int Id, AppWindow? Window, string? Text = null, bool Assertive = false);

/// <summary>Compares two pictures of an app and lists what changed between them, in the terms <see cref="WindowAccessibility"/> reports.</summary>
internal static class AccessibilityDiff
{
    // States a client hears about as value or state changes. Focus has its own notification and a window's active state is not a node's.
    private const ulong Ignored = (1UL << Atspi.Focused) | (1UL << Atspi.Active);

    /// <summary>What changed between two pictures built on their own.</summary>
    public static List<AccessibilityChange> Compare(AtspiSnapshot prev, AtspiSnapshot next) => Compare(AtspiChangeLog.Between(prev, null, next), next);

    public static List<AccessibilityChange> Compare(AtspiChangeLog log, AtspiSnapshot next)
    {
        var list = new List<AccessibilityChange>();
        foreach (var (id, old) in log.Before)
        {
            if (!next.ById.TryGetValue(id, out var n) || n.IsApplication || n.IsFrame)
            {
                continue;
            }

            // A holder with very many children has its list kept as a version instead of copied.
            var structure = old.FrozenLazy || n.Lazy is not null
                ? !old.FrozenLazy || n.Lazy is null || n.ChildrenVersion != old.ChildrenVersion
                : !n.Children.Select(c => c.Id).SequenceEqual(old.Children.Select(c => c.Id));
            if (structure)
            {
                list.Add(new(AccessibilityNotificationKind.StructureChanged, n.Id, n.Window));
            }

            if (n.Name != old.Name)
            {
                list.Add(new(AccessibilityNotificationKind.NameChanged, n.Id, n.Window));
            }

            var textChanged = (n.IsTextControl || n.IsEditingHost) && AtspiBridge.TextOf(n) != AtspiBridge.TextOf(old);
            var rangeChanged = (n.Interfaces & AtspiInterfaces.Value) != 0 && n.ValueNow != old.ValueNow;
            if (textChanged || rangeChanged)
            {
                list.Add(new(AccessibilityNotificationKind.ValueChanged, n.Id, n.Window));
            }

            if ((n.States & ~Ignored) != (old.States & ~Ignored))
            {
                list.Add(new(AccessibilityNotificationKind.StatesChanged, n.Id, n.Window));
            }

            if ((n.IsTextControl || n.IsEditingHost) && (n.SelectionStart != old.SelectionStart || n.SelectionEnd != old.SelectionEnd))
            {
                list.Add(new(AccessibilityNotificationKind.SelectionChanged, n.Id, n.Window));
            }
        }

        if (next.Focused is { } f && f.Id != log.FocusedBefore?.Id)
        {
            list.Add(new(AccessibilityNotificationKind.FocusChanged, f.Id, f.Window));
        }
        else if (next.Focused is null && log.FocusedBefore is { } lost)
        {
            // Focus left the page's elements (the focused one went away or was disabled): it rests on the window's content again.
            var top = lost;
            while (top.Parent is { IsFrame: false, IsApplication: false } up)
            {
                top = up;
            }

            if (next.ById.ContainsKey(top.Id))
            {
                list.Add(new(AccessibilityNotificationKind.FocusChanged, top.Id, top.Window));
            }
        }

        // Live regions: the region's own change event goes to clients that follow live regions (UI Automation), and what it says now goes through the
        // system's notification channel, which every screen reader listens to.
        foreach (var (region, text) in LiveAnnouncements.Compute(log, next))
        {
            list.Add(new(AccessibilityNotificationKind.LiveRegionChanged, region.Id, region.Window));
            list.Add(new(AccessibilityNotificationKind.Announcement, region.Id, region.Window, text, region.Live == 2));
        }

        return list;
    }
}
