# OneApp

[Website](https://recursiveai.org/oneapp/) · [Docs](https://recursiveai.org/oneapp/docs/) · [Cookbook](https://recursiveai.org/oneapp/cookbook/)

**Desktop and phone apps in .NET with HTML and CSS components and C# behind them, drawn by its own engine on the GPU (no Chromium, no system webview), and runnable in the browser as WebAssembly.**

You write each screen as an HTML and CSS template plus a C# class. OneApp draws it with its own HTML and CSS engine on the GPU, in a native window on Windows, macOS, Linux, iOS and Android: no bundled browser, no system webview, no JavaScript runtime. The stack: [OneUI](https://www.nuget.org/packages/RecursiveAI.OneUI) is the component model (in `RecursiveAI.OneUI`, pulled in by OneApp), `OneApp.Kit` the ready-made components, and [onerender](https://github.com/recursive-ai-oss/onerender-csharp) the HTML and CSS engine that styles, lays out and paints the page. The same components also compile to WebAssembly and run in a web page as custom elements. The default kit looks like [shadcn/ui](https://ui.shadcn.com).

[![NuGet](https://img.shields.io/nuget/v/RecursiveAI.OneApp)](https://www.nuget.org/packages/RecursiveAI.OneApp)
[![CI](https://github.com/recursive-ai-oss/oneapp-csharp/actions/workflows/ci.yml/badge.svg)](https://github.com/recursive-ai-oss/oneapp-csharp/actions/workflows/ci.yml)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](#install)
[![License](https://img.shields.io/badge/license-MIT%20OR%20Apache--2.0-blue)](#license)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/recursive-ai-oss/oneapp-csharp/main/docs/img/relay-overview-dark.png">
  <img alt="Relay, a deployment console written with OneApp: a sidebar, four headline numbers with trend lines, a traffic chart, a bar chart of deployments per week and a recent-activity list, in the light theme." src="https://raw.githubusercontent.com/recursive-ai-oss/oneapp-csharp/main/docs/img/relay-overview-light.png">
</picture>

*[Relay](samples/Relay), a sample app: charts, a sortable table, dialogs and a command palette from the kit. The window above was captured headlessly through the app's own test harness; the same source runs in a browser tab.*

## Install

```sh
dotnet new install RecursiveAI.OneApp.Templates
dotnet new oneapp -n MyApp
cd MyApp && dotnet tool restore && dotnet run
```

Requires .NET 10 (`net10.0`). The template references `RecursiveAI.OneApp` (the app host) and `RecursiveAI.OneApp.Kit` (the components), and brings the `oneapp` tool, which runs, drives and packages your app.

## A component

A component is a template, an optional stylesheet and a partial class of the same name.

`Greeting.html`

```html
<Theme>
  <Card>
    <CardHeader>
      <CardTitle>Hello, {Name}</CardTitle>
    </CardHeader>
    <CardContent>
      <Label For="name">Your name</Label>
      <Input Id="name" Value="{Name}" OnValueChange="{v => Name = v}" />
    </CardContent>
    <CardFooter>
      <Button Id="count" OnClick="{() => Clicks++}">Clicked {Clicks} times</Button>
    </CardFooter>
  </Card>
</Theme>
```

`Greeting.cs`

```csharp
using OneApp.Kit;
using OneUI.Components;

public partial class Greeting
{
    [State]
    public partial string Name { get; set; }

    [State]
    public partial int Clicks { get; set; }

    public Greeting() => Name = "World";
}
```

`Program.cs`

```csharp
using OneApp;

using var host = AppHost.Create(new AppOptions(new Greeting()) { Title = "Greeting", AppId = "org.example.Greeting" });
host.Run();
```

`[State]` marks a partial property; the source generator writes the code that updates only the nodes bound to it when it changes. The two namespaces: `OneUI` is the component model (`[State]`, the template compiler) and comes with `RecursiveAI.OneUI`, which the packages bring in; `OneApp.Kit` holds the ready-made components (`Card`, `Input`, `Button`), and `<Theme>` wraps a page in the kit's colours, fonts and base text style (light or dark). `AppHost` is the native window and its loop.

Typing in the field updates the title and clicking the button updates its label; only the nodes bound to the changed state are touched, and the window draws a frame only when something changed. A binding to a member that does not exist, or a CSS property the engine does not support, is a build error. [Getting started](docs/getting-started.md) has the plain-HTML form and how to structure an app around plain classes.

<p>
  <img alt="The Relay deployments screen: a filter row, a sortable table of deployments with status badges, and paging." src="https://raw.githubusercontent.com/recursive-ai-oss/oneapp-csharp/main/docs/img/relay-deployments-light.png" width="560">
  <img alt="Relay at phone width, with a tab bar in place of the sidebar." src="https://raw.githubusercontent.com/recursive-ai-oss/oneapp-csharp/main/docs/img/relay-phone-light.png" width="170">
</p>

## Why OneApp

- **No browser engine to ship.** A hello-world window is a 45 MB NativeAOT executable (the app compiled ahead of time to native code, no .NET install needed); Electron 45.7's runtime alone is 287 MB.
- **Less memory, same idle.** 97 MB for that window against 206 MB across Electron's five processes; both use 0 CPU idle, because OneApp draws only when something changed. [Method](docs/comparison.md#the-numbers).
- **One codebase, one look, every platform.** The same components run on Windows, macOS, Linux, iOS and Android, and in a browser as WebAssembly custom elements (components a page loads like any web component), drawn by one engine rather than each system's webview.
- **Testable like a person uses it.** Debug builds let tests and AI agents drive the running app (click, type, read the page and its accessibility tree, take screenshots) over MCP, a standard protocol for tools, with no window on your screen ([harness](docs/harness.md)).

[How OneApp compares](docs/comparison.md) with Electron, Tauri, Avalonia, MAUI and Blazor Hybrid, including what they do better.

## Is the engine real?

OneApp does not use a browser engine; it uses [onerender](https://github.com/recursive-ai-oss/onerender-csharp), our own HTML and CSS engine. Its layout is compared element by element with Chrome ([99.967% of elements within tolerance on six document templates](https://github.com/recursive-ai-oss/onerender-csharp/blob/main/docs/geometry-differential.md)) and it passes 19,052 tests of the Web Platform Tests `css/` tree, scoring slightly above Chrome 156 under the same judge ([results](https://github.com/recursive-ai-oss/onerender-csharp/blob/main/docs/wpt-results.md)). The kit is compared side by side with shadcn/ui's rendered components ([kit](docs/kit.md)). OneApp itself is a stable 1.x release on nuget.org (1.8.1).

## Packages

| Package | For |
|---|---|
| `RecursiveAI.OneApp` | The app host: windows, the loop, input, the desktop shell, accessibility, the test harness |
| `RecursiveAI.OneApp.Core` | Router with history and deep links, a typed per-user settings store, and typed localised strings checked at build time; shared by the desktop and browser hosts |
| `RecursiveAI.OneApp.Kit` | Ready-made components styled after shadcn/ui: button, input, card, dialog, table, tabs and more |
| `RecursiveAI.OneApp.Browser` | Runs the same components in a web page on WebAssembly, as custom elements |
| `RecursiveAI.OneApp.Cli` | The `oneapp` tool: run, drive and package your app (`.deb`, AppImage, MSIX, DMG, APK, IPA) |
| `RecursiveAI.OneApp.Templates` | The `dotnet new oneapp` project template |
| `RecursiveAI.OneApp.Pdf` | Shows PDF documents inside a window's `iframe`, `object` and `embed` elements |
| `RecursiveAI.OneApp.Push` | Server-side push notification sender for APNs and Firebase, usable without an app host |

## Where it runs

Windows, macOS (Apple silicon), Linux (Wayland and X11), iOS, Android, and the browser as WebAssembly custom elements. [Platform table](docs/platforms.md).

## Limits

OneApp's engine implements HTML and CSS itself, so layout can differ from Chrome's in places, and a native app does not run JavaScript: npm libraries are not usable there. The kit covers shadcn/ui's common components, not a complete desktop control set. [More](docs/comparison.md#limits).

## Where to go

- [Getting started](docs/getting-started.md) and [structuring an app](docs/app-structure.md).
- [The kit](docs/kit.md) and [components](docs/components.md).
- [Platforms](docs/platforms.md), [browser](docs/browser.md) and [packaging](docs/packaging.md).
- [The test harness](docs/harness.md).
- The full [documentation index](docs/README.md).

## License

Licensed under either of [MIT](LICENSE-MIT) or [Apache-2.0](LICENSE-APACHE) at your option.

Copyright (c) Recursive AI, LLC.
