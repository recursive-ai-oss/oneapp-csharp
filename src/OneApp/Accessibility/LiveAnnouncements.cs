namespace OneApp.Accessibility;

/// <summary>
/// What a screen reader should say when live regions change between two pictures of an app (WAI-ARIA live regions; the roles alert, status and
/// log imply one). The whole of an atomic region is said, otherwise what was added (<c>aria-relevant</c> "additions" or "text", the default). A
/// region that appears already holding content is said only when it is an alert, as browsers do. Regions inside another live region are said by it.
/// </summary>
internal static class LiveAnnouncements
{
    public static List<(AtspiNode Region, string Text)> Compute(AtspiChangeLog log, AtspiSnapshot next)
    {
        var said = new List<(AtspiNode, string)>();
        var ids = log.Before.Keys.Concat(log.Added.Keys).OrderBy(id => id);
        foreach (var id in ids)
        {
            if (!next.ById.TryGetValue(id, out var r) || r.Live == 0 || r.LiveBusy || HasLiveAncestor(r))
            {
                continue;
            }

            string say;
            if (log.Before.TryGetValue(id, out var old))
            {
                if (old.Live == 0 || old.Spoken == r.Spoken)
                {
                    continue;
                }

                say = r.Atomic ? r.Spoken : Added(old.Spoken, r.Spoken, r.Relevant);
            }
            else
            {
                say = r.Live == 2 || r.AriaRole == "alert" ? r.Spoken : "";
            }

            if (!string.IsNullOrWhiteSpace(say))
            {
                said.Add((r, say.Trim()));
            }
        }

        return said;
    }

    private static bool HasLiveAncestor(AtspiNode n)
    {
        for (var p = n.Parent; p is not null; p = p.Parent)
        {
            if (p.Live > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static string Added(string a, string b, string relevant)
    {
        if (!relevant.Contains("additions", StringComparison.Ordinal) && !relevant.Contains("text", StringComparison.Ordinal) && !relevant.Contains("all", StringComparison.Ordinal))
        {
            return "";
        }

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

        return b[p..(b.Length - s)];
    }
}
