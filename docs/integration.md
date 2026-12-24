# Links, lifecycle, taskbar, login start, permissions and transparent windows

How the app meets the system around it. Each piece is a member of `AppHost` or `AppWindow`, a few lines in the project file for the manifests, and a harness verb for headless tests. The platform pieces underneath are `RecursiveAI.OnePlatform`'s (`app-integration.md` there lists what each system does).

## Links that open the app

```xml
<!-- the project -->
<ItemGroup>
  <OneAppUrlScheme Include="myapp" />
</ItemGroup>
```

```csharp
var host = AppHost.CreateOrActivate(new AppOptions(...) { AppId = "org.example.Notes", SingleInstance = true, UrlSchemes = ["myapp"] }, args);
host.UrlOpened += link => Open(link);          // "myapp:note?id=3"
```

`UrlOpened` is raised on the UI thread for a link on the command line at launch, a link handed to the running copy by a later launch (a single-instance app), one the system delivers to the running app (macOS `open myapp:`, iOS, Android), and the harness's `url_open`. Links given at launch arrive on the first turn of the loop, so a handler attached right after `Create` sees them. The text is untrusted: parse it and check what it asks for.

The system sends links to the app only where the scheme is declared, and `oneapp install` / `oneapp package` write that from the `OneAppUrlScheme` items (or the `OneAppUrlSchemes` property, `;`-separated):

| System | Written to |
|---|---|
| Linux | `MimeType=x-scheme-handler/<scheme>;` in the desktop entry (deb, AppImage, `oneapp install`); `oneapp install` also makes the entry the user's default in `mimeapps.list`, and `uninstall` takes it out again. |
| Windows | A signed MSIX: the `windows.protocol` extension. Files install: `HKCU\Software\Classes\<scheme>` with a marker value, removed by the uninstaller while it still starts the app; the install stops if another program registered the scheme for the user; if one holds it for all users, or has taken over the app's key, the app installs without it, links keep opening that program, and `oneapp install` prints a warning naming the scheme. |
| macOS, iOS | `CFBundleURLTypes` in `Info.plist`. |
| Android | An `android.intent.action.VIEW` intent filter on the activity (`singleTask`, so a link reaches the running copy). |

Web, file and mail schemes are refused. `UrlOpened` and the router only get links with a declared scheme: any other link is dropped however it arrives, whether from the command line, a later launch, a D-Bus `Open`, the system (macOS, iOS, Android) or `AppHost.PostUrl`. `AppHost.Activated` still reports a later launch as it was made.

The one exception is Android: an `http:` or `https:` link the system delivers, through an intent filter you add to the app's manifest (verified app links), raises `UrlOpened`. It does not go to the router. Any app can send your activity an explicit intent with any address, so check the host yourself before you act on it or pass it to `Router.Open`. `AppHost.PostUrl` and `url_open` drop web links there too.

A program run in place (not installed) calls `AppHost.RegisterUrlSchemes()` and `UnregisterUrlSchemes()` (Linux desktop file and default handler, Windows per-user registry); they throw `ShellUnavailableException` on systems that read the manifest instead.

## Lifecycle

`AppHost.LifecycleChanged(AppLifecycleState)` and `IsInForeground`: `Paused` and `Resumed` (Android, iOS), `LowMemory` (drop caches you can rebuild), `SessionEnding` (the user is logging out or shutting down: save now). Desktops raise `SessionEnding` only.

## Taskbar, dock and launcher

`AppWindow.SetTaskbarProgress(TaskbarProgressState, fraction)` and `SetBadgeCount(int)`, with `CanShowTaskbarStatus` and the values read back. Windows draws a progress underline and a red disc on the taskbar button, macOS a dock-tile bar and badge, iOS the icon badge, Linux sends the launcher-entry signal (KDE Plasma's task manager draws it; other shells may not). Android and the browser have none: the call throws `ShellUnavailableException`.

## Login start

`AppHost.EnableAutostartAsync(arguments?)`, `DisableAutostartAsync()`, `GetAutostartState()`, `CanAutostart`, keyed by `AppOptions.AppId`: an XDG autostart entry (the Background portal in a sandbox), the per-user `Run` key, a macOS login item or launch agent. The entry starts the app that wrote it: the program itself (an apphost, a NativeAOT binary, the AppImage), and for a development run started as `dotnet App.dll` the `dotnet` host with that same `App.dll`, then your arguments.

## Permissions

`AppHost.GetPermissionStatusAsync(PermissionKind)` and `RequestPermissionAsync(PermissionKind)` for camera, microphone, notifications and location. Declare why, once, for every system:

```xml
<ItemGroup>
  <OneAppPermissionUsage Include="Camera" Description="Scans the code on your badge." />
</ItemGroup>
```

Android gets the matching `uses-permission` entry; macOS and iOS get the `NS…UsageDescription` key with that sentence (without it the system ends the app at the first request).

## Transparent windows

`AppWindowOptions.Transparent` (and `AppOptions.Transparent` for the first window): the desktop shows through wherever the page paints no background. Use it with `Frameless` and `--app-region: drag`. It is drawn on the CPU (`Presenter` says `Transparent`) with premultiplied pixels; captures keep straight alpha. Available on Windows, Wayland, X11 with a compositing manager and macOS; elsewhere `OpenWindow` throws `PlatformException` with the reason.

## Headless tests

When the app runs on stand-ins (`AppOptions.DesktopServices`, the default on the headless backend), nothing reaches the machine: login start, permissions and taskbar status are remembered in memory, and these verbs drive them (see `harness.md`): `url_open`, `document_open`, `lifecycle`, `taskbar_status`, `permission`, `autostart`.
