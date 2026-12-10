# Embedding a document layer in a window

A library that brings its own document model (a script runtime, a web-component layer) can attach to a OneApp window instead of owning a window of its own. OneApp stays engine-neutral: it offers the seams below and takes no reference to the library.

## Reaching the document

Every window's page is an `InteractivePage` over a `MutableDocument`, whether the window shows an HTML string or a component tree.

- `AppOptions.Setup` (and `AppWindowOptions.Setup`) runs on the UI thread when the page is made, before the first frame. It is the place to attach: `Setup = page => runtime.Attach(page)`.
- `AppWindow.Page` (and `AppHost.Page` for the first window) returns the page once it exists, and `page.MutableDocument` is the document. Reading `Page` brings the page up to date with edits made to the document, so what you read includes them.
- A library that configures an app copies the caller's options: `new AppOptions(options) { ElementInterop = hook, Setup = page => hook.Attach(page) }` (likewise `AppWindowOptions`).
- Keyboard events reach the page with both `key` and `code` (UI Events): `code` names the physical key ("KeyA", "ArrowRight", "ShiftLeft", "NumpadEnter") and is empty only for a key the platform could not identify.
- A page is resized in place, so what you attached in `Setup` survives size and scale changes.

Edit the document on the UI thread. From another thread, use `AppHost.Post`.

## Showing edits: `Invalidate`

An edit made outside input handling (a timer, a task, a script callback) is drawn after `AppWindow.Invalidate()`, or `AppHost.Invalidate()` for every window. It brings the page up to date and schedules a frame; no frame is drawn when nothing changed, so an app that is not invalidated sits at about 0% CPU.

## Per-frame work: `BeforeFrame`

`AppWindow.BeforeFrame` is raised on the UI thread once per frame the window draws, before the page is painted: the place for work that belongs to a frame, such as a rendering opportunity or animation callbacks. Edits the handler makes to the document are in that frame. A handler that needs another frame afterwards (an animation is running) calls `Invalidate()`; that schedules the next frame and does not recurse. A window with no surface to show (headless) raises it too, so a headless run behaves like a shown window; a minimized window raises nothing. The offscreen captures (`CaptureRasterized`, `CaptureGpu`) do not raise it.

## Custom elements: `IElementInterop`

A component template can use elements whose tag has a hyphen. Set `AppOptions.ElementInterop` (or `AppWindowOptions.ElementInterop`) to an `IElementInterop` and the native component host forwards to it, for such elements:

- `SetProperty(element, name, value)`: a property the component set (anything, not only `value` and `checked`). The value is typed: `null`, a `string`, a `bool` or a `double` (every number type arrives as a double); a producer that states no type gives the text as a string;
- `GetProxy(element, tag)` (optional): the typed proxy for the element, see below;
- `AddListener(element, type)` and `RemoveListener(element, type)`: the event types the component listens for.

The element, its attributes and its DOM-event listeners are made as for any element; the hook adds to that. `Attach(IElementEvents)` is called once before the first component is mounted. `IElementEvents.Raise(e, bubbles)` delivers an event to the handlers the components registered on the node `e.Target` names (get the id with `TargetOf(element)`) and, if it bubbles, on its ancestors, through the same dispatch as page events. Hook members run while a change set is applied: do not edit the component tree from them, and queue work for `BeforeFrame`.

Without a hook nothing changes: a property other than `value` and `checked` is an error, and its message names the hook.

## Typed script elements: proxies

A template can use a script-defined element through a typed proxy class (marked `JsElement`, see OneUI's `docs/markup.md`): attributes are checked at build time, `ref="{Player}"` gives an `ElementRef<PlayerProxy>` and `on:time-changed` subscribes to the proxy's C# event. The host is the window's `UiContext.ElementProxies` before the first component is built, and answers from the hook: `IElementInterop.GetProxy(MutableNode element, string tag)` returns the proxy for an element OneApp has created, so the proxy can be the document's element itself (one C# object per node, wrapping the `MutableNode`). The host asks only once the commit that created the element has been applied (OneUI 1.2 preview with that ordering), keeps the object and returns it for every later request for the node until the element is removed from the document; then it drops the object and disposes it if it is `IDisposable`. The proxy raises its events itself, on the UI thread. A hook that leaves `GetProxy` at its default makes typed elements fail with "the hook provides no element proxies".

```csharp
sealed class Runtime : IElementInterop
{
    public object GetProxy(MutableNode element, string tag) => new PlayerProxy(element);
    public void SetProperty(MutableNode element, string name, object? value) { /* null, string, bool or double */ }
    // Attach, AddListener, RemoveListener ...
}
```

## Linked style sheets

`<link rel="stylesheet" href="…">` and `@import` are fetched through the app, because the engine never fetches anything itself (HTML, "link type stylesheet"; CSS Cascading, `@import`). The `href` is resolved against `AppOptions.BaseUrl` (a window's `AppWindowOptions.BaseUrl` wins), and the absolute address goes to `StylesheetBytes`, which returns the sheet's UTF-8 bytes or null:

```csharp
new AppOptions(html)
{
    BaseUrl = "https://app.example/ui/",
    StylesheetBytes = url => bundle.TryGetValue(url, out var css) ? css : null,
}
```

A window's own `AppWindowOptions.StylesheetBytes` wins over the app's. A resolver that returns null or throws leaves the page without that sheet, as a failed fetch does. It runs on the UI thread when the page is styled, so keep it quick and answer from memory or a local file.

With neither option set the base is the folder of the running program and the lookup reads `file:` addresses from disk, but only files inside the base folder (a sheet named `../x.css` or `file:///etc/x.css` is not read), and nothing for other schemes. A `site.css` copied next to the program and linked as `href="site.css"` just works. The same lookup serves `@font-face` files the sheets name.

## Canvas bitmaps and host images

OneApp loads pictures by address itself (relative, `file:`, `http:`, `https:` and `data:`; see [images](images.md)). `IImageSource` and `IImageResolver` are the extension point for pictures it cannot know about: a script runtime's `canvas` bitmaps, pictures held in memory or a database, an address scheme of your own.

A library that draws into bitmaps (a script runtime's `canvas`) supplies them through `AppOptions.ImageSource` or, for one window, `AppWindowOptions.ImageSource` (the window's wins). It is OneRender's `IImageSource`: `TryGetCanvas(Node, out ImageInfo)` names the bitmap of a `<canvas>` (HTML §4.12.5; its size on the page comes from the `width` and `height` attributes), `TryGetImage` and `TryGetElementSource` serve `img` and `url()` addresses the page's own images do not have. The order is: images the app registered (and `data:` URLs), then this source, then OneApp's own loading of the address (relative, `file:`, `http:`, `https:`). A source that has nothing for an address answers false and the file is loaded as usual; one that answers wins.

The handles the source returns are its own. The pixels behind them come from the same object when it also implements `OneRender.Image.IImageResolver` (`Resolve(handle)`: straight-alpha RGBA, at least 1 x 1); without that, or when it returns null, the canvas stays an empty transparent box and nothing throws. OneApp copies the pixels into the window's image set (as a PNG, so the GPU and the rasterizer draw the same thing) when the page asks and again on `InvalidateImage`.

```csharp
sealed class Charts : IImageSource, IImageResolver
{
    public bool TryGetImage(string address, out ImageInfo image) { image = default; return false; }
    public bool TryGetCanvas(Node canvas, out ImageInfo image) { image = new(chartHandle, 300, 150); return true; }
    public RgbaImage? Resolve(ImageHandle handle) => new RgbaImage(300, 150, bitmap);
}

// after drawing into the bitmap, on the UI thread:
window.InvalidateImage(chartHandle);   // same size: repaint, no layout
```

`AppWindow.InvalidateImage` is for pixels that changed and kept their size. A different size, or another bitmap for the element, needs the page to be built again (change the document, then `Invalidate()`). The copy costs a PNG encode and decode per invalidation, which suits charts and dashboards; a per-frame full-window canvas is not what it is made for yet.
