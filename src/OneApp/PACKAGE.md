# RecursiveAI.OneApp

Desktop and phone apps in .NET with HTML and CSS components and C# behind them, drawn by its own engine on the GPU (no Chromium, no system webview), and runnable in the browser as WebAssembly.

You write each screen as an HTML and CSS template plus a C# class. OneApp draws it with its own HTML and CSS engine on the GPU, in a native window on Windows, macOS, Linux, iOS and Android: no bundled browser, no system webview, no JavaScript runtime. The same components compile to WebAssembly and run in a web page as custom elements through [RecursiveAI.OneApp.Browser](https://www.nuget.org/packages/RecursiveAI.OneApp.Browser). [RecursiveAI.OneApp.Kit](https://www.nuget.org/packages/RecursiveAI.OneApp.Kit) has the ready-made components, styled after shadcn/ui.

A hello-world window is a 45 MB NativeAOT executable and 97 MB of memory, and an idle window uses no CPU: the loop sleeps in the operating system and draws only when the page changed. [Numbers and method, and how OneApp compares with Electron, Tauri, Avalonia, MAUI and Blazor Hybrid](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/comparison.md).

## Install

```sh
dotnet new install RecursiveAI.OneApp.Templates
dotnet new oneapp -n MyApp
cd MyApp && dotnet tool restore && dotnet run
```

Or add `RecursiveAI.OneApp` and `RecursiveAI.OneApp.Kit` to a `net10.0` project.

## A component

A component is a template, an optional stylesheet and a partial class of the same name. The build checks every binding, event and CSS property.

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

`AppHost` opens the window, mounts the component and runs the loop until the window closes. Pages written as plain HTML work the same way: `new AppOptions("<h1>Hello</h1>")`.

## Where to go

- [Getting started](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/getting-started.md), [structuring an app](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/app-structure.md), [components](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/components.md).
- [Platforms](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/platforms.md), [desktop shell](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/shell.md), [mobile](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/mobile.md), [accessibility](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/accessibility.md).
- [The harness](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/harness.md): Debug builds listen for MCP on a local socket, so tests and automation click, type, query the DOM and accessibility tree and capture pixels without a window on the screen. Release builds contain no listener.
- [Packaging](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/packaging.md) and the [`oneapp` tool](https://www.nuget.org/packages/RecursiveAI.OneApp.Cli).

Limits: the engine implements HTML and CSS itself, so layout can differ from Chrome's in places, and a native app does not run JavaScript. [More](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/comparison.md#limits).

Source and issues: <https://github.com/recursive-ai-oss/oneapp-csharp>. Licensed under MIT OR Apache-2.0.
