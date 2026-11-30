# RecursiveAI.OneApp

Runs HTML and CSS pages as desktop apps, drawn natively on the GPU. A page is laid out and painted by [OneRender](https://github.com/recursive-ai-oss/onerender-csharp), drawn through [OneGpu](https://github.com/recursive-ai-oss/onegpu-csharp) in a window from RecursiveAI.OnePlatform, and redrawn only when something changed. BCL-only apart from the Recursive AI packages, NativeAOT- and trim-compatible.

```csharp
using var host = AppHost.Create(new AppOptions("<h1>Hello</h1><button id=b>Count</button>")
{
    Title = "Hello",
    Setup = page => page.Events.AddEventListener(EventTarget.Of(page.FindElement("b")), "click", _ => Console.WriteLine("clicked")),
});
host.Run();
```

- **App loop.** `AppHost.Step` sleeps in the operating system until input arrives or the page asks for a frame (a running CSS transition, the text caret's next blink). It presents a frame only when the page changed. An untouched window uses no CPU.
- **Input.** Pointer, wheel, key, text and IME events from the window go to the page, so hover, click, focus and typing into `<input>` work. Anything a listener edits (for example `SetTextContent`) is drawn.
- **Captures.** `PageCapture.Rasterize` paints a page with OneRender's rasterizer and `PageCapture.RenderOnGpu` draws it the way the window does, offscreen; `AppHost` captures the live page both ways and the window's presented frame. `CapturedFrame.Compare` measures the difference.
- **Resize.** A OneRender page cannot be resized in place yet, so a size or scale change makes the page again and runs `AppOptions.Setup` again.

The display list drawer handles rectangles, borders and radii, gradients, shadows, images and SVG, glyph runs, paths, clips and masks, transforms, opacity groups, filters and backdrop effects. It was written for onegame's page screens and is shared with it.

- **Components.** An app window can show a OneUI component tree (markup + C#) instead of an HTML page: `new AppOptions(new TodoApp())`. Commits from the component model edit a OneHtml mutable document that OneRender follows, so only what changed is laid out and drawn. See [docs/components.md](docs/components.md); `samples/Native`.
- **Harness.** A Debug build listens for MCP on a local socket when `ONEAPP_HARNESS` is set; tools and agents click, type, press keys, query, read the accessibility tree and capture, through the window's real event queue. Release builds contain no listener. The `oneapp` command line tool launches and drives apps. See [docs/harness.md](docs/harness.md).

- **Accessibility.** On Linux an app's windows appear to Orca and other assistive technology on the AT-SPI bus, from OneHtml's accessibility tree, and their actions go through the page's own input. Off by default until the desktop asks for it. See [docs/accessibility.md](docs/accessibility.md).

- **Desktop shell.** Several windows (dialogs, keep-on-top overlays), popup menus, notifications, file dialogs, a tray icon, global hotkeys, screenshots and single-instance startup, over OnePlatform's portal and tray services; `oneapp install` puts an app in the user's launcher (a desktop entry on Linux; an app bundle and optional disk image on macOS). See [docs/shell.md](docs/shell.md); `samples/ShellDemo` uses all of it. `oneapp package` writes a `.deb` or an `.AppImage` to hand out ([docs/packaging.md](docs/packaging.md)).

`samples/Hello` is a card with a heading, a counter button, a text field and an echo line.

## In the browser

`RecursiveAI.OneApp.Browser` runs OneUI components on `browser-wasm`: each top-level component becomes a custom element (shadow DOM by default), and a small JavaScript module applies the component model's change sets to the real DOM. `samples/Todo.Browser` publishes to a static folder; `docs/browser.md` has the API, the bridge protocol and how to host it.

## Component kit

`RecursiveAI.OneApp.Kit` is the default component kit: buttons, inputs, checkboxes, switches, cards, badges, separators, avatars, tabs, dialogs, alert dialogs, popovers, dropdown menus, tooltips, toasts and selects as OneUI markup components, themed with shadcn/ui's published design tokens (light and dark) and matched to its rendered components. It depends only on OneUI, so the same components run natively and in the browser. `docs/kit.md` lists the tokens and every component's parameters; `samples/KitGallery` shows each variant and state, and writes the page as HTML.

The project references OnePlatform through its sibling checkout (`../oneplatform-csharp`) until that package is published, and `RecursiveAI.OneApp.Browser` and `RecursiveAI.OneApp.Kit` reference OneUI through `../oneui-csharp` likewise.

Licensed under MIT OR Apache-2.0.
