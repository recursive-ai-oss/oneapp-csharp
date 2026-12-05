using System.Runtime.Versioning;
using OneApp.Browser.Internal;
using OneUI.Components;

namespace OneApp.Browser;

/// <summary>Registers components as custom elements. Call from <c>Main</c> of a <c>browser-wasm</c> app.</summary>
[SupportedOSPlatform("browser")]
public static class BrowserApp
{
    /// <summary>
    /// Registers a top-level component as a custom element (<c>customElements.define</c>). Every element of that tag, now in the page or
    /// added later, gets its own <see cref="UiContext"/> and its own component from <paramref name="create"/>: it is mounted when the
    /// element connects to a document, unmounted (its <c>OnDisposed</c> runs, its nodes go) when it stays disconnected, and mounted
    /// again if it connects again. Must be called on the UI thread, once per tag, before the page expects the element.
    /// </summary>
    /// <typeparam name="T">The component type.</typeparam>
    /// <param name="tagName">The custom element's tag: lower case, with a hyphen, as the HTML specification requires (<c>"oneui-todo"</c>).</param>
    /// <param name="create">Creates a component for one element. The <see cref="ElementHost"/> lets it send events to the page.</param>
    /// <param name="configure">Maps attributes to parameters and chooses shadow or light DOM; <see langword="null"/> for the defaults (shadow DOM, no parameters).</param>
    /// <exception cref="ArgumentException">The tag is not a valid custom element name, or is already defined.</exception>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Define<T>(string tagName, Func<ElementHost, T> create, Action<ElementOptions<T>>? configure = null)
        where T : Component
    {
        ArgumentNullException.ThrowIfNull(tagName);
        ArgumentNullException.ThrowIfNull(create);
        var options = new ElementOptions<T>();
        configure?.Invoke(options);
        Registry.Add(tagName, new Definition<T>(create, options));
        Interop.Define(tagName, options.ShadowDom, [.. options.Params.Keys]);
    }

    /// <summary>
    /// Defines a top-level component once, for every host: in <paramref name="registry"/>, from which a native host offers it to a script runtime
    /// or a window, and as a browser custom element, as <see cref="Define{T}(string, Func{ElementHost, T}, Action{ElementOptions{T}}?)"/> does.
    /// The component is made without an <see cref="ElementHost"/>, so it cannot send events to the page; use the other overload for that.
    /// Must be called on the UI thread, once per tag.
    /// </summary>
    /// <typeparam name="T">The component type.</typeparam>
    /// <param name="registry">The registry that checks the tag (a valid custom element name, not yet defined) and keeps the factory.</param>
    /// <param name="tagName">The custom element's tag, <c>"oneui-todo"</c>.</param>
    /// <param name="create">Makes a component for one element.</param>
    /// <param name="configure">Maps attributes to parameters and chooses shadow or light DOM; <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentException">The tag is not a valid custom element name, or is already defined in the registry or in the page.</exception>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Define<T>(ComponentRegistry registry, string tagName, Func<T> create, Action<ElementOptions<T>>? configure = null)
        where T : Component
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(tagName);
        ArgumentNullException.ThrowIfNull(create);
        registry.Define(tagName, create);
        Define(tagName, _ => create(), configure);
    }

    /// <summary>
    /// Defines every component of <paramref name="registry"/> as a browser custom element with the defaults (shadow DOM, no parameters), for
    /// the tags not yet defined in the page. Must be called on the UI thread.
    /// </summary>
    /// <param name="registry">The registry, usually filled by shared code that also runs natively.</param>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
    public static void DefineAll(ComponentRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        foreach (string tag in registry.Tags)
        {
            Define(tag, _ => registry.Create(tag));
        }
    }
}
