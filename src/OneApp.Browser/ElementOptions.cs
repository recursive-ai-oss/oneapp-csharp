using System.Globalization;
using OneUI.Components;

namespace OneApp.Browser;

/// <summary>
/// How a component is exposed as a custom element: which attributes (and the matching camel-case properties) set which
/// <c>[Param]</c> of the component, and whether it renders into a shadow root. Built by the callback passed to
/// <see cref="BrowserApp.Define{T}(string, Func{ElementHost, T}, Action{ElementOptions{T}}?)"/>.
/// </summary>
/// <typeparam name="T">The component type.</typeparam>
public sealed class ElementOptions<T>
    where T : Component
{
    private readonly Dictionary<string, Action<T, string?>> _params = new(StringComparer.Ordinal);

    /// <summary>
    /// Whether the component renders into an open shadow root (the default), so its scoped CSS cannot leak into the page and the
    /// page's CSS cannot leak in. When <see langword="false"/> it renders into the element itself (light DOM), and its style sheets
    /// are <c>&lt;style&gt;</c> elements inside the element, which still apply to the whole document.
    /// </summary>
    public bool ShadowDom { get; set; } = true;

    /// <summary>
    /// Gives each element's component the typed proxies for script-defined custom elements in its template (see <c>IElementProxyHost</c>). It is called
    /// once per element, before the component is made, with that element's <see cref="ElementHost"/>; the host it returns is assigned to the element's
    /// <see cref="UiContext.ElementProxies"/>. The browser has the real elements, so a proxy library resolves a node with <see cref="ElementHost.NodeOf"/>.
    /// <see langword="null"/> (the default) offers none, and a template that needs one fails when it mounts.
    /// </summary>
    public Func<ElementHost, IElementProxyHost>? ElementProxies { get; set; }

    internal IReadOnlyDictionary<string, Action<T, string?>> Params => _params;

    /// <summary>
    /// Maps an attribute, and the property named like it in camel case (<c>due-date</c> and <c>dueDate</c>), to a setter. The setter
    /// receives the attribute's text, or <see langword="null"/> when the attribute is removed or the property set to <c>null</c> or
    /// <c>undefined</c>. It runs before the component is mounted for the values present when the element connects, and on the UI
    /// thread afterwards.
    /// </summary>
    /// <param name="attribute">The attribute name: lower case letters, digits and hyphens.</param>
    /// <param name="set">Assigns the component's parameter.</param>
    /// <returns>These options.</returns>
    /// <exception cref="ArgumentException">The name is empty, has other characters, or is already mapped.</exception>
    public ElementOptions<T> Param(string attribute, Action<T, string?> set)
    {
        ArgumentNullException.ThrowIfNull(attribute);
        ArgumentNullException.ThrowIfNull(set);
        if (attribute.Length == 0 || attribute.Any(ch => !(ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '-')) || attribute[0] is >= '0' and <= '9' or '-')
        {
            throw new ArgumentException($"'{attribute}' is not a valid attribute name for a parameter: use lower case letters, digits and hyphens, starting with a letter.", nameof(attribute));
        }

        if (!_params.TryAdd(attribute, set))
        {
            throw new ArgumentException($"The attribute '{attribute}' is already mapped.", nameof(attribute));
        }

        return this;
    }

    /// <summary>Maps a string parameter; a removed attribute sets the empty string.</summary>
    /// <param name="attribute">See <see cref="Param"/>.</param>
    /// <param name="set">Assigns the component's parameter.</param>
    /// <returns>These options.</returns>
    public ElementOptions<T> StringParam(string attribute, Action<T, string> set)
    {
        ArgumentNullException.ThrowIfNull(set);
        return Param(attribute, (c, v) => set(c, v ?? ""));
    }

    /// <summary>Maps a boolean parameter the way HTML boolean attributes work: present is true unless its text is <c>false</c>; a property takes <c>true</c> or <c>false</c>.</summary>
    /// <param name="attribute">See <see cref="Param"/>.</param>
    /// <param name="set">Assigns the component's parameter.</param>
    /// <returns>These options.</returns>
    public ElementOptions<T> BoolParam(string attribute, Action<T, bool> set)
    {
        ArgumentNullException.ThrowIfNull(set);
        return Param(attribute, (c, v) => set(c, v is not null && !string.Equals(v, "false", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Maps an integer parameter, parsed with the invariant culture; a removed or unparsable value sets 0.</summary>
    /// <param name="attribute">See <see cref="Param"/>.</param>
    /// <param name="set">Assigns the component's parameter.</param>
    /// <returns>These options.</returns>
    public ElementOptions<T> Int32Param(string attribute, Action<T, int> set)
    {
        ArgumentNullException.ThrowIfNull(set);
        return Param(attribute, (c, v) => set(c, int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0));
    }

    /// <summary>Maps a floating-point parameter, parsed with the invariant culture; a removed or unparsable value sets 0.</summary>
    /// <param name="attribute">See <see cref="Param"/>.</param>
    /// <param name="set">Assigns the component's parameter.</param>
    /// <returns>These options.</returns>
    public ElementOptions<T> DoubleParam(string attribute, Action<T, double> set)
    {
        ArgumentNullException.ThrowIfNull(set);
        return Param(attribute, (c, v) => set(c, double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) ? n : 0));
    }
}
