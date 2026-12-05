using System.Runtime.Versioning;
using OneUI.Components;

namespace OneApp.Browser.Internal;

/// <summary>The change-set sink of one custom element: packs each commit and hands it to the bridge, which applies it to the real DOM.</summary>
[SupportedOSPlatform("browser")]
internal sealed class BrowserSink(int host) : IChangeSink, IDocumentQueries
{
    private readonly ChangeEncoder _encoder = new();

    private readonly BrowserQueries _queries = new(host);

    /// <summary>Called after a commit that removed nodes has been applied, so the element's proxies can drop the ones that went with them.</summary>
    public Action? AfterRemove { get; set; }

    public void Apply(ChangeSet changes)
    {
        Interop.Apply(host, _encoder.Encode(changes));
        if (AfterRemove is { } after)
        {
            foreach (Change c in changes.Changes)
            {
                if (c.Kind == ChangeKind.Remove)
                {
                    after();
                    break;
                }
            }
        }
    }

    public DomSize GetViewportSize() => _queries.GetViewportSize();

    public DomRect? GetBoundingClientRect(int node) => _queries.GetBoundingClientRect(node);

    public ScrollMetrics? GetScrollMetrics(int node) => _queries.GetScrollMetrics(node);

    public IReadOnlyList<int> GetTabbableNodes(int root) => _queries.GetTabbableNodes(root);

    public int GetActiveElement() => _queries.GetActiveElement();

    public bool Contains(int ancestor, int node) => _queries.Contains(ancestor, node);

    public bool IsInert(int node) => _queries.IsInert(node);
}
