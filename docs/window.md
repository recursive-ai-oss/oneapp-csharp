# Windows: state, place, title bars, displays

An `AppWindow` is one window of the app. This page covers what a program can ask of it and what it can read back. Dialogs, overlays and the keep-on-top toggle are in [shell.md](shell.md).

All sizes and positions of this API are **device pixels** in the screen's pixel space (the space `AppHost.Displays` uses), apart from `AppWindowOptions.Width`/`Height`/`MinWidth`/..., which are logical units as before. `AppWindow.Scale` converts. Every member is for the UI thread.

## State

| Member | |
|---|---|
| `State`, `IsMaximized`, `IsFullscreen`, `IsMinimized`, `IsFocused`, `IsVisible` | what the window is now |
| `Maximize()`, `Minimize()`, `Restore()`, `Fullscreen = true/false`, `Focus()` | requests; the window system answers and the state changes when it agrees |
| `Resize(w, h)`, `MoveTo(x, y)`, `SetSizeLimits(...)`, `Center(display?)`, `MoveToDisplay(display)` | size and place |
| `Bounds`, `Placement`, `Scale`, `Display`, `CanPlace` | the current rectangle, the rectangle to restore to with the state, the scale, the display it is on |
| `Minimize()`, `CanMinimize` | minimize; where the window system offers none (a Wayland compositor that leaves it out of its capabilities) `CanMinimize` is false and `Minimize` throws `WindowOperationUnavailableException` (`operation` `minimize`); a custom title bar leaves its button out. The harness `window_state` reports `canMinimize` and answers `unavailable` |
| `Hide()`, `Show()`, `CanHide` | leave the screen and come back with the page and state kept |
| `StateChanged`, `MinimizedChanged`, `BoundsChanged`, `FocusChanged` | events, raised on the UI thread |

A call that the window system cannot honor throws `WindowOperationUnavailableException` (with `Operation`), never silently does nothing: `MoveTo` and `Center` on Wayland, where the compositor places windows (`CanPlace` is false), and `Hide` where the platform layer has none (`CanHide`; phones and browsers). `Maximize`, `Minimize`, `Restore` and `Fullscreen` are requests the window system may refuse; read the state or wait for `StateChanged`.

Where a window system sends no event for a move (X11 and Win32 report it with the next configure), `BoundsChanged` follows what the window reports at the next turn of the loop.

## Starting the window

`AppWindowOptions` (and the same names on `AppOptions` for the main window): `State` (normal, maximized, fullscreen), `X`/`Y` (screen pixels, ignored where windows cannot be placed), `Center`, `Frameless`, `Resizable`, `MinWidth`..`MaxHeight`, `KeepAbove`, `RememberPlacement`, `PlacementId`.

## Remember and restore

`RememberPlacement = true` writes the window's restored rectangle and state to `windows.json` in the app's state folder (`AppOptions.StateDirectory`, default the app id's folder under the user's local application data) when the window closes, and about a second after it last moved, resized or changed state, so a crash or a killed process keeps it. The next window with the same `PlacementId` (default `main`) opens with it. A rectangle that no connected display would show is moved onto one (`WindowPlacement.ClampTo` over the work areas of `AppHost.Displays`). On Wayland there is no position to remember; size and state are. A missing, cut-off or nonsensical file is treated as nothing remembered; a failed write is dropped.

## Displays

`AppHost.Displays` lists the screens primary first, each with `Bounds`, `WorkArea` (without panels, taskbar, dock, menu bar), `Scale` and `IsPrimary`. `AppHost.DisplaysChanged` is raised when the list differs after a window's move, resize or focus change; nothing polls. Every desktop gives the list, from the window system's own screen list (Wayland outputs, X11 RandR monitors, Windows monitors, macOS screens), in the units window positions use. On Wayland `WorkArea` equals `Bounds`, since the protocols have no work area. A headless app has no list unless `ONEAPP_DISPLAYS` is set. A headless run takes its screens from `ONEAPP_DISPLAYS="x,y,w,h[,scale];x,y,w,h[,scale]"`.

## Frameless windows and title bars

`Frameless = true` (or `Decorations = DecorationPreference.None`) draws no frame. The page draws its own title bar and says where it is with CSS:

```css
#bar { app-region: drag; }
#bar button { app-region: no-drag; }
```

- A press on a `drag` area asks the window system to move the window (`Window.StartMove`); a double click there maximizes, or restores a maximized window, unless `Resizable` is false. A right click opens the system's window menu where the window has no frame. A press on a `no-drag` area, or anywhere else, goes to the page.
- The border box of every `drag` element is a drag area and the border box of every `no-drag` element is cut out of it; where boxes overlap, the element later in the document wins. The property is not inherited.
- **This is an extension**, like the `-webkit-app-region` property frameless web apps use; the engine computes `app-region` and `-webkit-app-region`, and markup components accept both in their stylesheets, inline styles and `style:` directives. The custom property `--app-region`, which inherits, is still read when the engine finds no region at the point.
- On a frameless, resizable window a border of six logical units around the page (twelve at the corners) shows the resize cursor and a press starts a resize (`Window.StartResize`). The page does not see pointer events on that border.
- On macOS a press on a `drag` area starts a window drag through the system (`performWindowDragWithEvent:`), and a frameless window is resizable from its edges.

## Page zoom

Every window has a zoom, as a browser tab does. `AppWindow.Zoom` is a factor from 0.25 to 5 (1 is 100%); it multiplies the display's scale and the system's text size, so the page lays out in the window's width divided by the zoom, `devicePixelRatio` and the `resolution` media queries follow, and text is drawn at the zoomed size instead of stretched. Pointer positions, the accessibility tree's bounds, input method rectangles and captures follow too. `AppWindow.ZoomChanged` reports a change however it came. `AppWindow.ScaleChanged` does the same for the display scale (the person changed it in Settings, or the window moved to a display with another): it arrives after the page is laid out at the new scale, and `Bounds` has changed with it, since the window keeps its size in logical units.

- **Shortcuts.** Ctrl and `+`, `-`, `0` (Command on macOS; the keypad keys too) step through `AppWindow.ZoomLevels` (25%, 33%, 50%, 67%, 75%, 80%, 90%, 100%, 110%, 125%, 150%, 175%, 200%, 250%, 300%, 400%, 500%) and reset; Ctrl with the mouse wheel steps one level (a touchpad's small steps add up to one). Two fingers on a touch screen zoom continuously by the ratio of their distance when the second landed (not on phones). A pinch on a touchpad does the same by the size the system reports against the start of the gesture (Wayland, X11 and macOS; Windows delivers a precision touchpad's pinch as Ctrl and the wheel, which already zooms), and a pinch the system cancels puts the zoom back. macOS's smart magnify (two-finger double tap) zooms in to twice the zoom and, the next time, back to what it was. They act only when the page did not cancel the key or the wheel step, and `AppWindow.PreviewKey` still sees the key first. `AppOptions.ZoomShortcuts`, `AppWindowOptions.ZoomShortcuts` and `AppWindow.ZoomShortcuts` turn them off for an app with its own zoom.
- **Initial zoom.** `AppOptions.Zoom` for every window, `AppWindowOptions.Zoom` for one. Zoom is not remembered between runs.
- **API.** `Zoom`, `ZoomIn()`, `ZoomOut()`, `ResetZoom()`, `ZoomLevels`. Call on the UI thread; a value outside 0.25 to 5 throws `ArgumentOutOfRangeException`.
- **Wheel and the page.** The engine scrolls for every wheel step, so a zoom step puts the page's own scroll position back; a scroll container under the pointer that is not the viewport can still move by the step. [Engine ask: no default scroll for a wheel step the host takes as zoom.]
- **Harness.** `zoom` reads and sets it; `query` bounds stay in CSS pixels, `window_state` and `windows` report `zoom` beside the display `scale`.

## Find in page

Ctrl and F (Command and F on macOS) open a find bar in the window's top right corner, as a browser's does. The bar is a small page of its own drawn over the window's page, so it is not in the app's DOM, tree or layout, and it follows the system's light or dark scheme. Typing searches as it goes (case-insensitive, runs of white space match one space, field values are searched too) and highlights every match, the active one in orange; Enter and Shift+Enter, Ctrl+G and Ctrl+Shift+G, F3, or the bar's arrows move the active match, wrapping, and scroll it into view; Escape or the close button closes the bar and clears the highlights. The active match is the page's selection, so Copy takes it. Zoom and print keys keep working with the bar open; other keys belong to the bar. Tab and Shift+Tab walk the field and the previous, next and close buttons and wrap; Enter or Space presses the button in focus. An input method's uncommitted text shows in the field underlined and is searched once committed; the keys that drive the composition (Enter that commits, Escape that cancels) are the input method's and neither step to the next match nor close the bar. The bar is in the accessibility tree (see [accessibility.md](accessibility.md)). A page that cancels Ctrl+F keeps it, and `AppWindow.PreviewKey` still sees the key first.

`AppWindow.OpenFind`, `SetFindQuery`, `FindNext`, `CloseFind` and the read-only `IsFindOpen`, `FindQuery`, `FindCount` and `FindActiveIndex` drive it from code; `AppOptions.FindShortcut`, `AppWindowOptions.FindShortcut` and `AppWindow.FindShortcut` turn the key off for an app with its own search. The harness verb `find` opens, steps and closes it. Not done: an input method's preedit is not shown in the bar (the text it commits is typed), the bar is not in the accessibility tree, and there are no match-case or whole-word switches.

## Memory

A page keeps memory only to make its next change fast: the layout before the current one, the painter's working arrays and the hit-test index. After `AppOptions.IdleTrim` (default five seconds; `AppWindowOptions.IdleTrim` per window) without a change the page frees them and the collector compacts and releases the pages, so a large page's resident size drops. The loop is not woken for this on a timer of its own: the page reports the time and the loop sleeps until then like any other wake-up. A minimized or hidden window, and an app that goes to the background on a phone or tablet, trim at once. The first change after a trim lays out and paints the whole page again (about 0.9 s at 20,000 list rows, nothing noticeable on a small page). `IdleTrim = TimeSpan.Zero` turns the trim off, for a page that must answer its first change at once whatever its size.

### What a GPU window costs

A window drawn on the GPU carries the graphics driver, which is not the app's: on a Linux desktop with an NVIDIA card a 640x480 window of a small page is about 265 MB resident, of which roughly 160 MB are the driver's libraries mapped from files (shared with other programs, counted once by the system) and 25-30 MB the driver's mappings for the window's images and upload buffers; the same page on the CPU presenter is about 115 MB and headless 100 MB. The app's own part is the managed heap and the page (a 50,000-row dashboard: about 40 MB of heap and 20 MB of page data on top of that). What the app can steer:

- `AppOptions.GpuSwapchainImages` is 2 by default: an app draws on change, so a second image is enough and each image costs about 13 bytes per window pixel. Set 3 when a measurement shows the window waiting for an image during continuous animation.
- The trim that follows `IdleTrim` also hands the GPU's idle upload and readback blocks back to the driver, and so does a window capture (`CaptureWindow`, the harness's `capture`), which would otherwise leave a window-sized readback block mapped until the app drew a lot more. The next frame allocates what it needs again.
- Measure with `tools/DashFootprint/measure.sh` (the harness's `memory` verb gives the same split).

## Browser

In the browser the browser owns zoom and printing: `BrowserHost.DevicePixelRatio` reports the display scale times the zoom the person set (there is no setter), and `BrowserHost.Print()` is `window.print()`. See [printing.md](printing.md).

In a custom element (`OneApp.Browser`) there is no window to move; the page and its host own the layout. `ElementHost.IsFullscreen` and `ElementHost.SetFullscreenAsync` map to the Fullscreen API (the browser allows entering only from a user gesture and rejects with a `JSException` otherwise). The rest of this page has no counterpart there.

## Harness

`window_state` reads and sets state, rectangle, visibility and centering; `displays` lists the screens; `windows` also reports `x` and `y`. See [harness.md](harness.md). Real input reaches `app-region` through the same pointer path as a person's, so `click` on a title bar counts as a press.

## Dock click (macOS)

A click on the app's Dock icon while it runs raises `AppHost.Reopened(hadVisibleWindow)`. When no window was on screen, the host first shows the window that was hidden last (`AppWindow.Hide` leaves it open), as Mac apps do; AppKit itself brings back minimized windows. A menu-bar app sets `AppOptions.ShowWindowOnReopen = false` and decides in the handler. Other systems never raise it.

## When a system dialog cannot open

Calls the app makes (`Shell.OpenFilesAsync`, `PrintAsync`, the tray, notifications) throw the typed error: on Linux a `PortalUnavailableException` whose message names the portal and what provides it, and which also covers a portal that is on the bus but whose backend does not answer within a few seconds. A page's own `<input type=file>` and `<input type=color>` cannot carry an exception: the page sees the dialog cancelled, and `AppHost.ServiceUnavailable` raises with the same exception so the app can tell the person ("Install xdg-desktop-portal-kde to choose files"). `AppWindow.PrintAsync` passes its window, so the print portal and the Windows dialog belong to it.
