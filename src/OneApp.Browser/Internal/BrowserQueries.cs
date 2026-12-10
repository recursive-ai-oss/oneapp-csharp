using System.Runtime.Versioning;
using OneUI.Components;

namespace OneApp.Browser.Internal;

/// <summary>Layout and focus questions answered by the real DOM, through the bridge. Layout is the browser's own, so these are exact.</summary>
[SupportedOSPlatform("browser")]
internal sealed class BrowserQueries(int host) : IDocumentQueries
{
    public DomSize GetViewportSize()
    {
        double[] v = Interop.QueryViewport(host);
        return v.Length == 2 ? new DomSize(v[0], v[1]) : default;
    }

    public DomRect? GetBoundingClientRect(int node)
    {
        double[] r = Interop.QueryRect(host, node);
        return r.Length == 4 ? new DomRect(r[0], r[1], r[2], r[3]) : null;
    }

    public ScrollMetrics? GetScrollMetrics(int node)
    {
        double[] s = Interop.QueryScroll(host, node);
        return s.Length == 6 ? new ScrollMetrics(s[0], s[1], s[2], s[3], s[4], s[5]) : null;
    }

    public IReadOnlyList<int> GetTabbableNodes(int root)
    {
        double[] ids = Interop.QueryTabbable(host, root);
        var list = new int[ids.Length];
        for (int i = 0; i < ids.Length; i++)
        {
            list[i] = (int)ids[i];
        }

        return list;
    }

    public int GetActiveElement() => Interop.QueryActive(host);

    public bool Contains(int ancestor, int node) => Interop.QueryContains(host, ancestor, node);

    public bool IsInert(int node) => Interop.QueryInert(host, node);

    public ElementState? GetElementState(int node)
    {
        string[] s = Interop.QueryElementState(host, node);
        if (s.Length != 8)
        {
            return new ElementState(Connected: false);
        }

        return new ElementState(s[0] == "1", s[1] == "1", s[2] == "1", s[3] == "1", s[4].Length == 0 ? null : s[4], s[5] == "1", s[6], s[7] == "1");
    }
}
