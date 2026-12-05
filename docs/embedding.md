# Embedding a document layer in a window

A library that brings its own document model (a script runtime, a web-component layer) can attach to a OneApp window instead of owning a window of its own. OneApp stays engine-neutral: it offers the seams below and takes no reference to the library.

## Reaching the document

Every window's page is an `InteractivePage` over a `MutableDocument`, whether the window shows an HTML string or a component tree.

- `AppOptions.Setup` (and `AppWindowOptions.Setup`) runs on the UI thread when the page is made, before the first frame. It is the place to attach: `Setup = page => runtime.Attach(page)`.
- `AppWindow.Page` (and `AppHost.Page` for the first window) returns the page once it exists, and `page.MutableDocument` is the document. Reading `Page` brings the page up to date with edits made to the document, so what you read includes them.
- A page is resized in place, so what you attached in `Setup` survives size and scale changes.

Edit the document on the UI thread. From another thread, use `AppHost.Post`.

## Showing edits: `Invalidate`

An edit made outside input handling (a timer, a task, a script callback) is drawn after `AppWindow.Invalidate()`, or `AppHost.Invalidate()` for every window. It brings the page up to date and schedules a frame; no frame is drawn when nothing changed, so an app that is not invalidated sits at about 0% CPU.

## Per-frame work: `BeforeFrame`

`AppWindow.BeforeFrame` is raised on the UI thread once per frame the window draws, before the page is painted: the place for work that belongs to a frame, such as a rendering opportunity or animation callbacks. Edits the handler makes to the document are in that frame. A handler that needs another frame afterwards (an animation is running) calls `Invalidate()`; that schedules the next frame and does not recurse. A window with no surface to show (headless) raises it too, so a headless run behaves like a shown window; a minimized window raises nothing. The offscreen captures (`CaptureRasterized`, `CaptureGpu`) do not raise it.

## Custom elements: `IElementInterop`

A component template can use elements whose tag has a hyphen. Set `AppOptions.ElementInterop` (or `AppWindowOptions.ElementInterop`) to an `IElementInterop` and the native component host forwards to it, for such elements:

- `SetProperty(element, name, value)`: a property the component set (anything, not only `value` and `checked`). The value is typed: `null`, a `string`, a `bool` or a `double` (every number type arrives as a double); a producer that states no type gives the text as a string;
- `ElementCreated(element)` (optional, does nothing by default): the element was made, before it is inserted, so a hook that keeps a typed proxy per node can tie it to the element (`TargetOf(element)` is the node id the proxy was asked for);
- `AddListener(element, type)` and `RemoveListener(element, type)`: the event types the component listens for.

The element, its attributes and its DOM-event listeners are made as for any element; the hook adds to that. `Attach(IElementEvents)` is called once before the first component is mounted. `IElementEvents.Raise(e, bubbles)` delivers an event to the handlers the components registered on the node `e.Target` names (get the id with `TargetOf(element)`) and, if it bubbles, on its ancestors, through the same dispatch as page events. Hook members run while a change set is applied: do not edit the component tree from them, and queue work for `BeforeFrame`.

Without a hook nothing changes: a property other than `value` and `checked` is an error, and its message names the hook.

## Typed script elements: proxies

A template can use a script-defined element through a typed proxy class (marked `JsElement`, see OneUI's `docs/markup.md`): attributes are checked at build time, `ref="{Player}"` gives an `ElementRef<PlayerProxy>` and `on:time-changed` subscribes to the proxy's C# event. The proxy objects come from the host, so **a hook that also implements `OneUI.Components.IElementProxyHost` is assigned to the window's `UiContext.ElementProxies` before the first component is mounted**. `GetProxy(node, tag)` must return the same object for the same node id, and a valid one before the element exists (the template subscribes while building); `ElementCreated` and `IElementEvents.TargetOf` connect that id to the `MutableNode` once it is made. The proxy raises its events itself, on the UI thread. A hook that is not a proxy host leaves typed elements failing at mount with the component model's error ("the host provides no element proxies").

```csharp
sealed class Runtime : IElementInterop, IElementProxyHost
{
    public void SetProperty(MutableNode element, string name, object? value) { /* null, string, bool or double */ }
    public object GetProxy(int node, string tag) => proxies.GetOrAdd(node, tag);
    // Attach, ElementCreated, AddListener, RemoveListener ...
}
```
