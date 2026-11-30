using System.Runtime.Versioning;
using OneUI.Components;

namespace OneApp.Browser.Internal;

/// <summary>The change-set sink of one custom element: packs each commit and hands it to the bridge, which applies it to the real DOM.</summary>
[SupportedOSPlatform("browser")]
internal sealed class BrowserSink(int host) : IChangeSink, IDocumentQueries
{
    private readonly ChangeEncoder _encoder = new();

    private readonly BrowserQueries _queries = new(host);

    public void Apply(ChangeSet changes) => Interop.Apply(host, _encoder.Encode(changes));

    public DomSize GetViewportSize() => _queries.GetViewportSize();

    public DomRect? GetBoundingClientRect(int node) => _queries.GetBoundingClientRect(node);

    public ScrollMetrics? GetScrollMetrics(int node) => _queries.GetScrollMetrics(node);

    public IReadOnlyList<int> GetTabbableNodes(int root) => _queries.GetTabbableNodes(root);

    public int GetActiveElement() => _queries.GetActiveElement();

    public bool Contains(int ancestor, int node) => _queries.Contains(ancestor, node);

    public bool IsInert(int node) => _queries.IsInert(node);
}
