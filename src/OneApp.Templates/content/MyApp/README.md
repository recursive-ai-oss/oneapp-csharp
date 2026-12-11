# MyApp

A OneApp desktop app. The page is `MainPage.html` (markup), `MainPage.css` and `MainPage.cs`; `Greeter.cs` is the app's logic as a plain class, which `Program.cs` creates and passes to the page; `Program.cs` opens the window.

```
dotnet tool restore                 # the oneapp tool
dotnet run                          # open the window
dotnet oneapp run . --detach        # Debug build with the development harness on
dotnet oneapp click '#count'        # drive it like a person
dotnet oneapp capture --out out.png
dotnet oneapp install .             # NativeAOT build and a launcher entry
dotnet oneapp package . --format apk --debug-key   # an Android package (needs the Android SDK and NDK, see docs/mobile.md)
dotnet oneapp run . --android       # build, install and start it on the connected phone or emulator, with the harness forwarded
```

Desktop services are on `host.Shell`: notifications, file dialogs, a tray icon, secrets (`SetSecretAsync`/`GetSecretAsync`/`DeleteSecretAsync`, kept by the system's keyring or credential store) and opening or revealing files (`OpenPathAsync`, `RevealPathAsync`). Headless runs answer them with stand-ins the harness can read (`secret_get`, `opened_files`).
