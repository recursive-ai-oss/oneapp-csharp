# OneApp

A .NET framework for apps whose UI is HTML and CSS components with C# behind them. The same components run as native apps on Windows, macOS, Linux, iOS and Android, drawn by our own renderer with no web view, and in the browser on WebAssembly. It is five packages built from this repository:

| Package | What it is |
|---|---|
| `RecursiveAI.OneApp` | The app host: windows, the loop, input, the desktop shell, the harness, accessibility bridges |
| `RecursiveAI.OneApp.Kit` | A component kit with a shadcn/ui-style look, as OneUI markup components |
| `RecursiveAI.OneApp.Browser` | Runs the same components in the browser as custom elements on `browser-wasm` |
| `RecursiveAI.OneApp.Cli` | The `oneapp` tool: run, drive, install and package apps for every target |
| `RecursiveAI.OneApp.Templates` | The `dotnet new oneapp` template |

## Start an app

```
dotnet new install RecursiveAI.OneApp.Templates
dotnet new oneapp -n MyApp
cd MyApp && dotnet tool restore && dotnet run
```

The new app has one kit-based markup component, the app host, an app id and icon, and the `oneapp` tool. [docs/templates.md](docs/templates.md)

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

Keep the app's data and rules in plain classes and hand them to components as parameters: [docs/app-structure.md](docs/app-structure.md) shows the structure, how a component follows a shared service, tests without a window, and what works with dependency injection containers.

## Export to PDF

`AppWindow.ExportPdf` writes the window's page to a PDF as it is now, so the report on screen with its current values is the file you get: what was typed into fields and text areas, which boxes are ticked, which option is chosen, text edited in `contenteditable`, the conditionals and lists as they render, the component styles and the theme in effect, your fonts and images. It writes the whole page cut into pages, not only the part the window shows. `ExportPdf(ElementRef, ...)` writes one element (a component's root element, bound with `ref`) instead.

`Inspection.html`

```html
<main>
  <h1>Inspection report</h1>
  <p><label for="site">Site</label> <input id="site" type="text" bind:value="Site" /></p>
  <p><label for="notes">Notes</label> <textarea id="notes" bind:value="Notes"></textarea></p>
  <p><label><input id="passed" type="checkbox" bind:checked="Passed" /> Passed</label></p>
  <button id="export" on:click="Export">Export PDF</button>
</main>
```

`Inspection.cs`

```csharp
using OneUI.Components;

public partial class Inspection
{
    [State]
    public partial string Site { get; set; }

    [State]
    public partial string Notes { get; set; }

    [State]
    public partial bool Passed { get; set; }

    public Action? ExportRequested { get; set; }

    public Inspection()
    {
        Site = "";
        Notes = "";
    }

    private void Export() => ExportRequested?.Invoke();
}
```

`Program.cs`

```csharp
using OneApp;

var report = new Inspection();
using var host = AppHost.Create(new AppOptions(report) { Title = "Inspection", AppId = "org.example.Inspection" });
report.ExportRequested = () => host.MainWindow.ExportPdf("inspection.pdf");
host.Run();

```

The button writes `inspection.pdf` with the site, the notes, the ticked box and the heading, in tagged PDF that readers and screen readers can navigate. The same works from tests: `oneapp export-pdf --out report.pdf` (or the `export_pdf` verb) exports the running app's page after the harness has typed into it. Page size, margins, tagging and print rules are options; fillable form fields and the browser path are not covered. [docs/pdf.md](docs/pdf.md)

## Platforms

| Platform | Window and drawing | Desktop services | Accessibility | Packaging |
|---|---|---|---|---|
| Linux | Wayland (server-side decorations, layer-shell overlays) and X11; Vulkan | tray, notifications, file dialogs, global hotkeys, screenshots and single instance through the desktop portals and the session bus | AT-SPI | `.deb`, AppImage, desktop entry |
| macOS (Apple silicon) | Cocoa; Metal | menu bar, status item, notifications, file dialogs, single instance | NSAccessibility | `.app` bundle, `.dmg` |
| Windows | Win32; Vulkan where the driver has it, otherwise OneRender's CPU rasterizer shown through GDI | menu bar, tray icon, notifications, file dialogs, global hotkeys, screenshots, single instance | UI Automation | `.msix` (signed with your certificate, a store thumbprint or Microsoft's cloud signing; `oneapp install` adds a Start-menu entry) |
| iOS and iPadOS | UIKit; Metal | touch, soft keyboard, safe-area insets, status bar style, open URL, share | UIAccessibility (VoiceOver) | `.ipa`, Simulator app |
| Android | `NativeActivity`; Vulkan, or the CPU rasterizer | touch, soft keyboard, back gesture, system bars, open URL, share | accessibility node provider (TalkBack) | `.apk`, `.aab` |
| Browser | Components only, in `RecursiveAI.OneApp.Browser`: custom elements on `browser-wasm`, drawn by the browser | | the browser's | static folder |

Native apps are NativeAOT- and trim-compatible. `AppHost` with HTML pages is native only. [docs/mobile.md](docs/mobile.md) covers the phone and tablet hosts.

## Everything else

- **Embedding.** A window's page is over a `MutableDocument`; a frame hook, `Invalidate` and a custom-element hook let another document layer attach. [docs/embedding.md](docs/embedding.md)
- **Hot reload.** Saving a stylesheet restyles the running app; saving a template applies it in place, keeping state, focus and scroll, and a template that needs new code rebuilds and restarts the app; errors leave the app as it was. [docs/hot-reload.md](docs/hot-reload.md)
- **Harness.** Debug builds listen for MCP on a local socket, so tests and automation tools can click, type, query the DOM and accessibility tree and capture pixels; Release builds contain no listener. [docs/harness.md](docs/harness.md)
- **Accessibility.** AT-SPI on Linux, NSAccessibility on macOS, UI Automation on Windows, UIAccessibility on iOS and an accessibility node provider on Android, all from OneHtml's accessibility tree. [docs/accessibility.md](docs/accessibility.md)
- **Windows.** Maximize, minimize, fullscreen, move, resize, center, hide, display list, remembered placement, and frameless windows with a page-drawn title bar (`--app-region: drag`). [docs/window.md](docs/window.md)
- **Links, lifecycle, taskbar, login start, permissions, transparent windows.** [docs/integration.md](docs/integration.md)
- **Desktop shell.** Windows, dialogs, overlays, menus, tray, notifications, file dialogs, hotkeys, screenshots, single instance. [docs/shell.md](docs/shell.md)
- **Selecting and copying text.** Drag, double-click, triple-click and Shift+click select page text, Ctrl/Cmd+C copies it, and CSS `user-select` and `cursor` control it. [docs/components.md](docs/components.md)
- **System appearance.** Pages follow the system's light or dark scheme, reduced motion and text size, restyle when they change, and apps and windows can choose their own scheme. [docs/appearance.md](docs/appearance.md)
- **Fonts and emoji.** Installed system fonts by name (collections included), per-script and per-language fallback for CJK, Arabic, Indic, Thai and the rest, the platform's UI fonts for `system-ui`, and a switch for bundled-only output; colour emoji on the GPU and in captures; a font the reader cannot load is skipped, not fatal. [docs/fonts.md](docs/fonts.md)
- **Links and keys.** `<a href>` opens web and mail addresses in the system's handler and scrolls `#fragment` links into view, with a cancelable `LinkActivated` hook and `OpenUrl`; keys with nothing focused reach root handlers and window-level hooks; `accesskey` works. [docs/links.md](docs/links.md)
- **Images.** `<img>`, `srcset`, `<picture>` and CSS `url()` load from relative paths, `file:`, `http(s):` and `data:` addresses, with `load` and `error` events; project files marked `OneAppAsset` ship in every package. [docs/images.md](docs/images.md)
- **PDF.** Export a window or one element, with the values people typed, to tagged PDF. [docs/pdf.md](docs/pdf.md)
- **PDF in frames.** `RecursiveAI.OneApp.Pdf` shows PDF documents, scrollable, in `iframe`, `object` and `embed`. [docs/pdf-embed.md](docs/pdf-embed.md)
- **Crashes.** `AppHost.UnhandledException` sees every unhandled exception with its source and lets the app keep running; a crash report is written locally before the process ends. [docs/crash-reports.md](docs/crash-reports.md)
- **Components in a native window.** [docs/components.md](docs/components.md)
- **Kit.** Tokens, components and parameters; the look follows shadcn/ui's published design and is not affiliated with it. [docs/kit.md](docs/kit.md)
- **Browser.** [docs/browser.md](docs/browser.md)
- **Template.** `dotnet new oneapp`. [docs/templates.md](docs/templates.md)
- **Mobile.** Touch, the soft keyboard, back, safe areas and system bars on iOS and Android; `oneapp run --ios` and `--android` build, install and start the app with the harness reachable. [docs/mobile.md](docs/mobile.md)
- **Packaging.** `.deb`, AppImage, `.msix`, `.app` and `.dmg`, a static web folder, `.apk`, `.aab` and `.ipa`, each with install, update and uninstall steps. [docs/packaging.md](docs/packaging.md)
- **In-app updates.** A signed manifest, a resumable verified download, replace and restart on AppImage, Windows, MSIX and macOS, and a kit banner. [docs/updates.md](docs/updates.md)

## Building from source

```
dotnet build OneApp.slnx
dotnet test --project tests/OneApp.Tests
```

`RecursiveAI.OnePlatform` and `RecursiveAI.OneUI` are referenced one of two ways, chosen by the MSBuild property `OneAppSiblingSources` (default in `Directory.Build.props`). With `true` the projects reference sibling checkouts (`../oneplatform-csharp`, `../oneui-csharp`), for developing the three together. With `false` they are package references, at `OnePlatformVersion` and `OneUIVersion` from `Directory.Packages.props`, and the repository builds on its own: `dotnet build -p:OneAppSiblingSources=false`. To try that against unreleased packages, pack the two libraries into a folder and add `-p:OnePlatformVersion=<version> -p:OneUIVersion=<version> -p:RestoreAdditionalProjectSources=<folder>`. `samples/` has a hello window (`Hello`), the kit gallery, a native component sample, a desktop-shell demo, `Relay` (a multi-screen app that runs on every target, with `Relay.Browser`), phone samples (`Phone`, `Mobile`), an installer check app (`Installable`) and browser samples. Set `ONEAPP_ARTIFACTS` to choose where build output goes.

The tests run on the headless backend and open no window, tray item or dialog on your desktop. A test that needs a real window on macOS must skip unless `ONEPLATFORM_LIVE_DESKTOP=1` is set, so background runs on a logged-in Mac never touch the session.

Licensed under MIT OR Apache-2.0.
