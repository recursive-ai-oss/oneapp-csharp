using System.Runtime.Versioning;
using System.Runtime.InteropServices.JavaScript;
using OneApp.Browser.Internal;

namespace OneApp.Browser;

/// <summary>
/// The custom element one component instance lives in. A component keeps it to send events out to the page; the page listens with
/// <c>element.addEventListener(type, ...)</c> like for any other element.
/// </summary>
[SupportedOSPlatform("browser")]
public sealed class ElementHost
{
    private JSObject? _element;
    private JSObject? _root;
    private bool _invalid;

    internal ElementHost(int id) => Id = id;

    /// <summary>
    /// The custom element this component instance lives in (<c>document.createElement(tag)</c>'s result, the object <c>customElements.define</c> upgraded).
    /// Valid from the moment this host exists, so inside <see cref="ElementOptions{T}.ElementProxies"/> and the <c>create</c> factory too, until the
    /// element is unmounted: it has stayed disconnected from the document, or hot reload mounted it again. Then it is disposed and this throws.
    /// The element is not unmounted by a move within the document (the custom elements spec disconnects and reconnects it).
    /// Reconnecting an unmounted element mounts a new component with a new <see cref="ElementHost"/> (and a new <see cref="Id"/>); this one stays invalid.
    /// Call on the UI thread.
    /// </summary>
    /// <exception cref="InvalidOperationException">The element was unmounted.</exception>
    public JSObject Element => _element ??= Live(Interop.HostElement(Id));

    /// <summary>
    /// The node this component's nodes are added to: the element's shadow root when <see cref="ElementOptions{T}.ShadowDom"/> is
    /// <see langword="true"/> (the default), otherwise the element itself. Valid and invalidated exactly like <see cref="Element"/>. Call on the UI thread.
    /// </summary>
    /// <exception cref="InvalidOperationException">The element was unmounted.</exception>
    public JSObject RenderRoot => _root ??= Live(Interop.HostRoot(Id));

    private JSObject Live(JSObject? value) =>
        value is not null && !_invalid ? value : throw new InvalidOperationException("The element was unmounted; a reconnected element has a new ElementHost.");

    internal void Invalidate()
    {
        _invalid = true;
        _element?.Dispose();
        _root?.Dispose();
        _element = _root = null;
    }

    /// <summary>
    /// Whether the element is the page's fullscreen element (or holds it): what the Fullscreen API says now, so it also follows the person leaving with Escape.
    /// Call on the UI thread.
    /// </summary>
    public bool IsFullscreen => Interop.IsFullscreen(Id);

    /// <summary>
    /// Makes the element fill the screen, or leaves fullscreen, through the browser's Fullscreen API. The browser only allows entering from a user
    /// gesture such as a click handler, so call this from one. Call on the UI thread.
    /// </summary>
    /// <param name="fullscreen">True to enter, false to leave.</param>
    /// <returns>A task that completes when the browser has agreed.</returns>
    /// <exception cref="JSException">The browser refused (no user gesture, or fullscreen is not allowed here).</exception>
    public Task SetFullscreenAsync(bool fullscreen) => Interop.SetFullscreen(Id, fullscreen);

    /// <summary>The id the bridge gave this element; the first argument of <c>nodeOf(host, node)</c> exported by <c>oneui-browser.js</c>.</summary>
    public int Id { get; }

    /// <summary>
    /// The real DOM node a component's change set named by <paramref name="node"/> (the id a template's <c>ref</c> or an <c>IElementProxyHost</c> sees), for a
    /// proxy that calls methods or reads properties of a script-defined element. Call on the UI thread.
    /// </summary>
    /// <param name="node">The node id.</param>
    /// <returns>The node, or <see langword="null"/> when it does not exist (not created yet, or removed).</returns>
    public JSObject? NodeOf(int node) => Interop.NodeOf(Id, node);

    /// <summary>
    /// Dispatches a <c>CustomEvent</c> on the custom element. It bubbles and is composed, so it crosses the shadow root and a page can
    /// listen on any ancestor. Call on the UI thread (the only thread in the browser).
    /// </summary>
    /// <param name="type">The event type, for example <c>"todo-added"</c>.</param>
    /// <param name="detail">The event's <c>detail</c> as a string, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    public void Emit(string type, string? detail = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        Interop.Emit(Id, type, detail);
    }

    /// <summary>
    /// Like <see cref="Emit"/>, but the event's <c>detail</c> is the value parsed from <paramref name="detailJson"/>, so a page sees an
    /// object rather than a string. Call on the UI thread.
    /// </summary>
    /// <param name="type">The event type.</param>
    /// <param name="detailJson">Valid JSON text.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void EmitJson(string type, string detailJson)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(detailJson);
        Interop.EmitJson(Id, type, detailJson);
    }
}
