using System.Runtime.Versioning;
using OneUI.Components;

namespace OneApp.Browser.Internal;

/// <summary>One registered tag: makes the per-element state.</summary>
[SupportedOSPlatform("browser")]
internal abstract class Definition
{
    public abstract Instance Create(int host);
}

[SupportedOSPlatform("browser")]
internal sealed class Definition<T>(Func<ElementHost, T> create, ElementOptions<T> options) : Definition
    where T : Component
{
    public override Instance Create(int host)
    {
        var sink = new BrowserSink(host);
        var context = new UiContext(sink) { Scheduler = BrowserScheduler.Instance, Diagnostics = static message => ContextDiagnostics.Report(message, Console.Error) };
        // The browser fires blur and focusout at a focused element while it is removed, inside the commit; the context keeps that node's
        // handlers for it until the commit is done.
        sink.AfterRemove = context.ReleaseRemovedListeners;
        var element = new ElementHost(host);
        // Set before the component is made or mounted: a template that reads a typed proxy asks for it at mount time.
        if (options.ElementProxies?.Invoke(element) is { } proxies)
        {
            var cache = new ProxyCache(proxies, node => Interop.HasNode(host, node));
            context.ElementProxies = cache;
            sink.AfterRemove += cache.Prune;
        }

        T component = create(element);
        var setters = options.Params;
        return new Instance(context, component, element, (name, value) =>
        {
            if (setters.TryGetValue(name, out Action<T, string?>? set))
            {
                set(component, value);
            }
        });
    }
}

/// <summary>The state of one custom element: its context and its component.</summary>
internal sealed class Instance(UiContext context, Component component, ElementHost element, Action<string, string?> setParam)
{
    public ElementHost Element { get; } = element;

    public UiContext Context { get; } = context;

    public Component Component { get; } = component;

    public Action<string, string?> SetParam { get; } = setParam;

    public bool Mounted { get; set; }
}

/// <summary>The registered tags and the live elements, by the ids the bridge uses.</summary>
[SupportedOSPlatform("browser")]
internal static class Registry
{
    private static readonly Dictionary<string, Definition> Definitions = new(StringComparer.Ordinal);

    // Tag names are validated, and duplicates found, by OneUI's registry, so the browser and a native host agree on what a tag may be.
    private static readonly ComponentRegistry Names = new();
    private static readonly Dictionary<int, Instance> Instances = [];

    public static void Add(string tag, Definition definition)
    {
        Names.Define(tag, static () => throw new InvalidOperationException("Created through the bridge, not the registry."));
        Definitions.Add(tag, definition);
    }

    public static void Create(string tag, int host)
    {
        if (!Definitions.TryGetValue(tag, out Definition? d))
        {
            throw new InvalidOperationException($"The tag '{tag}' is not defined.");
        }

        Instances.Add(host, d.Create(host));
    }

    public static Instance Get(int host) =>
        Instances.TryGetValue(host, out Instance? i) ? i : throw new InvalidOperationException($"Element {host} does not exist.");

    public static void Destroy(int host)
    {
        if (Instances.Remove(host, out Instance? i))
        {
            i.Element.Invalidate();
        }
    }
}

/// <summary>
/// One proxy per node for the component model, whatever the app's proxy host does: it asks the host once per node, hands the same object back
/// afterwards, and drops it (disposing it when it is <see cref="IDisposable"/>) once the node is gone from the document, so a list that adds and
/// removes rows does not grow it.
/// </summary>
internal sealed class ProxyCache(IElementProxyHost inner, Func<int, bool> exists) : IElementProxyHost
{
    private readonly Dictionary<int, object> _proxies = [];

    public int Count => _proxies.Count;

    public object GetProxy(int node, string tag)
    {
        if (!_proxies.TryGetValue(node, out object? p))
        {
            _proxies[node] = p = inner.GetProxy(node, tag);
        }

        return p;
    }

    /// <summary>Drops the proxies of nodes that no longer exist. Called after a commit that removed nodes.</summary>
    public void Prune()
    {
        if (_proxies.Count == 0)
        {
            return;
        }

        List<int>? gone = null;
        foreach (int node in _proxies.Keys)
        {
            if (!exists(node))
            {
                (gone ??= []).Add(node);
            }
        }

        if (gone is null)
        {
            return;
        }

        foreach (int node in gone)
        {
            if (_proxies.Remove(node, out object? p) && p is IDisposable d)
            {
                d.Dispose();
            }
        }
    }
}
