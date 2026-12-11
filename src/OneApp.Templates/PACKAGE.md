# RecursiveAI.OneApp.Templates

The `dotnet new` template for an app built on RecursiveAI.OneApp: a window with one kit-based component, ready to run.

```
dotnet new install RecursiveAI.OneApp.Templates
dotnet new oneapp -n MyApp
cd MyApp
dotnet tool restore
dotnet run
```

The app has one markup component built from the kit (`MainPage.html`, `MainPage.css`, `MainPage.cs`), the app host in `Program.cs`, an app id and an icon, and the `oneapp` tool in a local tool manifest. It references only `RecursiveAI.OneApp` and `RecursiveAI.OneApp.Kit`.

| Option | Meaning |
|---|---|
| `--appId dev.example.myapp` | The application id (desktop entry, bundle identifier). |
| `--oneappVersion <version>` | The OneApp package version to reference. Defaults to the version of this template package. |

`dotnet oneapp run . --detach` starts a Debug build with the development listener on, `dotnet oneapp click '#count'` and `dotnet oneapp capture --out out.png` drive it, and `dotnet oneapp install .` publishes it with NativeAOT and adds it to the launcher.

See [templates](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/templates.md) and [harness](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/harness.md).

Source and issues: <https://github.com/recursive-ai-oss/oneapp-csharp>. Licensed under MIT OR Apache-2.0.
