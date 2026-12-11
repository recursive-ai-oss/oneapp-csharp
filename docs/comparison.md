# OneApp compared with what you would otherwise reach for

## The numbers

A window with a heading and a button, built as a OneApp app (the `Hello` sample, NativeAOT, Linux x64) and as an Electron 45.7.0 app (one `BrowserWindow` loading a data URL), both run for 30 seconds after they had shown their window. Measured on a 4-core Linux machine (AMD Ryzen 9 7950X3D) with no GPU, under a virtual X display, one run each.

| | OneApp `Hello` | Electron 45.7.0 |
|---|---|---|
| Program and runtime on disk | 45 MB (one executable; debug symbols and XML docs are separate files and not needed to run) | 287 MB (`node_modules/electron/dist`, before your app's own files) |
| Memory, proportional set size, all processes | 97 MB (1 process) | 206 MB (5 processes) |
| CPU time over 30 s idle | 0 ticks (of 100 per second) | 0 ticks |
| Process start to a checked page | 58 to 93 ms (`Hello --self-check`, headless: creates the window, lays out and paints the page, clicks, types, checks the text, exits; five runs) | not measured |

The idle row is a tie: both sit at zero. The `Relay` sample, a four-screen app with charts, a sortable table, dialogs and a command palette, publishes to a 46 MB executable and sits at 162 MB resident with its window shown and idle, also with 0 CPU ticks over 30 s.

These are one machine and one run per row, with no GPU, so the numbers show the order of magnitude, not a benchmark. The scripts are not part of the repository; the method is the one above. With a GPU the page is drawn on it and resident memory differs: [shell.md](shell.md#memory-which-vulkan-drivers-a-linux-app-maps) has the figures for GPU machines.

## Against each

| | What it is | Where OneApp differs |
|---|---|---|
| **Electron** | A bundled Chromium and Node.js, apps in JavaScript | OneApp ships no browser engine: the table above is that difference. You write C#, not JavaScript, and there is no JavaScript runtime in a native app. Electron has the whole web ecosystem (npm, every web library) and Chrome's exact rendering, and OneApp has neither: its engine's layout is its own and can differ from Chrome's. |
| **Tauri** | The system's webview with a Rust (or JavaScript) backend | Tauri is small because it uses the operating system's webview (WebView2, WKWebView, WebKitGTK), so your UI is rendered by three different engines at three different versions. OneApp draws every page with the same engine on every platform, and the backend is the same C# as the UI. Tauri apps can use any web library; OneApp apps cannot. |
| **Avalonia, .NET MAUI** | .NET UI toolkits with XAML | OneApp's UI is HTML and CSS, so web designers' skills, CSS and the shadcn/ui look carry over, and the same components compile to WebAssembly and run in a web page as custom elements. MAUI has no browser target. Avalonia and MAUI have far larger control sets, mature designers and tooling, and years of production use; OneApp's kit covers the common shadcn/ui components, not a complete desktop control set. |
| **Blazor Hybrid** | Razor components shown in the system's webview | The same webview trade as Tauri, with a .NET backend. OneApp has no webview and a source-generated component model with no reflection, so apps are NativeAOT and trimmed. Blazor has a large ecosystem and tooling. |

## What is OneApp's own

- **One C# codebase on desktop, phone and web.** The same markup components run in a native window and in the browser as custom elements ([browser.md](browser.md)); `samples/Relay` is the same code in both ([samples](building.md#samples)).
- **Tests and automation drive the real UI.** A debug build listens on a local socket for MCP; `oneapp click`, `type`, `query` and `capture` work against an app that has no window on your desktop ([harness.md](harness.md)). The `Hello` self-check does the same through the platform's input injector: it clicks, types and verifies in under 100 ms.
- **Checked at build time.** A binding to a member that does not exist, an unknown element or a CSS property the engine does not support is a build error with a diagnostic id.

## Limits

OneApp's engine implements HTML and CSS itself. Pages that use features it does not support are build errors for markup components, and layout can differ from Chrome in places. Native apps do not run JavaScript, so web libraries from npm are not usable there. The kit covers shadcn/ui's common components ([kit.md](kit.md)).
