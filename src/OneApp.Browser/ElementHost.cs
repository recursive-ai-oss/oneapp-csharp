using System.Runtime.Versioning;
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

    internal int Id { get; }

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
}
