# Desktop shell

What an app can do around its page: several windows, menus, and the desktop's own services. All of it is called on the UI thread, the one that made the `AppHost`.

## Windows

`AppHost.Create(options)` opens the first window. `host.OpenWindow(new AppWindowOptions(html) { ... })` opens more, each with its own page, setup callback and `AppWindow` handle.

| You ask for | You get |
|---|---|
| nothing special | an ordinary decorated window: movable, resizable, with a title and size limits (`MinWidth`..`MaxHeight`) |
| `Parent = someWindow` | a dialog: the window system keeps it above the parent (`xdg_toplevel.set_parent`) |
| `Overlay = new OverlayOptions { ... }` | a keep-on-top window without a frame: a `wlr-layer-shell` surface on Wayland, a dock-type window on X11. Throws `OverlayUnavailableException` when the compositor has no layer shell, unless `OverlayOptions.FallbackToToplevel` is set |

Every window carries `AppOptions.AppId` as its app id, which the window system matches to the app's `.desktop` file (icon, grouping, task switcher). Frames come from the compositor (server-side decorations) where it offers them and from the platform layer where it does not (`AppOptions.Decorations` and `AppWindowOptions.Decorations` override).

Closing a window leaves the others open. The app ends when its last *main* window closes (`ExitPolicy.LastMainWindowClosed`, the default): ordinary windows are main windows, dialogs and overlays are not (`AppWindowOptions.IsMain` overrides). `ExitPolicy.Never` keeps a tray app alive with no window until `host.Quit()`. `AppWindow.CloseRequested` lets the app answer the close button itself ("save changes?") instead of closing; `Closed` fires once when the window is gone.

`host.Step()` draws every window whose page changed and sleeps in the operating system when none did. `host.Post(action)` queues work for the UI thread from any thread.

## Menus

`host.ShowMenu(window, new Menu(new MenuItem("Copy", () => ...) { Shortcut = "Ctrl+C" }, MenuItem.Separator(), ...), x, y)` opens a popup window next to a point of `window` (in its pixels), drawn by the page renderer. Items have a label, a callback, an optional shortcut hint, `Enabled` and `Checked`.

- Arrow keys, Home and End move through enabled items (wrapping); Enter or Space picks; Escape closes.
- A pointer hover highlights an item; a left click on one picks it.
- A click outside the menu (in the app, or on the desktop, where the compositor's popup grab ends it) dismisses it without picking.
- The callback runs on the UI thread *after* the menu has closed, so it can open a dialog or another menu. Only one menu is open at a time.
- A grabbing popup needs a recent click or key press in the parent window, so call `ShowMenu` from an input handler.

Linux has no global menu bar, so an app menu is part of the page: each title in the page's own menu strip calls `ShowMenu` at its bottom-left corner. On macOS the same `Menu` and `MenuItem` types will also be able to fill the system menu bar; only the host differs, not the item model.

## Desktop services: `host.Shell`

Each call returns a task that completes on the UI thread. A service the session lacks throws `DBusServiceUnavailableException` through the task, naming the interface and the bus name; nothing is skipped silently.

| Call | Service | Notes |
|---|---|---|
| `NotifyAsync(AppNotification)` | `org.freedesktop.portal.Notification`, else `org.freedesktop.Notifications` | buttons and the default click are callbacks |
| `OpenFilesAsync`, `OpenFolderAsync`, `SaveFileAsync` | `org.freedesktop.portal.FileChooser` | paths, or empty / null when cancelled |
| `ShowTrayAsync(title, icon, items)` | `org.kde.StatusNotifierItem` with a dbusmenu | needs a StatusNotifierWatcher (Plasma's tray has one) |
| `BindHotkeysAsync(Hotkey[])` | `org.freedesktop.portal.GlobalShortcuts` | the desktop may ask the user to confirm the keys |
| `TakeScreenshotAsync()` | `org.freedesktop.portal.Screenshot` | local path of the image |

The session bus connection is made on first use. Its signals and replies reach the UI thread through `DBusConnection.Dispatcher`, which the host points at `Post`. The host also tells the portal the app's id (`org.freedesktop.host.portal.Registry`), because a program that no sandbox names is anonymous to the portals, and the portals refuse requests that need an id.

## One copy per session

Set `AppOptions.SingleInstance` and start with `AppHost.CreateOrActivate(options, args)`. The first launch owns the bus name `AppId`; a later launch hands its arguments over and gets `null`, so `Main` returns. The first copy then brings its main window to the front, un-minimized and focused, with `Window.Activate` and the activation token the launcher gave the second launch (`XDG_ACTIVATION_TOKEN`, or `DESKTOP_STARTUP_ID` on X11), and raises `host.Activated` on its UI thread. If the window system cannot do it (a Wayland compositor without `xdg_activation_v1`), `host.ActivationFailed` and `host.LastActivationFailure` carry the typed exception (`ActivationUnavailableException.Requirement` names what is missing) and `Activated` still follows. A compositor may also refuse a launch it cannot tie to a user action and only flag the window in the task switcher. `AppOptions.ActivateOnSecondLaunch = false` leaves the window alone so the handler decides. On Windows the launching process must also call `WindowActivation.AllowForeground` for the first instance's process; the host does not yet do that (the hand-over carries no process id).

## Installing for the current user: `oneapp install`

```
oneapp install <project|dir> [--configuration Release] [--rid linux-x64] [--no-aot]
oneapp uninstall <app id|project|dir>
```

The app names itself in its project file:

```xml
<OneAppId>org.example.Notes</OneAppId>          <!-- required: reverse DNS; desktop file, icon, window app id -->
<OneAppName>Notes</OneAppName>
<OneAppComment>Short description</OneAppComment>
<OneAppCategories>Office;</OneAppCategories>
<OneAppIcon>assets/icon.png</OneAppIcon>         <!-- PNG or SVG, relative to the project -->
```

`install` publishes the app (NativeAOT when the project sets `PublishAot`; `--no-aot` publishes a self-contained managed build) and writes, under `D` = `$XDG_DATA_HOME` (else `~/.local/share`):

| Path | Content |
|---|---|
| `D/oneapp/apps/<id>/` | the published files |
| `D/applications/<id>.desktop` | Desktop Entry: `Name`, `Comment`, `Exec` (absolute, quoted per the spec, with `%U`), `Icon=<id>`, `Terminal=false`, `StartupWMClass=<id>`, `Categories` |
| `D/icons/hicolor/<W>x<H>/apps/<id>.png` or `scalable/apps/<id>.svg` | the icon, sized from the PNG header |

The app's `AppOptions.AppId` should equal `OneAppId`: the compositor ties a window to its entry by that name. `DBusActivatable` is not written; a second launch runs the binary, which hands over and exits (see above). `uninstall` removes exactly those three things. Linux only for now.
