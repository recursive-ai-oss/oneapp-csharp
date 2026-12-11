# OneApp

**Desktop and phone apps in .NET with HTML and CSS components and C# behind them, drawn natively without Chromium or a system webview, and runnable in the browser as WebAssembly.**

You write each screen as an HTML and CSS template plus a C# class. OneApp draws it itself, on Windows, macOS, Linux, iOS and Android, with its own HTML and CSS engine on the GPU: no bundled browser, no system webview, no JavaScript runtime. The same components also compile to WebAssembly and run in a web page as custom elements. The default kit looks like [shadcn/ui](https://ui.shadcn.com).

[![NuGet](https://img.shields.io/nuget/v/RecursiveAI.OneApp)](https://www.nuget.org/packages/RecursiveAI.OneApp)
[![CI](https://github.com/recursive-ai-oss/oneapp-csharp/actions/workflows/ci.yml/badge.svg)](https://github.com/recursive-ai-oss/oneapp-csharp/actions/workflows/ci.yml)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](#install)
[![License](https://img.shields.io/badge/license-MIT%20OR%20Apache--2.0-blue)](#license)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/recursive-ai-oss/oneapp-csharp/main/docs/img/relay-overview-dark.png">
  <img alt="Relay, a deployment console written with OneApp: a sidebar, four headline numbers with trend lines, a traffic chart, a bar chart of deployments per week and a recent-activity list, in the light theme." src="https://raw.githubusercontent.com/recursive-ai-oss/oneapp-csharp/main/docs/img/relay-overview-light.png">
</picture>

*[Relay](samples/Relay), a sample app: charts, a sortable table, dialogs and a command palette from the kit. The window above was captured headlessly through the app's own test harness; the same source runs in a browser tab.*

## Why OneApp

- **No browser engine to ship.** A hello-world window is one 45 MB executable and 97 MB of memory. Electron 45.7's runtime alone is 287 MB on disk and a blank window takes 206 MB across five processes. Idle CPU is zero for both ([numbers and method](docs/comparison.md#the-numbers)).
- **One engine on every platform.** Tauri and Blazor Hybrid render in whatever webview the operating system has, at whatever version it has. OneApp draws every page itself, so a screen looks the same on all three desktops and on phones.
- **HTML and CSS, in C#.** Web skills, design systems and a shadcn/ui-style kit carry over, and the build checks every binding, event and CSS property. Avalonia and MAUI use XAML and have larger control sets and longer track records; MAUI has no browser target.
- **One codebase for desktop, phone and web.** The same components run natively and as WebAssembly custom elements ([browser](docs/browser.md)).
- **Apps you can test like a person uses them.** Debug builds listen for MCP on a local socket: click, type, query the DOM and accessibility tree and capture pixels without a window on your screen. The `Hello` sample's self-check opens a window, clicks, types and verifies the result in under 100 ms ([harness](docs/harness.md)).
- **Native where it counts.** NativeAOT, tray, notifications, file dialogs, global hotkeys, accessibility on every platform (AT-SPI, NSAccessibility, UI Automation, UIAccessibility, TalkBack), installers for `.deb`, AppImage, MSIX, DMG, APK and IPA.

[How OneApp compares](docs/comparison.md) with Electron, Tauri, Avalonia, MAUI and Blazor Hybrid, including what they do better.

## Install

```sh
dotnet new install RecursiveAI.OneApp.Templates
dotnet new oneapp -n MyApp
cd MyApp && dotnet tool restore && dotnet run
```

Target framework `net10.0`. The template references `RecursiveAI.OneApp` (the app host) and `RecursiveAI.OneApp.Kit` (the components), and brings the `oneapp` tool for running, driving and packaging.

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

Typing in the field updates the title and clicking the button updates its label; only the nodes bound to the changed state are touched, and the window draws a frame only when something changed. A binding to a member that does not exist, or a CSS property the engine does not support, is a build error. [Getting started](docs/getting-started.md) has the plain-HTML form and how to structure an app around plain classes.

<p>
  <img alt="The Relay deployments screen: a filter row, a sortable table of deployments with status badges, and paging." src="https://raw.githubusercontent.com/recursive-ai-oss/oneapp-csharp/main/docs/img/relay-deployments-light.png" width="560">
  <img alt="Relay at phone width, with a tab bar in place of the sidebar." src="https://raw.githubusercontent.com/recursive-ai-oss/oneapp-csharp/main/docs/img/relay-phone-light.png" width="170">
</p>

## Where it runs

Windows, macOS (Apple silicon), Linux (Wayland and X11), iOS, Android, and the browser as WebAssembly custom elements. [Platform table](docs/platforms.md).

## Limits

OneApp's engine implements HTML and CSS itself, so layout can differ from Chrome's in places, and a native app does not run JavaScript: npm libraries are not usable there. The kit covers shadcn/ui's common components, not a complete desktop control set. [More](docs/comparison.md#limits).

## Where to go

- **Start:** [getting-started](docs/getting-started.md), [the template](docs/templates.md), [structuring an app](docs/app-structure.md).
- **Build the UI:** [components](docs/components.md), [the kit](docs/kit.md), [hot reload](docs/hot-reload.md), [browser](docs/browser.md).
- **Desktop and phone:** [windows](docs/window.md), [desktop shell](docs/shell.md), [mobile](docs/mobile.md), [accessibility](docs/accessibility.md).
- **Test and ship:** [the harness](docs/harness.md), [packaging](docs/packaging.md), [in-app updates](docs/updates.md).
- **Everything else:** the [documentation index](docs/README.md), [CHANGELOG.md](CHANGELOG.md), [building from source](docs/building.md).

Related packages: `RecursiveAI.OneApp.Pdf` (PDFs in frames, [docs](docs/pdf-embed.md)), `RecursiveAI.OneApp.Push` (a server-side push sender, [docs](docs/push.md)).

## License

Licensed under either of [MIT](LICENSE-MIT) or [Apache-2.0](LICENSE-APACHE) at your option.

Copyright (c) Recursive AI, LLC.
