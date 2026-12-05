using RecursiveAI.OneHtml.Mutation;

namespace OneApp;

/// <summary>
/// Lets a library that owns custom elements (a script runtime, a web-component layer) take part in a window's component tree. Set it with
/// <see cref="AppOptions.ElementInterop"/> or <see cref="AppWindowOptions.ElementInterop"/>. Without one, nothing changes: a property other than
/// <c>value</c> and <c>checked</c> is an error, and listeners work for DOM events only.
/// </summary>
/// <remarks>
/// <para>
/// The component host forwards to the hook what a component sets on an element whose tag name has a hyphen (a custom element name,
/// HTML "valid custom element name"): property sets and listener changes. It still creates the element, sets its attributes and
/// registers DOM-event listeners as for any element, so the hook only adds to that.
/// </para>
/// <para>
/// All members are called on the UI thread, while a change set is being applied: they must not edit the component tree or call back into the
/// window's page; queue such work for the next frame instead (see <see cref="AppWindow.BeforeFrame"/>). A hook that throws fails the commit.
/// </para>
/// <para>
/// The host is the window's <see cref="OneUI.Components.UiContext.ElementProxies"/> from before the first component is built, and answers it from
/// <see cref="GetProxy"/>, so templates can use script elements that have a typed proxy (<c>ref</c> and <c>on:</c> events). Without a hook such a template
/// fails with the component model's own error.
/// </para>
/// </remarks>
public interface IElementInterop
{
    /// <summary>
    /// Called once, before the window's first component is mounted. Keep <paramref name="events"/> to raise events from custom elements.
    /// </summary>
    /// <param name="events">The way back into the components' event handlers for this window.</param>
    void Attach(IElementEvents events);

    /// <summary>A component set a DOM property on a custom element (<c>&lt;x-tabs selected="{n}"&gt;</c> compiles to a property set, not an attribute).</summary>
    /// <param name="element">The element in the window's document.</param>
    /// <param name="name">The property name as the component wrote it.</param>
    /// <param name="value">
    /// The typed value: <see langword="null"/> (the component cleared it), a <see cref="string"/>, a <see cref="bool"/> or a <see cref="double"/>
    /// (every number type the component set arrives as a double). A producer that states no type gives the text form as a string.
    /// </param>
    void SetProperty(MutableNode element, string name, object? value);

    /// <summary>
    /// Makes the typed proxy for one custom element, for templates that use a script element through a proxy class (<c>ref</c> and <c>on:</c> events;
    /// see OneUI's <c>docs/markup.md</c>). The proxy is the document's element as the hook sees it: build it around <paramref name="element"/>, which
    /// the host has already created. Called on the UI thread, once per element: the host asks only after the commit that created the
    /// element has been applied. The host keeps the object and hands it to every later request for the same element until the element is removed
    /// from the document; then it drops it and, when the proxy is <see cref="IDisposable"/>, disposes it (so a proxy can release what it holds).
    /// The default throws, so a hook without proxies leaves typed elements failing with a clear message.
    /// </summary>
    /// <param name="element">The element in the window's document.</param>
    /// <param name="tag">The element's tag name, which selects the proxy class.</param>
    /// <returns>An instance of the proxy class registered for <paramref name="tag"/>.</returns>
    /// <exception cref="InvalidOperationException">The hook provides no proxy for the tag (the default).</exception>
    object GetProxy(MutableNode element, string tag) =>
        throw new InvalidOperationException($"The template uses a typed script element ('<{tag}>') but the hook provides no element proxies; override IElementInterop.GetProxy.");

    /// <summary>A component started listening for an event type on a custom element. May be called again for a type already listened to.</summary>
    /// <param name="element">The element.</param>
    /// <param name="type">The event type, such as <c>tab-change</c> or <c>click</c>.</param>
    void AddListener(MutableNode element, string type);

    /// <summary>A component stopped listening for an event type on a custom element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="type">The event type.</param>
    void RemoveListener(MutableNode element, string type);
}

/// <summary>Raises events from elements into the handlers of the components of one window.</summary>
public interface IElementEvents
{
    /// <summary>The id the component model gives an element of this window's document, to put in <see cref="OneUI.Components.DomEvent.Target"/>.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The id, or 0 when the element is not part of the component tree (the host's own nodes and removed ones).</returns>
    int TargetOf(MutableNode element);

    /// <summary>
    /// Delivers an event to the handlers the components registered on the node <c>e.Target</c> names and, when <paramref name="bubbles"/> is true,
    /// on its ancestors, in order, until a handler calls <c>StopPropagation</c>. It goes through the same dispatch as events the page raises,
    /// so handlers see the same <see cref="OneUI.Components.DomEvent"/> classes; the payload class has to match
    /// <see cref="OneUI.Components.DomEvents.PayloadOf(string)"/> (a plain <see cref="OneUI.Components.DomEvent"/> for an event type of the host's own).
    /// The window draws what the handlers change. UI thread only.
    /// </summary>
    /// <param name="e">The event, with <c>Target</c> from <see cref="TargetOf"/>.</param>
    /// <param name="bubbles">Whether the event goes up to ancestors, as <c>Event.bubbles</c>.</param>
    /// <returns>True when no handler called <c>PreventDefault</c> (the result of <c>dispatchEvent</c>); also true when the target is not in the tree.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="e"/> is null.</exception>
    bool Raise(OneUI.Components.DomEvent e, bool bubbles = true);
}
