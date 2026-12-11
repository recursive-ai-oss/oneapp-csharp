# Getting started

```
dotnet new install RecursiveAI.OneApp.Templates
dotnet new oneapp -n MyApp
cd MyApp && dotnet tool restore && dotnet run
```

The new app has one kit-based markup component, the app host, an app id and icon, and the `oneapp` tool ([templates.md](templates.md)).

## A component

A component is a template, an optional stylesheet and a partial class with the same name. The markup compiler in [RecursiveAI.OneUI](https://www.nuget.org/packages/RecursiveAI.OneUI) checks every binding, event and CSS property when the project builds.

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

Keep the app's data and rules in plain classes and hand them to components as parameters: [app-structure.md](app-structure.md) shows the structure, how a component follows a shared service, tests without a window, and what works with dependency injection containers.
