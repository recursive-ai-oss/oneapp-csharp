# MyApp

A OneApp desktop app. The page is `MainPage.html` (markup), `MainPage.css` and `MainPage.cs`; `Greeter.cs` is the app's logic as a plain class, which `Program.cs` creates and passes to the page; `Program.cs` opens the window.

Before the first build, check the machine: `dotnet oneapp doctor` (after `dotnet tool restore`) lists what each kind of build needs, what is present and how to install what is missing. `dotnet run` needs only the .NET 10 SDK; `oneapp install` and `oneapp package` (NativeAOT) also need a C toolchain, and Android, iOS and the browser need their own tools: [prerequisites](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/prerequisites.md).

```
dotnet tool restore                 # the oneapp tool
dotnet oneapp doctor                # what this computer has and lacks for each target
dotnet run                          # open the window
dotnet oneapp run . --detach        # Debug build with the development harness on
dotnet oneapp click '#count'        # drive it like a person
dotnet oneapp capture --out out.png
dotnet oneapp install .             # NativeAOT build and a launcher entry
dotnet oneapp package . --format apk --debug-key   # an Android package (needs the Android SDK and NDK, see docs/mobile.md)
dotnet oneapp run . --android       # build, install and start it on the connected phone or emulator, with the harness forwarded
```

Packages (`oneapp package`) are written to `dist/`, which `.gitignore` leaves out.

If a folder `MyApp.Browser` is here (`dotnet new oneapp --browser`), it is the same page as a browser project: `cd MyApp.Browser && dotnet run` serves it, `dotnet publish -c Release` writes a static site, and it needs the `wasm-tools` workload only for that publish. It compiles every `.cs`, `.html` and `.css` file of this folder except `Program.cs`, so a new component appears in both; keep desktop-only code out with an `Exclude` in `MyApp.Browser.csproj`.

Desktop services are on `host.Shell`: notifications, file dialogs, a tray icon, secrets (`SetSecretAsync`/`GetSecretAsync`/`DeleteSecretAsync`, kept by the system's keyring or credential store) and opening or revealing files (`OpenPathAsync`, `RevealPathAsync`). Headless runs answer them with stand-ins the harness can read (`secret_get`, `opened_files`).
