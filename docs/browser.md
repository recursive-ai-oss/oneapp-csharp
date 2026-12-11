# Running components in the browser

`RecursiveAI.OneApp.Browser` runs OneUI components on `browser-wasm`. Each top-level component is registered as a custom element; a
small JavaScript module (`oneui-browser.js`, a plain ES module with no dependencies) applies the component model's change sets to the
real DOM and sends DOM events back. Layout and painting are the browser's.

## Using it

```csharp
// Program.cs of a Microsoft.NET.Sdk.WebAssembly app
BrowserApp.Define("oneui-todo", host => new TodoApp { Added = t => host.Emit("added", t) }, o => o
    .StringParam("heading", (c, v) => c.Heading = v));
```

```html
<oneui-todo heading="Groceries"></oneui-todo>
<script type="module">
  import { boot } from './oneui-browser.js';
  await boot();
</script>
```

The project references `RecursiveAI.OneApp.Browser` (which brings OneUI and its markup compiler) and imports the package's build
targets, which serve `oneui-browser.js` as a static web asset (from `dotnet run`, `dotnet watch` and the published site, with nothing copied into your project). See `samples/Todo.Browser`. Publish with `dotnet publish -c Release`; the result
is a static folder (`wwwroot/` with `index.html`, `oneui-browser.js` and `_framework/`) for any static file server. Set
`WasmFingerprintAssets` to `false` so the runtime files keep their names, as the sample does.

`boot(options)` loads `_framework/dotnet.js` next to the module (`options.runtime` overrides the URL), runs the app's `Main`, which
registers the tags, and returns when `Main` has returned. Elements already in the page upgrade as soon as their tag is defined.
`options.onCommit` receives `{host, sequence, ops, bytes, ms}` after each applied commit.

## A browser project beside a desktop app

`dotnet new oneapp -n Notes --browser` creates the desktop app and, in `Notes.Browser/`, a browser project that compiles the same components:

```
cd Notes/Notes.Browser
dotnet run                          # serves the page; open the address it prints
dotnet publish -c Release           # bin/Release/net10.0/publish/wwwroot: a static site (needs the wasm-tools workload)
dotnet oneapp package Notes.Browser --format web
```

`Program.cs` defines `<app-main-page>` for `MainPage` and `wwwroot/index.html` boots it. The project file is the whole recipe, and these are the properties a browser project needs:

| | |
|---|---|
| `Sdk="Microsoft.NET.Sdk.WebAssembly"` | the browser-wasm project type; `dotnet run` serves it |
| `WasmFingerprintAssets` = `false` | the page loads `_framework/dotnet.js` by its plain name |
| `OneUIMarkupGlob` = `false` and `<AdditionalFiles>` | the markup compiler picks up `.html` and `.css` files inside the project folder on its own; the shared components live in the folder above, so they are listed (with `LinkBase`) |
| `<Compile Include="../**/*.cs" Exclude="../Program.cs;…">` | the desktop project's components and logic classes, not its entry point |
| `PackageReference` `RecursiveAI.OneApp.Browser` and `RecursiveAI.OneApp.Kit` | the bridge and the kit; neither references the native host, so no GPU or window code is in the site |
| `InvariantGlobalization` = `true` | smaller site; drop it when the page needs culture data |

The desktop project keeps out of the `.Browser` folder (`DefaultItemExcludes`, and its own `AdditionalFiles` list), which the template writes when `--browser` is given. Desktop-only code (windows, tray, files) goes in a folder that the browser project's `Exclude` lists. `tools/web/run-template.mjs` drives the published page in headless Chrome: it clicks the button, types a name and fails on any console error.

## Custom elements

- `BrowserApp.Define<T>(tag, create, configure)` calls `customElements.define`. The tag follows the HTML custom element name rules.
  `create` runs once per element and gets an `ElementHost`; every element has its own `UiContext` and component, so several instances
  on one page are independent.
- **Lifecycle.** `connectedCallback` creates the component (the `create` factory runs, after `ElementProxies`), applies the attributes and
  properties present, and mounts it (the first commit is applied before the callback returns). `disconnectedCallback` waits one microtask:
  if the element is connected again by then (a move within the document) nothing happens and the same component keeps its state; if it
  stays disconnected the component is unmounted (`OnDisposed` runs, its nodes are removed) and the host disposes it and forgets the element. Attaching the
  element again mounts a fresh component from a new `create` call with a new `ElementHost`; the attributes and properties are applied again.
  Hot reload does the same in place.
- **Reaching the element.** `ElementHost.Element` is the custom element and `ElementHost.RenderRoot` the node the component's nodes go
  into: the shadow root (`ShadowDom`, the default) or the element. Both work from the moment the host exists, inside `ElementOptions.ElementProxies`
  and the `create` factory included, through `OnDisposed`. When the element is unmounted they are disposed and throw `InvalidOperationException`; a
  reconnected element has a new `ElementHost`. A library that runs its own code against the page's DOM reads them there.
  `samples/Todo.Browser/HostProbe.cs` and `tools/web/run-hostprobe.mjs` exercise this in headless Chrome.
  `BrowserHost.Print()` is `window.print()` and `BrowserHost.DevicePixelRatio` reports the browser's own zoom and display scale (zoom has no setter there); the sample's Print button and `run-hostprobe.mjs` exercise both.
  `ElementHost.IsFullscreen` and `SetFullscreenAsync` take the element fullscreen through the Fullscreen API (from a click; the promise rejects otherwise). Window state, position and title bars have no browser counterpart: [window.md](window.md).
- **Defining after initialisation.** Elements already in the page connect while `BrowserApp.Define` runs, and mount at once. Call `Define`
  and `DefineAll` after any asynchronous initialisation your `Main` does (a script runtime starting up, configuration loading), so a component
  that needs it finds it ready.
- **Parameters.** `options.Param(attribute, set)` and the typed `StringParam`, `BoolParam`, `Int32Param`, `DoubleParam` map an
  attribute, and the camel-case property of the same name (`due-date` and `dueDate`), to a setter on the component. The attribute is
  observed. A property set before the element was defined or mounted is applied when it mounts. A removed attribute or a `null`
  property passes `null`, which the typed helpers turn into `""`, `false` or `0`.
- **Registry.** `BrowserApp.Define(registry, tag, () => new T(), configure)` defines a component once for every host: the OneUI `ComponentRegistry`
  checks the tag (the same custom element name rules for a native host and the page) and keeps the factory, which a native window or a script
  runtime reads with `registry.Create(tag)`, and the page gets the custom element. `BrowserApp.DefineAll(registry)` defines every entry of a
  registry as a custom element with the defaults. A component made this way has no `ElementHost`, so it cannot `Emit`; use the other overload for that.
- **Script elements in a template.** A template can use an element the page defined with its own `customElements.define`. Without a typed
  proxy its attributes are strings and its events are DOM listeners of any type (a `CustomEvent` named `ping` reaches `on:ping`). With one (a class
  marked `JsElement`, see OneUI's `docs/markup.md`), a property is set on the element itself as a typed value, `el.volume = 0.5`, `el.muted = false`,
  `el.label = "x"`, `el.src = null` (a number, a boolean, a string or null, not their text), and `ref` gives the proxy. The proxy objects come from the
  app: the browser host cannot know a consumer's generated classes, so set `options.ElementProxies = host => new MyProxyHost(host)` (an
  `IElementProxyHost` per element; it is called before the component is made). `ElementHost.NodeOf(node)` returns the real DOM node of a node id, for a
  proxy that calls the element's methods or reads its properties; `oneui-browser.js` exports the same lookup as `nodeOf(host, node)`.
  The bridge keeps one proxy per node (the host is asked once) and, when a commit removes nodes, drops the proxies of the nodes that are gone, disposing those that are `IDisposable`, so a list that adds and removes rows does not grow it. Without `ElementProxies` a template that needs a proxy fails when it mounts, with the component model's message. `samples/Todo.Browser` (`PlayerStage`,
  `wwwroot/players.html`) does all of this against a hand-written vanilla element; `tools/web/run-players.mjs` drives it.
- **Events out.** `ElementHost.Emit(type, detail)` dispatches a bubbling, composed `CustomEvent` on the element.
- **Shadow DOM** (default) renders into an open shadow root, so the component's scoped CSS cannot leak out and page CSS cannot leak
  in. Its style sheets are constructable sheets adopted by the root (one `CSSStyleSheet` per distinct text, shared by all instances),
  with a `:host { display: block }` default that a page rule on the tag overrides. `ShadowDom = false` renders into the element
  itself and the sheets become `<style>` children of the element, which still apply to the whole document.

## The bridge protocol

.NET to JavaScript, by `[JSImport]` from the module registered as `oneui-bridge`:

| Function | Meaning |
|---|---|
| `define(tag, shadow, attributes)` | Register the custom element class. |
| `apply(host, packed)` | Apply one commit to element `host`'s DOM, synchronously. `packed` is a `Uint8Array` view valid only during the call. |
| `emit(host, type, detail)` | Dispatch a `CustomEvent`. |

JavaScript to .NET, by `[JSExport]` on `OneApp.Browser.Internal.Exports`: `Create(tag, host)`, `SetParam(host, name, value)`,
`Mount(host)`, `Unmount(host)`, `Destroy(host)` and `Dispatch(...)`. Host ids are allocated by the bridge, one per connected element.

**Commits** (change-set protocol versions 1 to 6, see OneUI's `docs/change-sets.md`) cross as one packed buffer per `ChangeSet`, one call
per commit, applied in order and synchronously inside the .NET batch that produced them. All integers are unsigned LEB128 varints:

```
format(1) protocolVersion sequence stringCount poolBytes opCount
stringLength[stringCount]        UTF-16 code units of each pooled string
pool                             the strings, UTF-8, back to back (decoded with one TextDecoder call)
ops...                           kind (1 byte, the ChangeKind number), then:
  CreateElement  node name               CreateText   node text          SetText         node text
  Insert / Move  parent child before     Remove       node
  SetAttribute / SetStyle  node name value
  SetProperty    node name value [kind [boolean byte | number float64 LE]]   (the part in brackets from protocol 4)
  RemoveAttribute / AddClass / RemoveClass / RemoveStyle / AddListener / RemoveListener   node name
  AddStyleSheet  key css
  CreateElementNS (16)  node name namespace      Focus (17)   node
```

Strings are indexes into the pool, so a repeated tag, class or property name travels once per commit. A bridge refuses an unknown
format, a protocol version above 6 and a gap in `sequence`; versions 1 to 6 are all applied. Node ids are never reused; the root container (id 1) is the shadow root, or the
element in light DOM. `Move` uses `moveBefore` where the browser has it (focus and selection survive a keyed reorder) and
`insertBefore` otherwise. **Typed properties (protocol 4).** `SetProperty` carries the value's kind (0 untyped, 1 null, 2 text, 3 boolean, 4 number) after its text, then one byte for a boolean or the eight bytes of a number (IEEE 754, little endian, exact), and the bridge assigns `el[name]` the null, string, boolean or number; an untyped value (protocol 1 to 3, or a producer that states none) is the text, as before. `SetProperty` for `value` skips an assignment that would not change the control, so the caret stays put.

**Window and document listeners (protocol 5).** `AddListener` and `RemoveListener` may name the two reserved ids -1 (the window) and -2 (the document); they cross as 4294967295 and 4294967294, and the bridge adds or removes the listener on `window` or `document`. The events come back through the same `DispatchRich` with those ids; `resize` carries `innerWidth` and `innerHeight`, `visibilitychange` carries `hidden`. A removed element takes its window and document listeners with it.

**Dialog, popover and fullscreen commands (protocol 6).** `ShowModal`, `ShowDialog`, `CloseDialog`, `ShowPopover`, `HidePopover`, `TogglePopover`, `RequestFullscreen` and `ExitFullscreen` call `showModal()`, `show()`, `close(value)`, `showPopover()`, `hidePopover()`, `togglePopover(force)`, `requestFullscreen()` and `document.exitFullscreen()` after the rest of the commit is applied, so an element created in the same commit can be opened. A call the DOM refuses is logged as a warning and the commit goes on. `ElementRef.IsDialogOpen`, `ReturnValue` and `IsPopoverOpen` read the real element (`queryElementState`).

**SVG and focus (protocol 2).** `CreateElementNS` calls `document.createElementNS(namespace, name)` with the name's case kept, so inline SVG
(`viewBox`, `linearGradient`) works; attributes, classes and styles on it go through `setAttribute`, `classList` and `style.setProperty`, never
`className`. `Focus` calls `element.focus()` after every other change of the commit has applied, so a node created and inserted in the same
commit can take focus; for a node that is detached, removed again, disabled or not focusable it does nothing, and it works inside a shadow root.
The focus events `focus()` raises synchronously are not dispatched from inside `apply`: they are queued and delivered, in order, in a
microtask once the commit has finished, because the component model is not re-entered during a commit. Events the user causes (a click, a
key, Tab) are dispatched at once as before. `focus` and `blur` reach only the target's listeners, `focusin` and `focusout` bubble, as in the DOM.

**Events** are real DOM listeners on the nodes that have an `AddListener`, so bubbling is the browser's. Each call to
`Dispatch(host, node, target, type, modifiers, button, clientX, clientY, deltaX, deltaY, key, code, flags, value, relatedTarget)` carries
the same fields for every type (`modifiers`: shift 1, control 2, alt 4, meta 8; `flags`: repeat 1, checked 2; `value` and checked
are read from the target for `input` and `change`). .NET builds the payload class OneUI names for the type and returns bit 0 if a handler
stopped propagation and bit 1 if it cancelled the default action; the bridge applies both to the real event. An exception thrown by a
handler is reported as an uncaught error.

**Queries and timers.** Components ask the page questions synchronously (`UiContext.GetBoundingClientRect` and the rest of OneUI's `IDocumentQueries`); a commit is always applied first. The bridge module provides
`queryRect(host, node)` (`getBoundingClientRect` as `[x, y, width, height]`, empty when the element is detached or `display: none`), `queryViewport` (`documentElement.clientWidth/Height`), `queryScroll`
(`scrollLeft`, `scrollTop`, `scrollWidth`, `scrollHeight`, `clientWidth`, `clientHeight`), `queryTabbable(host, root)` (ids of the elements inside `root` that Tab reaches: `tabIndex >= 0`, not `:disabled`, not a hidden input,
not inside an `inert` subtree, `checkVisibility()`; positive `tabindex` first in ascending order, then tree order), `queryActive` (the focused element's id in the element's tree, 0 for none), `queryContains` and `queryInert`.
Timers use `startTimer(id, ms)`/`stopTimer(id)` over `setTimeout`, and the bridge calls the .NET export `Fire(id)` when one expires, which runs the callback as one batch. All of it is on the page's one thread.

## The host interface

An app talks to the page that hosts it through `IHostFetch`, not `HttpClient`, so the host decides how a request is authenticated.

```csharp
// JSON over the source generator: no reflection, trim-safe.
[JsonSerializable(typeof(Reply))] partial class AppJson : JsonSerializerContext { }
Reply r = await BrowserHost.GetJsonAsync("/api/thing", AppJson.Default.Reply);
Reply s = await BrowserHost.PostJsonAsync("/api/thing", request, AppJson.Default.Request, AppJson.Default.Reply);
```

- `BrowserHost.Fetch` is the `IHostFetch` in use. `SendAsync(HostRequest, ct)` returns a `HostResponse` (status, reason, lower-case
  headers, body as UTF-8 text) for any HTTP status, and throws `HostFetchException` only when no response arrived. Bodies are text.
  The helpers throw `HostFetchException` (with the response) on a non-2xx status or a body that is not the expected JSON. Tests set
  `BrowserHost.Fetch` to a fake.
- The default implementation calls the bridge's `hostFetch`, which uses the function given to `boot({ fetch })`, else the browser's
  `fetch` with `credentials: 'include'`. A relative URL resolves against the page.
- To add a host's own credentials or headers, pass a function with `fetch`'s signature: `await boot({ fetch: myFetch })`.
- `ElementHost.EmitJson(type, json)` is `Emit` with the detail parsed from JSON. `OsWindowEvents` uses it for the events a shell that
  shows the element in a window listens for: `SetTitle` (`os-window-title`), `SetActivity` (`os-window-activity`), `SaveState`
  (`os-window-state`) and `BindDesktop` (`os-desktop-bind`). Another page ignores them.

### Serving the published folder

Some static servers refuse paths that start with an underscore, which `_framework/` does. Rename the folder after publishing and
pass its URL: `boot({ runtime: '.../framework/dotnet.js' })`; the runtime finds its files next to `dotnet.js`.

## Addresses and history

`BrowserRouter.Attach(router, basePath)` gives each screen of an app its own address, follows the browser's back and forward buttons and starts on the
address the page was opened with. The settings can live in `localStorage` through `LocalStorageSettingsStorage`. Both are in
`RecursiveAI.OneApp.Browser`, opt-in, and described in [navigation.md](navigation.md) and [settings.md](settings.md). The site has to answer every
route's path with the app's page.

## Device services

`BrowserHost` offers the calls `AppShell` has natively, with the types in `OneApp.Device` (`RecursiveAI.OneApp.Core`): `GetPositionAsync` and `WatchPosition` over `navigator.geolocation`, `CaptureAsync` over a file input with `capture`, and `CanConfirmPresenceAsync` and `ConfirmPresenceAsync` over WebAuthn. The browser asks the person itself and serves them in a secure context only (https or localhost); a missing API is a `DeviceUnavailableException`, a refused position a `GeolocationException` with code `PermissionDenied`. `CaptureAsync` reads the file into memory and must start from a click or key press. The browser reports a dismissed WebAuthn prompt and a refused one alike, so both are `Cancelled`. Confirming makes a credential nothing keeps or trusts and uses only its user verification. `samples/Device.Browser` and `tools/web/run-device.mjs` drive them in headless Chrome with a location override and a virtual authenticator. See [mobile.md](mobile.md#camera-position-and-confirm-its-you).

## Limits

- Elements are created with `document.createElement`; the HTML namespace only (no SVG or MathML elements yet).
- Strings and events are the only things that cross, so a component's callbacks (`Action` parameters) cannot be set from JavaScript:
  use attributes and properties in, `Emit` out.
- Layout is Chrome's (or the browser's). Where it differs from OneRender's rendering of the same markup, OneRender is the one to fix.

## Checking it

`tools/web/run-browser.mjs` drives the published sample in headless Chrome over the DevTools protocol (typing, Enter, ticking,
removing, two instances, attributes and properties, moving elements, light DOM), fails on any console error, and saves screenshots;
`--bench` times a 1,000-row append and a single text change. `tools/BrowserCompare` renders the same state natively through the
reference document and OneRender for a side-by-side.
