# RecursiveAI.OneApp.Core

The pieces an app needs beside its screens, on the .NET base library only, so they run in a native OneApp app and in a `browser-wasm` one alike:

- **Navigation**: a `Router` with a back stack, forward entries, named routes with parameters, deep links and a guard. The OneApp host connects the phone back gesture, the mouse's back button and Alt+Left to it; `RecursiveAI.OneApp.Browser` connects the browser's history.
- **Settings**: `SettingsStore<T>`, per-user typed settings that persist with a crash-safe write and raise a change event components bind to. Serialisation uses your own `JsonSerializerContext`, so it is NativeAOT- and trim-clean.
- **Localisation**: list JSON strings files (`Strings.json`, `Strings.ar.json`) as `OneAppStrings` items and a build step writes a typed `Strings` class, failing the build when a translation has a key the neutral file lacks or different placeholders. `Strings.SetCulture` switches the language at run time; `Dir` and `Lang` follow it for right-to-left layouts.

```csharp
var router = new Router(new RouteTable().Add("home", "/").Add("detail", "/items/{id}"));
router.Push(router.Url("detail", ("id", "42")));   // /items/42
router.Back();
```

Source and issues: <https://github.com/recursive-ai-oss/oneapp-csharp>. Licensed under MIT OR Apache-2.0.
