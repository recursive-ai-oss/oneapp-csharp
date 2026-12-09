# RecursiveAI.OneApp

A .NET framework for apps on Windows, macOS, Linux, iOS and Android, whose components also run in the browser on WebAssembly. The UI is HTML and CSS: components written as a markup template plus a C# class (from [RecursiveAI.OneUI](https://www.nuget.org/packages/RecursiveAI.OneUI)), or plain HTML pages. [OneRender](https://github.com/recursive-ai-oss/onerender-csharp) styles, lays out and paints them, and the result is drawn on the GPU with [OneGpu](https://github.com/recursive-ai-oss/onegpu-csharp) in a window from [RecursiveAI.OnePlatform](https://www.nuget.org/packages/RecursiveAI.OnePlatform). There is no web view, no Chromium and no JavaScript runtime, and the package depends only on .NET and Recursive AI packages.

## A minimal app

A component is a template, an optional stylesheet and a partial class with the same name; the markup compiler in [RecursiveAI.OneUI](https://www.nuget.org/packages/RecursiveAI.OneUI) checks every binding, event and CSS property when the project builds.

`Counter.html`

```html
<main>
  <h1>Counter</h1>
  <button id="add" on:click="Increment">Clicked {Count} times</button>
</main>
```

`Counter.cs`

```csharp
using OneUI.Components;

public partial class Counter
{
    [State]
    public partial int Count { get; set; }

    private void Increment() => Count++;
}
```

`Program.cs`

```csharp
using OneApp;

using var host = AppHost.Create(new AppOptions(new Counter()) { Title = "Counter", AppId = "org.example.Counter" });
host.Run();

```

`AppHost` opens the window, mounts the component and runs the loop until the window closes. The loop sleeps in the operating system until input, a timer the page asked for, or a posted action arrives, and it draws a frame only when the page changed, so an idle window uses no CPU. Pages written as plain HTML work the same way: `new AppOptions("<h1>Hello</h1>")`.

## Platforms

| Platform | Window and drawing | Desktop services | Accessibility | Packaging |
|---|---|---|---|---|
| Linux | Wayland (server-side decorations, layer-shell overlays) and X11; Vulkan | tray, notifications, file dialogs, global hotkeys, screenshots and single instance through the desktop portals and the session bus | AT-SPI | `.deb`, AppImage, desktop entry |
| macOS (Apple silicon) | Cocoa; Metal | menu bar, status item, notifications, file dialogs, single instance | NSAccessibility | `.app` bundle, `.dmg` |
| Windows | Not supported by this version | | | |
| iOS and iPadOS | UIKit; Metal | touch, soft keyboard, safe-area insets, status bar style, open URL, share | UIAccessibility (VoiceOver) | `.ipa`, Simulator app |
| Android | `NativeActivity`; Vulkan, or the CPU rasterizer | touch, soft keyboard, back gesture, system bars, open URL, share | accessibility node provider (TalkBack) | `.apk`, `.aab` |
| Browser | Components only, in `RecursiveAI.OneApp.Browser`: custom elements on `browser-wasm`, drawn by the browser | | the browser's | static folder |

Native apps are NativeAOT- and trim-compatible. `AppHost` with HTML pages is native only.

## Harness

A Debug build of an app listens for [MCP](https://modelcontextprotocol.io) on a local socket (a Unix socket in a private per-user folder, or loopback TCP with a token) when `ONEAPP_HARNESS` is set. Tests and automation tools click by selector, type, press keys, wait, query the DOM and the accessibility tree, and capture pixels through the window's real event queue, and an app can run on a headless backend with no window system. A Release build contains no listener. The `oneapp` tool launches and drives apps. See [harness](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/harness.md).

## Accessibility

On Linux an app's windows are exported to assistive technology such as Orca on the AT-SPI bus, and on macOS through NSAccessibility, from the accessibility tree OneHtml computes for each page. With `AppOptions.Accessibility` left at `Auto` the bridge connects only when the desktop asks for it, and `AppHost.AccessibilityStatus` says why it is or is not active. See [accessibility](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/accessibility.md).

## More

- Desktop shell: several windows, dialogs, overlays, menus, tray, notifications, file dialogs, hotkeys: [shell](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/shell.md).
- Export a window or an element to PDF with the values people typed: [pdf](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/pdf.md).
- Components in a native window: [components](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/components.md).
- Default component kit with a shadcn/ui-style look: [RecursiveAI.OneApp.Kit](https://www.nuget.org/packages/RecursiveAI.OneApp.Kit).
- Components in the browser: [RecursiveAI.OneApp.Browser](https://www.nuget.org/packages/RecursiveAI.OneApp.Browser).
- Packaging and the command line tool: [packaging](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/packaging.md), [RecursiveAI.OneApp.Cli](https://www.nuget.org/packages/RecursiveAI.OneApp.Cli).

Source and issues: <https://github.com/recursive-ai-oss/oneapp-csharp>. Licensed under MIT OR Apache-2.0.
