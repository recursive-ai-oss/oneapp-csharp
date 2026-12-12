# The `dotnet new` template

```
dotnet new install RecursiveAI.OneApp.Templates
dotnet new oneapp -n MyApp
cd MyApp
dotnet tool restore        # the oneapp tool, from .config/dotnet-tools.json
dotnet oneapp doctor       # what this computer has and lacks, see prerequisites.md
dotnet run                 # the window
```

Check [prerequisites.md](prerequisites.md) before the first command that needs a native toolchain (`oneapp install`, `oneapp package`) or a phone or browser target.

## What you get

| File | |
|---|---|
| `MyApp.csproj` | NativeAOT on, warnings as errors, the app's identity (`OneAppId`, `OneAppName`, `OneAppVersion`, `OneAppIcon`, see [packaging](packaging.md)). References `RecursiveAI.OneApp` and `RecursiveAI.OneApp.Kit` and nothing else. |
| `Program.cs` | Creates the app host with the root component and runs it. `--headless` runs without a window or GPU, for driving through the harness. `oneapp run --headless` needs no flag handling here: the tool asks for the headless backend and the app then uses no GPU whatever this file says. |
| `Greeter.cs` | The app's logic as a plain class with no UI types (the greeting and the button's text). `Program.cs` creates it once and passes it to `MainPage` as a `[Param]`, the structure [app-structure.md](app-structure.md) describes. |
| `MainPage.html`, `.css`, `.cs` | One component built from the kit: a card with a text field and a counter button. Every binding is checked when the project builds. The page lays out inside the safe area on a phone ([mobile](mobile.md#safe-area)), and its padding adds `env(safe-area-inset-*)`, which is 0 there ([mobile](mobile.md#safe-area)). |
| `icon.png` | The launcher icon, 512 px square; replace it. A square PNG of 432 px or more stays sharp on every launcher, and `oneapp package` warns about a smaller one. |
| `.gitignore` | `bin/`, `obj/`, `artifacts/` and what `oneapp package` writes: the `dist/` folder and package files (`*.apk`, `*.aab`, `*.ipa`, `*.msix`, `*.AppImage`, `*.deb`, `*.dmg`). |
| `.config/dotnet-tools.json` | The `oneapp` tool, so a clone builds and drives the app with `dotnet oneapp ...`. |

The markup compiler and the build step that makes each `.html` file and its `.css` neighbour a component template come with `RecursiveAI.OneUI`, which the two packages bring in. A template sees the `using` directives and namespaces of its component's `.cs` file, so a binding can name a type without qualifying it. An `.html` file with no component class of its name beside it is plain data (a page embedded as a resource, say), not a template, and is skipped; set `OneUIStrictTemplates` to `true` to make it an error instead.

## Options

| Option | Default | |
|---|---|---|
| `-n`, `--name` | the output folder's name (`MyApp` in the sample above, where `-n` names the folder) | Project, namespace and window title. `dotnet new` names a project after its output folder whenever `-n` is absent, so `-o DIR` alone gives a project called `DIR`. |
| `--appId` | `dev.example.myapp` | Application id: the desktop entry name on Linux, the bundle identifier on macOS. Use your own reverse-DNS name. |
| `--browser` | off | Also creates `MyApp.Browser`: a `browser-wasm` project with the same page as a custom element and an `index.html`, see [browser.md](browser.md#a-browser-project-beside-a-desktop-app). |
| `--oneappVersion` | the version of the template package (set when it is packed) | The version of the three OneApp packages to reference. |

## Driving it

```
dotnet oneapp run . --headless --detach     # a Debug build with the development listener on
dotnet oneapp call status
dotnet oneapp click '#count'
dotnet oneapp query '#count'                # "Clicked 1 times"
dotnet oneapp capture --out page.png
dotnet oneapp install .                     # NativeAOT publish and a launcher entry
```

See [harness](harness.md) for the verbs and [packaging](packaging.md) for install and package formats.

## Building the template from source

`dotnet pack src/OneApp.Templates` writes the package; `dotnet new install <file.nupkg>` installs it from a folder. To try a generated app against unreleased packages, pack the OneApp packages into a folder, add that folder as a source in a `nuget.config` above the app, and pass `--oneappVersion` with the packed version.

The sample follows [app-structure.md](app-structure.md): the logic is a plain class and the page gets it as a parameter. When an app grows, add classes beside `Greeter` the same way.
