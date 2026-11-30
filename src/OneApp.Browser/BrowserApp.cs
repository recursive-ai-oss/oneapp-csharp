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
        if (!IsCustomElementName(tagName))
        {
            throw new ArgumentException($"'{tagName}' is not a valid custom element name: it needs a lower case letter first, a hyphen, and only lower case letters, digits, hyphens, dots and underscores.", nameof(tagName));
        }

        var options = new ElementOptions<T>();
        configure?.Invoke(options);
        Registry.Add(tagName, new Definition<T>(create, options));
        Interop.Define(tagName, options.ShadowDom, [.. options.Params.Keys]);
    }

    private static bool IsCustomElementName(string name)
    {
        if (name.Length == 0 || name[0] is not (>= 'a' and <= 'z') || !name.Contains('-'))
        {
            return false;
        }

        // The reserved names of the HTML specification.
        if (name is "annotation-xml" or "color-profile" or "font-face" or "font-face-src" or "font-face-uri" or "font-face-format" or "font-face-name" or "missing-glyph")
        {
            return false;
        }

        return name.All(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '.' or '_');
    }
}
