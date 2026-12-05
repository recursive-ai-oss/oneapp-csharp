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
    internal ElementHost(int id) => Id = id;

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
