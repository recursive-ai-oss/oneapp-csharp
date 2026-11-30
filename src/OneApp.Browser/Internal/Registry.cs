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
        var context = new UiContext(sink) { Scheduler = BrowserScheduler.Instance, Diagnostics = static message => Console.Error.WriteLine("OneApp.Browser: " + message) };
        T component = create(new ElementHost(host));
        var setters = options.Params;
        return new Instance(context, component, (name, value) =>
        {
            if (setters.TryGetValue(name, out Action<T, string?>? set))
            {
                set(component, value);
            }
        });
    }
}

/// <summary>The state of one custom element: its context and its component.</summary>
internal sealed class Instance(UiContext context, Component component, Action<string, string?> setParam)
{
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
    private static readonly Dictionary<int, Instance> Instances = [];

    public static void Add(string tag, Definition definition)
    {
        if (!Definitions.TryAdd(tag, definition))
        {
            throw new ArgumentException($"The tag '{tag}' is already defined.", nameof(tag));
        }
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

    public static void Destroy(int host) => Instances.Remove(host);
}
