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

## Start-up time

A NativeAOT app (`PublishAot`) starts with its code already compiled. An app run by the JIT (a plain `dotnet run`, build or publish) spends its first second compiling the engine's style, layout and paint code, which a large first page makes visible. The package's build targets therefore turn tiered profile-guided optimisation off (`TieredPGO` false in the runtime configuration) for such apps: measured on a cold process it takes 10 to 25 percent off creating a page of several thousand paragraphs, and an app that is mostly idle gains nothing from the profiling it would do. On a small page the saving is lost in the noise (the Contacts sample, 100,000 rows virtualised, answered its first harness query in a median of about 5.3 s either way on a shared test machine), so expect it on pages with a lot to create. Set `<TieredPGO>true</TieredPGO>` in the project to keep the runtime's default, or run with `DOTNET_TieredPGO=1`. `TieredCompilation=0` is not set: it speeds the first paint further but slows the start of everything else and loses the optimising tier.
