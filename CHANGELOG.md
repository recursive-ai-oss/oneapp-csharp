# Changelog

All notable changes to this project are documented in this file. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Added
- Touch text selection: a long press on a word in a text field, `contenteditable` element or selectable page text selects it, shows two draggable handles and the edit menu (Cut, Copy, Paste, Select All, Share) as Android's floating menu or iOS's edit menu, or a popup the app draws on other touch screens; an empty field offers Paste, and so does a tap on the caret of a focused field. See `docs/components.md`. Needs OnePlatform 1.6.
- A right click, the Menu key and Shift+F10 open an edit menu after the page's cancelable `contextmenu` event: Undo, Redo, Cut, Copy, Paste, Delete and Select All in a field or `contenteditable` element, Copy and Select All over selected text. It is the system's popup on Windows and macOS and a popup the app draws on Linux. `AppOptions.DefaultContextMenu` turns it off.
- Shift+Insert pastes and Ctrl+Insert copies on Windows and Linux.
- Harness verbs `long_press` and `edit_menu` (see `docs/harness.md`).
- Pictures load by address, as in a browser. `<img src>`, `srcset`/`sizes`, `<picture>` and CSS `url()` (backgrounds, `list-style-image`, `border-image`, `mask`) resolve relative addresses against the window's base address (`AppOptions.BaseUrl`, by default the app's content root: the program's folder, or the working folder on Android) and a `<base href>`, and against the style sheet for `url()` in a linked sheet. `file:` pictures are read from disk and `http:`/`https:` pictures are fetched in the background, so the page lays out first and again when one arrives; failures show the broken image with its `alt` text. `img` gets `load` and `error` events (`on:load`, `on:error` in components). Before this a native window drew only `data:` URLs and pictures the app registered. Project files marked `<OneAppAsset Include="img/**" />` are copied beside the program on build and publish and carried by AppImage, deb, MSIX, DMG, `.apk`, `.aab` and iOS packages. Not yet: animation of GIF and WebP, AVIF, reloading a changed file. See `docs/images.md`; `docs/embedding.md` now presents `IImageSource` as the extension point for custom sources.
- Pages use the fonts installed on the system. A family named in `font-family` that the app and OneRender's packaged fonts don't have is found among them, including faces in `.ttc`/`.otc` collections (`font-family: 'Noto Sans CJK JP'`). A character no listed family has falls back to an installed font that has it, chosen by script and, for Han, by the text's `lang` (`ja`, `ko`, `zh-Hans`, `zh-Hant`, `zh-HK`): CJK, Arabic, Hebrew, the Indic scripts, Thai, Lao, Khmer, Myanmar, Georgian, Armenian, Ethiopic, symbols and the system emoji font. `system-ui`, `ui-sans-serif`, `ui-serif`, `ui-monospace`, `emoji`, `math` and `fangsong` map to the platform's own fonts where installed; `sans-serif`, `serif` and `monospace` stay the packaged fonts, and a system without the fonts draws as before. Fonts are indexed from the operating system's font folders at start (names and coverage only) and a font is read when text first uses it. `AppOptions.SystemFonts` (default true) and the `ONEAPP_SYSTEM_FONTS=off` environment variable turn it off, for output that is the same on every machine; `AppOptions.SystemFontFolders` replaces the searched folders. Harness verb `fonts` reports which font draws each run of an element's text. See `docs/fonts.md`.
- Page text in a native window is selectable with the mouse and copyable: drag to select across elements and lines (forward or backward), double-click a word, triple-click a paragraph, Shift+click to extend, click elsewhere to clear. The selection is painted over the text, and Ctrl+C (Cmd+C on macOS) copies it through the platform clipboard after a cancelable `copy` event; Ctrl+A (Cmd+A) selects the page. CSS `user-select` (`none`, `text`, `all`, `auto`) controls which text takes part, and `cursor: auto` is the arrow over `user-select: none` text instead of the text beam. Text fields and `contenteditable` keep their own selection. `AppWindow.SelectedText` returns the selected text; the harness has `drag`, `selection` and `clipboard` verbs. Not yet: scrolling while dragging past the window edge, touch selection, `::selection` colors. See `docs/components.md`.
- Links work in a native window. A click or Enter on `<a href>` (unless the click was cancelled) opens `http`, `https`, `mailto` and `tel` addresses in the system's handler and scrolls `#fragment` links into view (the element with that id or `<a name>`, at the top of every scroll container above it; `#` and `#top` scroll to the top; a focusable target takes focus). `AppWindow.LinkActivated` and `AppHost.LinkActivated` hand every followed link to the app first, as `LinkActivation` with its kind, resolved address and a `Handled` flag; `AppOptions.OpenLinks` and `AppOptions.UrlOpener` control the default, `AppHost.LinkOpenFailed` reports a failed open. New `AppHost.OpenUrl` and `AppWindow.OpenUrl`. Harness verb `opened_urls` lists what a headless app was asked to open. Before this links did nothing.
- App-wide keys. A key with nothing focused now reaches `on:keydown`/`on:keyup` handlers on the component tree's root elements (it went to the body, which no template can listen on), and `AppWindow.PreviewKey` (before the page, can take the key) and `AppWindow.KeyUnhandled` (every key the page left alone) see all keys in C#.
- `accesskey` works: Alt+key (Control+Option+key on macOS) focuses the element and clicks it when it has an activation behavior. See `docs/links.md` and `samples/Links`.
- Ctrl+C, Ctrl+X and Ctrl+V in text fields now reach the platform clipboard (they did nothing before).
- Pointer events carry the held modifier keys (`shiftKey` and the like).
- `computed_style` reports `user-select`.
- Kit: label, avatar, button, the select trigger and items, menu items and toasts are `user-select: none`, as in the design the kit follows.

- Pages follow the operating system's appearance: `prefers-color-scheme` and `prefers-reduced-motion` match the system's setting (and the page's `color-scheme`, default colours, form controls and scrollbars follow the scheme), and a change of either restyles open windows with no restart. The system's text size (Android font size, iOS Dynamic Type, Windows text size, GNOME and KDE text scaling) zooms pages. New API: `AppHost.SystemAppearance`, `AppHost.AppearanceChanged`, `ColorSchemePreference`, `AppHost.ColorScheme`, `AppWindow.ColorScheme`, `AppWindow.Appearance`, `AppWindow.TextZoom`, `AppWindow.FollowTextScale`, `AppOptions.ColorScheme`/`FollowTextScale`, `AppWindowOptions.ColorScheme`/`FollowTextScale`; harness verb `appearance` to read and override it for tests. Not yet answered by pages: `prefers-reduced-transparency`, `prefers-contrast`, `forced-colors`, `pointer`, `hover`. See `docs/appearance.md`. Needs OnePlatform 1.6.

### Fixed
- Colour emoji of every font format draw in a native window: `COLR` v0 and v1 (Segoe UI Emoji), `sbix` (Apple Color Emoji) and OpenType `SVG ` glyphs now draw in colour on the GPU and the CPU rasterizer alike; they showed as black outlines. Pictures are made once per face, glyph and pixel size at the size drawn and kept in a bounded cache (2048 pictures, 24 MiB).
- Emoji sequences and variation selectors are one glyph with no gap: keycaps, flags, skin tones, ZWJ families, and U+FE0F adds no width (OneRender 1.8.0).
- The system's colour emoji font (Noto Color Emoji, Segoe UI Emoji, Apple Color Emoji) now draws emoji by default, ahead of the packaged symbol faces; the `RecursiveAI.OneRender.Fonts.Emoji` package is the fallback for a system without one. Installed font collections over 64 MiB (Apple Color Emoji) load: installed fonts are read under the engine's installed-font limits; fonts in `AppOptions.Fonts` stay limited to 64 MiB a file. See `docs/fonts.md`.
- A right click on selected page text while a text field elsewhere had focus opened the field's edit menu. The menu now follows what is under the pointer: the field loses focus, as it does for a click, and Copy and Select All act on the page text.
- On a phone, picking Copy from the floating selection menu left a second, empty menu on screen: the app told the system's menu about an unchanged selection again before the pick had reached it. The menu is now told only what changed.
- Typing or deleting ends a touch selection's handles and menu, as it does on a phone.
- Dragging the start handle of a selection in a text field left the selection empty or one character wide. Both handles now set the selection by offset, and a field whose caret was moved to find the handles is redrawn as it ended up (its highlight and caret were left stale).
- Colour emoji are drawn in a native window's GPU path (they were invisible there while the CPU rasterizer and PDF export drew them): glyphs of colour bitmap fonts such as Noto Color Emoji draw in text, buttons, inputs and text areas at every display scale, ignore the text color and follow `opacity`.
- A file in `AppOptions.Fonts` that the font reader rejects (for example a colour bitmap font with no outline table, as system emoji fonts are) no longer stops `AppHost.Create` with an unhandled exception: it is skipped with a message on standard error and listed in the new `AppHost.SkippedFonts`. See `docs/fonts.md`.

### Changed
- Needs `RecursiveAI.OnePlatform` 1.6.0 (context menus, the floating text menu, the long-press delay). Needs `RecursiveAI.OneRender` 1.8.0 (and its `.Fonts`, `.Image` and `.Pdf` packages; installed fonts in collections, language-aware system fallback and alias targets among installed fonts), which also computes `user-select`, and `RecursiveAI.OneUI` 1.5.0, whose markup compiler accepts it in component CSS.
- Needs `RecursiveAI.OneRender` 1.8.0 and `RecursiveAI.OneFont` 1.9.0 (and its `.Fonts`, `.Image` and `.Pdf` packages; installed fonts in collections, language-aware system fallback and alias targets among installed fonts), which also computes `user-select`, and `RecursiveAI.OneUI` 1.5.0, whose markup compiler accepts it in component CSS.

## [1.6.1] - 2026-12-09

### Fixed
- `WrapTabNavigation = false` now also holds going backward: Shift+Tab on the first focusable element clears focus, as Tab on the last one does, instead of wrapping to the last element. With the default (true) nothing changes.

## [1.6.0] - 2026-12-09

### Added
- Export a window or one element to PDF as it is now: `AppWindow.ExportPdf` (to a `Stream` or a file), `ExportPdfBytes`, and the same for an `ElementRef`, plus `AppHost.ExportPdf` for the first window. The file is a tagged PDF of the live document with what people typed into fields and text areas, ticked, chose and edited in `contenteditable`, the component styles and the theme in effect, fonts and images; the whole page cut into pages, with scrolling boxes written at their full height. `PdfExportOptions` sets the page size and margins (Letter where the culture's region uses it, A4 elsewhere), tagging, title, language and whether print rules apply; `PdfExportResult` returns the page count and diagnostics. The harness has an `export_pdf` verb and the CLI `oneapp export-pdf`. Uses `RecursiveAI.OneRender.Pdf` 1.7.0, so OneApp now depends on it and on `RecursiveAI.OnePdf`. Fillable form fields and the browser path are not covered. See `docs/pdf.md`.

## [1.5.0] - 2026-12-07

### Added
- CSS `cursor` sets the native mouse cursor over a window that shows a markup component or an HTML page, on Windows, macOS and Linux (X11 and Wayland). The window shows the used cursor of the element under the pointer: on every pointer move, and again when a layout, scroll, style or `:hover` change puts something else under a pointer that did not move. `<input>` (text types), `<textarea>`, the text of a `contenteditable` element and plain text show the text beam with no CSS (an empty `contenteditable` box shows the arrow past its glyphs), buttons and other controls the arrow, `cursor: none` hides the cursor while the pointer is over the element, and a `url()` cursor shows its fallback keyword (image cursors are not drawn yet). `CursorMapping` maps the engine's and OneUI's keywords to OnePlatform's `SystemCursor`: it is the seam for a host that draws a OneUI builder tree, since OneApp's own windows show markup pages only. The harness reports `effect.cursor` and `effect.cursorHidden` on every pointer verb and has a `cursor` verb. See `docs/components.md`. Needs OnePlatform 1.5 and OneUI 1.4 (`Window.SetCursor` does nothing on headless, Android and iOS windows).

## [1.4.0] - 2026-12-07

### Added
- A headless app's `Shell` is a stand-in the harness drives instead of failing, or exiting without a word, for want of a session bus: the tray menu is listed and chosen through `menu_bar`, notifications are recorded and listed, clicked and closed through the new `notifications` verb (callbacks and `AppShell.NotificationActivated` run), file and folder dialogs wait as pending dialogs that `native_dialog` answers with paths or cancels, and `press_hotkey` presses bound hotkeys. `AppShell.IsSimulated` says which shell an app has, and `AppOptions.DesktopServices` (`Auto`, `Real`, `Simulated`) overrides the choice. A screenshot in a headless app throws `ShellUnavailableException` that names the `capture` verb. A single-instance app (`AppHost.CreateOrActivate`) running headless on Linux is the only instance and needs no bus. See `docs/shell.md`.

### Changed
- Text can sit up to a pixel lower or higher than in OneApp 1.2 (a dialog's "Cancel" label, a header glyph): the engine now rounds a font's ascent and descent to device pixels and puts each baseline on a whole pixel row, as Chrome does. A box at a fractional position (a dialog centred in an even-height window sits at y 200.5) used to get a baseline between rows and blurred glyphs; it now gets the same row Chrome picks. Nothing in OneApp changed; the difference arrives with OneRender 1.7.
- `AppShell` surfaces OnePlatform's `PortalUnavailableException` (a `ShellUnavailableException` whose message says what to install) when a desktop has no file chooser, notification server, tray host, screenshot or shortcuts portal, and a `ShellUnavailableException` (inner: the D-Bus error) when there is no session bus at all, from the shell calls and from `AppHost.CreateOrActivate` (this was a bare `DBusException`). Code that caught `DBusServiceUnavailableException` around these calls should catch `ShellUnavailableException`. Needs OnePlatform 1.4.

### Fixed
- The template (`dotnet new oneapp`) did not build for iOS (`CS0400: The type or namespace name 'Program' could not be found in the global namespace`): the iOS entry the platform package generates calls `global::Program.Main`, and the template's `Program` is in a namespace. One new property, `OneAppMain` (`MyApp.Program.Main` in the template), names the entry for Android and iOS; `OneAppAndroidMain` keeps working for Android and wins there when set. Existing iOS apps that set `OnePlatformMain` are unchanged unless they also set `OneAppMain`.
- `oneapp run --detach` on Windows failed with "The app exited with code 1 before it listened" and left no output file, and when it did start, a caller reading its output through a pipe (`app=$(oneapp run . --detach | jq -er .info)`, as in a Git Bash test script) waited until the app quit. The command line given to `cmd.exe` was quoted in a way `cmd.exe` does not read, and the started process inherited the caller's output handle. It now starts through the shell with one raw command line and the harness variables set in it, so the app runs detached and the launch result prints at once.
- `oneapp package --format apk` and `--format aab` (and `oneapp run --android`) failed in the linker with undefined `atan2f@GLIBC_2.17`, `fmod@GLIBC_2.17` and `fmodf@GLIBC_2.17` since 1.3.1: the glibc compatibility stubs were also linked into Android (linux-bionic) builds, whose C library has no such versioned symbols. They are now linked into glibc Linux builds only, so Android and musl builds are as before 1.3.1.
- Tab on the last focusable element of a window cleared focus instead of moving it to the first (and Shift+Tab on the first did not go to the last), because the engine's page option for it is off unless the host sets it. App windows now wrap, as a native window does; `AppOptions.WrapTabNavigation` / `AppWindowOptions.WrapTabNavigation` (default true) turns it off for an app that takes focus out to controls of its own.
- `oneapp package --format deb --no-aot`: a library the .NET runtime opens only when it is installed (`liblttng-ust.so.*`, asked for by the tracing provider) is never listed in `Depends` and never stops the build with `unknown_library`, whichever file in the published folder asks for it. (The provider itself has been left out since 1.2.0.) `docs/packaging.md` names the rule.

## [1.3.1] - 2026-12-06

### Fixed
- A kit `Avatar` whose picture cannot be loaded (missing file, address nobody serves, undecodable data) showed a broken-image icon over its initials in windows. The host never told components that an `img` failed, so the avatar never gave up the picture. A window now fires `error` at an `img` whose address its image sources cannot supply, once per address, after the commit that set it, as the HTML specification describes for a failed load; the avatar then removes the image and the initials show.
- A NativeAOT app published on a current Linux distribution no longer needs that distribution's glibc. Recent glibc releases gave `atan2f`, `asinf`, `acosf`, `fmod`, `log10f` and a few more libm functions a new default symbol version, so a program that called them (the engine's gradients, rotations and canvas arcs, or your own `MathF` calls) was linked to glibc 2.43 or 2.38 and its `.deb` said `Depends: libc6 (>= 2.43)`. The package now binds those functions to the versions every glibc has exported (`OneAppGlibcCompat`, on by default; two small assembly files assembled by the C compiler NativeAOT already uses for linking, x64 and arm64). The floor is now glibc 2.34 (Ubuntu 22.04, Debian 12, RHEL 9), which is what any build on a 2.34-or-newer machine needs for threads and `dlopen`. `oneapp package` warns when a program still needs more than that.

## [1.3.0] - 2026-12-06

### Added
- [docs/app-structure.md](docs/app-structure.md): how to structure an app: logic in plain classes passed to components as `[Param]`s with callbacks back, following a shared service, testing without a window, and dependency injection (works for the root component; child components in markup are created with `new`, so they take services as parameters).
- `AppShell.NotificationActivated` (id, action): raised when a notification or one of its buttons is clicked (`default`, `button0`, `button1`…), on every system, after the callbacks on `AppNotification`.
- `OneApp.Browser.ElementHost.Element` and `ElementHost.RenderRoot`: the custom element and the node its component renders into (the shadow root, or the element when `ShadowDom` is false), for a library that runs its own code against the page's DOM. Valid from the moment the host exists, inside `ElementProxies` and `create`, until the element is unmounted; a reconnected element has a new `ElementHost`. The lifecycle a consumer relies on is written down in [docs/browser.md](docs/browser.md). The bridge script gains two functions the new .NET side calls; the packaged script and package are used together, as before.
- `<canvas>` bitmaps (and host-supplied images) paint in windows. `AppOptions.ImageSource` / `AppWindowOptions.ImageSource` take an OneRender `IImageSource` (the window's wins) that is asked after the page's own images for `img`, `url()` and `canvas`; its pixels come from the same object when it also implements `IImageResolver`. `AppWindow.InvalidateImage(ImageHandle)` redraws a canvas whose pixels changed without laying the page out again. See [docs/embedding.md](docs/embedding.md).
- Linked style sheets paint in a window (`<link rel="stylesheet">` and `@import` were never fetched; the same CSS in a `<style>` painted). `AppOptions.StylesheetBytes` / `AppWindowOptions.StylesheetBytes` (a `Func<string, byte[]?>` from an absolute address to the sheet; the window's wins) and `AppOptions.BaseUrl` / `AppWindowOptions.BaseUrl` (what relative references resolve against). With neither set, a sheet beside the program is read from disk, only inside the base folder; see [docs/embedding.md](docs/embedding.md).
- `AppWindow.GpuDevice`: the window's GPU device (null on the CPU presenter), so a test can call `GpuDevice.SimulateLoss()`; and the harness verb `gpu_simulate_loss`, which does it and reports the presenter before and after (the window falls back to the CPU presenter with reason `GpuFailed` and keeps drawing).
- The harness `menu_bar` verb lists the tray item on Windows (`tray`: `visible`, `frame`, `items`) and chooses its entries with `tray > ...` paths, as it does on macOS.

### Changed
- The `dotnet new oneapp` sample follows [docs/app-structure.md](docs/app-structure.md): a plain `Greeter` class holds the greeting and button text, `Program.cs` creates it and passes it to `MainPage` as a `[Param]`.
- Depends on RecursiveAI.OnePlatform 1.3.0, RecursiveAI.OneUI 1.3.0, RecursiveAI.OneRender 1.7.0 (with its Fonts and Image packages), RecursiveAI.OneHtml 1.9.1, RecursiveAI.OneFont 1.8.0 and RecursiveAI.OneImage 1.11.6.
- Disposing a host (or replacing page resources) after the GPU device was lost no longer throws from the wait for the GPU to finish.

### Fixed
- With OneRender 1.7, a finger press on a phone or tablet after the page had been scrolled by a finger could scroll it again before the press landed, so the button under the finger moved away and the tap missed (a dialog's Cancel stayed open). OneRender now pans a touch contact itself once it moves past the touch slop, measured from the contact's last press, and the pointer move OneApp reported just before each press was taken as such a move. A press is now reported as the press alone.
- Windows: a button pressed on a packaged app's toast reaches the app. Windows starts the app with the toast's arguments, and the host reads them: a running single-instance copy gets them through the second launch's hand-over, a closed app gets them from its own launch arguments once its host is up, and either way `AppShell` runs the button's callback and raises `NotificationActivated` once, even when Windows also reports the click to the running process. `AppShell.NotificationButtons` is true on Windows for a packaged app (`WindowsDesktop.HasPackageIdentity`) and false for an unpackaged one.
- The harness `click`, `double_click`, `tap` and `hover` reply names the element under the point when the target is given as `x`,`y` (`element` with its text and bounds), as it does for a selector.
- Resizing a window right after the shared GPU device was lost (for instance a second window, after `gpu_simulate_loss`) threw `GpuDeviceLostException` to the caller. The window now drops its swapchain, falls back to the CPU presenter on its next draw (reason `GpuFailed`) and the resize succeeds.
- Assistive technology actions (press, text, selection, step) keep working after an earlier action edited the page: the accessibility tree keeps an editable-document handle per element, because a page node belongs to one snapshot and the page takes a new snapshot with each edit. The Hello sample and a test helper looked nodes up once and held them across edits; they look them up each time now.
- With OneRender 1.7, an `img` that has an `alt` attribute showed its alt text instead of its picture: the page never told the engine the natural size of the images it holds, so the engine took every one as missing. Pictures now draw, in windows and in captures (the kit `Avatar` picture was affected). A picture that cannot be shown is the alt text in a box; the kit `Avatar` keeps that text out of sight so its initials show alone.

## [1.2.2] - 2026-12-06

### Changed
- Depends on RecursiveAI.OneRender 1.6.6.

### Fixed
- A focused text field (`<input>`, `<textarea>`, the kit's `Input`) now shows its caret, blinking on the host clock, and a selection shows its highlight. Neither was painted in a window: the page's display list was updated without them.

## [1.2.1] - 2026-12-06

### Changed
- Depends on RecursiveAI.OneUI 1.2.1.
- With the generic families resolved, text with no `font-family` anywhere above it now uses the initial value, serif (Liberation Serif), as browsers do; in 1.2.0 it fell to Liberation Sans. Pages inside the kit's `Theme` (as the `dotnet new oneapp` template is) are unaffected, since `Theme` sets the sans family. An app that sets no font and wants sans can set `font-family: sans-serif` on its root element.

### Fixed
- `font-family: monospace`, `sans-serif`, `serif` and the other generic families, and common names such as Arial, Helvetica, Times New Roman and Courier New, resolved to the first packaged face (Liberation Sans) in every window, so text in them was measured and drawn with the wrong face. They now resolve to the packaged Liberation faces, as in OneRender's own default catalog. A family the app registers still wins over an alias of the same name.
- A second launch of a single-instance app on Windows and macOS raises `AppHost.Activated` in the running copy with the launch's arguments, as on Linux (`LaunchedAgain` was always raised). With `ActivateOnSecondLaunch` false the window is left alone and `Activated` still follows.
- `AppShell` calls on Windows and macOS (global hotkeys, tray, dialogs, notifications) start on the UI thread when called from another thread. A hotkey bound from a background thread never fired on Windows: its hidden window lived on a thread that does not pump messages.
- `oneapp` looks for `dotnet` in `DOTNET_ROOT_<ARCH>` (such as `DOTNET_ROOT_X64`) as well as `DOTNET_ROOT`, and the Android and iOS publish steps use the same lookup instead of assuming `dotnet` is on `PATH`. When none is found the error names the places searched and how to fix it.
- `layout_check` no longer reports an `overlap` between inline siblings that wrap onto separate lines: it compares the line fragments of each element, not their bounding boxes (CSS 2.1 section 9.4.2).

## [1.2.0] - 2026-12-05

### Added
- Seams for a library that puts its own document layer (a script runtime, a web-component layer) on a window's page; see [docs/embedding.md](docs/embedding.md).
  - `AppWindow.BeforeFrame`: raised on the UI thread once per frame the window draws, before the page is painted; an idle window raises nothing.
  - `AppHost.Invalidate()` now picks up edits to every window's document and draws them (it handled the first window only); `AppWindow.Invalidate()` does it for one window.
  - `AppOptions.ElementInterop` and `AppWindowOptions.ElementInterop` take an `IElementInterop`: property sets and listener changes of custom elements (hyphenated tags) in a component's template go to it, and it raises events back into the components' handlers through `IElementEvents`.

- Custom elements end to end on both hosts (OneUI 1.2 change-set protocol 4):
  - `IElementInterop.SetProperty` takes the typed value (`object?`: null, string, bool or double) instead of text; `IElementInterop.GetProxy(MutableNode, string)` (default: throws) makes the typed proxy of a custom element from the element OneApp created; the native host is the window's `UiContext.ElementProxies` from before the first build, so typed script elements (`ref`, `on:` events) work natively.
  - The browser bridge applies protocol 4 (`el[name]` gets null, a string, a boolean or a number; versions 1 to 3 still apply), `ElementOptions<T>.ElementProxies` offers the proxies for a browser element, `ElementHost.Id` is public and `ElementHost.NodeOf(node)` / `nodeOf(host, node)` return the real DOM node of a node id.
  - `BrowserApp.Define(registry, tag, create, configure)` and `BrowserApp.DefineAll(registry)` define components through OneUI's `ComponentRegistry`, whose tag rules the browser registry now uses too.

- `AppOptions.SizeInLogicalUnits` (default true) and `AppWindowOptions.SizeInLogicalUnits` (null follows the app) opt a window out of logical sizes.
- `new AppOptions(other) { ... }` and `new AppWindowOptions(other) { ... }` copy a set of options so a library that configures an app can change it (set `ElementInterop` and `Setup` together) and leave the caller's object alone.

### Changed
- **Behaviour change from 1.1: window sizes are logical units**, like CSS pixels, on every system. `AppOptions.Width/Height/MinWidth/MinHeight` and `AppWindowOptions.Width/Height/Min*/Max*` are multiplied by the display's scale (a 960 x 640 window is 1920 x 1280 pixels on a scale-2 display and its page viewport is 960 x 640 CSS px). Windows, macOS and X11 apps on a display scale above 1 get larger windows than in 1.1, which read these as physical pixels there; Wayland, which already read them as logical, is unchanged, and so is any window at scale 1. To keep 1.1 sizes, set `new AppOptions(html) { SizeInLogicalUnits = false }` (per window: `AppWindowOptions.SizeInLogicalUnits`). `Window.Width`, `Window.Height`, `Window.RequestSize` and the harness `resize` verb stay in physical window pixels; menu popups take pixels of the parent's scale.
- Built on OnePlatform 1.2.0, OneUI 1.2.0, OneRender 1.6.5 (with its Fonts and Image packages), OneFont 1.6.0, OneGpu 1.1.0 and OneImage 1.11.3.
- **Breaking (unreleased seam):** `IElementInterop.SetProperty(MutableNode, string, string?)` is now `SetProperty(MutableNode, string, object?)`.
- A page made from an HTML string is built over a `MutableDocument`, as a component page is: `InteractivePage.MutableDocument` is no longer null for it, and an edit made through it shows in the window after `Invalidate()`. `AppWindow.Page` is documented as the way to reach a window's document.

### Fixed
- `KeyboardEvent.code` was always empty in a native window. It is now the UI Events code of the physical key ("KeyA", "Digit1", "ArrowRight", "ShiftLeft", "NumpadEnter", ...), on key down and key up, for real and harness-injected keys. Numpad keys also carry the right `key` ("5", "+", ".") instead of the key's name.
- The harness's `click` on a menu item or dialog button of an HTML window that closes the window no longer fails with `no_window` while it describes the element.
- The harness's reply to a call that quits the app (a click on a Quit button, closing the last window) is delivered before the listener closes; a client used to see the connection drop instead of the result. The wait is bounded (2 s). The `quit` verb is unchanged.
- Kit `AlertDialog` (and a `Dialog` with `CloseOnOutsideClick` off): a click on the backdrop no longer leaves the dialog without keyboard focus, so Escape still closes it; focus returns to the control that had it.
- Kit `Tabs`: the arrow keys, Home and End move keyboard focus to the newly selected tab along with the selection (automatic activation, as the WAI-ARIA tabs pattern asks).
- AT-SPI: `role="group"` and `role="radiogroup"` are exposed as `panel` and `role="scrollbar"` as `scroll bar` (with the Value interface), as Core-AAM 1.2 maps them.

### Documentation
- `dotnet new oneapp -o DIR` without `--name` names the project after the folder, as `dotnet new` does; the options table says so.
- The CPU presenter works on Wayland (through `wl_shm`) as well as on Windows, Android and iOS; `shell.md` and the `PresenterUnavailableException` message list them.

## [1.1.1] - 2026-12-04

### Fixed
- Hot reload of a stylesheet works on an app made from the `dotnet new oneapp` template (and on any app built with OneUI 1.1): the reload now finds the scoped stylesheets the markup compiler emits as a `__Css()` method, so saving a `.css` file restyles the running window instead of finishing with "no stylesheet of a component on screen changed". A reload that changed nothing on screen no longer reports `applied`: the `reload` verb returns `unchanged` with the reason.
- The template app keeps its content clear of a phone's status bar, cut-out and gesture bar: `MainPage.css` adds the root `--safe-area-inset-*` properties to the page padding (unchanged on a desktop).
- The template app's icon is 512 px, so `oneapp package --format apk` no longer warns that it is smaller than 432 px.
- The `oneapp` tool package rolls forward to newer .NET major versions (`RollForward` is `Major` in its runtime configuration; the framework version stays `10.0.0`), so it starts on a machine that has only .NET 11.

## [1.1.0] - 2026-12-04

### Added
- Programmatic scrolling (change-set protocol 3) on both backends: `ElementRef.ScrollIntoView/ScrollTo/ScrollBy` and `ScrollTop`/`ScrollLeft` apply against OneRender's layout in order with the rest of the commit (native; every behavior jumps, and start/center/end use the client box, which leaves out a classic scrollbar's gutter) and as `scrollIntoView`/`scrollTo`/`scrollBy` in the browser bridge, which now accepts protocol versions 1 to 3.
- Relay's command palette keeps the highlighted command in view while arrowing past the visible rows; it lists a deploy command per service.
- Accessibility on iOS (UIAccessibility) and Android (an accessibility node provider): the app's windows are offered to the system's own service through OnePlatform's bridges, with nothing built until a service connects. VoiceOver, XCUITest, TalkBack and `uiautomator` see Relay's tabs, buttons and fields by label and role; taps, typing and set-text reach the page.
- The `ios-drive` test runner finds elements by accessibility label (`tapl`, `expect`), types with `typeText`, starts an app from its home-screen icon (`springboard`) and attaches screenshots (`shot`).
- Kit `Calendar` and `DatePicker`: a month grid for one date or a range (one to three months side by side, today, selected, outside-month and unavailable days, minimum, maximum and a rule for more), and a button that opens it in a `Popover`. The state is a `CalendarModel` of `DateOnly` values; month and day names, the first day of the week and the date formats come from its culture (an app that runs in invariant globalization gets English names in United States order). The grid follows the WAI-ARIA date picker pattern: `grid`, `columnheader`, `gridcell` with `aria-selected`, one day in the Tab order, arrow keys, Home and End, Page Up and Page Down (Shift for a year), Enter and Space; the picker's panel is a dialog that opens on the chosen day, closes on Escape and returns focus to the button. `Popover` gets `Flush` (no padding of its own). The Relay sample's Deployments screen filters with a "Started since" date picker.
- `AppOptions.SystemBarStyle` (and `AppWindowOptions.SystemBarStyle`): on a phone the status bar's icons follow the page. `Auto` picks dark icons over a light colour at the top edge and light icons over a dark one, again after every change to the page (a theme switch included); `LightContent` or `DarkContent` fixes it.
- `oneapp package --format aab`: an Android App Bundle (base module, manifest, resources, dex, native libraries for each ABI, JAR signature in managed code) signed with the release key store.
- `AppOptions.TouchScrollbars` and `AppWindowOptions.TouchScrollbars`: touch hosts default to no scrollbars.
- Hot reload applies a saved `.html` template in place when the running build can read it (OneUI's `TemplateReload`): no build, no restart, and the components keep their state, focus, typed text and scroll position. A template that needs something new restarts the app as before and now carries the components' text, number and boolean state (`TrySetState`) with the typed text; a template with parse errors is reported at once with the compiler's diagnostic ids and positions.
- `layout`'s `source` is exact, from the position the markup compiler records per element, and carries the column.
- Hot reload in Debug builds (`docs/hot-reload.md`): saving a component's `.css` replaces its stylesheet in the running app with no restart and no loss of state; saving an `.html`, `.cs` or project file builds and restarts the app from the new build, putting back typed text and focus; a build with errors leaves the app as it is and reports the `OUI…` and compiler diagnostics on stderr and through the new `reload` harness verb (`wait` for the next reload; `applied`, `restarted` or `failed`). `oneapp run` follows the restarted process. The `OneAppHotReload` property (true in Debug, false otherwise) removes it from Release builds; `ONEAPP_RELOAD=0` turns it off for a run. In a browser app `dotnet watch` now also watches templates and style files.
- Harness verbs for finding a layout bug from outside the app: `layout` (border, padding and content boxes, the border, padding and margin widths, scroll size against client size, and the component and template line an element came from), `computed_style`, and `layout_check` (content that spills out of or is cut off by its box, overlapping siblings, boxes outside the window).
- `oneapp package --format web`: a static folder for any host, built from a `browser-wasm` project (docs/packaging.md has the MIME and caching notes).
- `oneapp install App.AppImage` and `oneapp uninstall` on Linux: the file goes to `~/Applications`, the menu entry and icon are written so the menu shows the app's icon, and a newer image installs over an older one.
- The deb carries a changelog and a machine-readable copyright file, and passes lintian (`--pedantic`) but for the zlib the runtime links statically and the missing manual page.
- Notarizing a macOS app now staples the app itself, then builds the disk image from it and notarizes that, so the app opens offline after it is dragged out of the image.
- `samples/Installable`, an app that shows its version and a launch count in the user's data folder, for checking upgrade and removal.
- docs/packaging.md opens with one table: make, install, update, uninstall and signing for every target.
- Android: `AppHost` runs in a native activity (NativeAOT `linux-bionic`), `oneapp package --format apk`, `oneapp install|uninstall|run --android`, a debug signing key made per user and release signing from a PKCS#12 key store, the harness reached over `adb forward`.
- Touch: the page gets pointer events of type `touch`, touch scrolling with fling, click synthesis, the back gesture (`AppWindow.BackHandler`, then an open dialog, then leaving the app) and a focused field kept in view when the soft keyboard resizes the window.
- Android runs in the platform's activity class (`dev.oneplatform.OnePlatformActivity`): the keyboard's layout and action key follow `inputmode`, `type` and `enterkeyhint`; the page lays out above the keyboard; the safe area reaches the page as `--safe-area-inset-*`; desktop shell services fail with `ShellUnavailableException` on a phone.
- Harness verbs `tap` and `swipe`; `oneapp tap` and `oneapp swipe`.
- `samples/Mobile`; the `dotnet new oneapp` template's `Program` is a class with `Main` so the Android activity can call it.
- iOS and iPadOS: an app built for `ios-arm64` or `iossimulator-arm64` is a NativeAOT executable that UIKit runs, using OnePlatform's program entry (`docs/mobile.md`); `RecursiveAI.OneApp` now lets OnePlatform's build file flow to the app. `oneapp package --format ipa|simulator-app`, `oneapp install --ios` and `oneapp run --ios` build, sign (development profile and identity found for you, or named once in the signing configuration), install on a Simulator or a connected device and start the app with its development listener.
- A development build on iOS listens on a loopback port and writes where, with its token, to `Documents/oneapp-harness.json`.

### Changed
- Kit `Table` is back on `border-collapse: collapse` with the row rules on the rows: OneRender 1.6.1 fixed the lost pill and button borders the separate-borders layout worked around, and the table matches shadcn/ui's and Chrome's again.
- Hot reload builds skip the restore and the code analyzers (the markup compiler still checks every template and style sheet): a style sheet save on Relay takes about 1.4 s instead of 2.4 s on a loaded machine.
- Built on OnePlatform 1.1.0, OneUI 1.1.0, OneRender 1.6.4 (with its Fonts and Image packages), OneFont 1.6.0, OneGpu 1.1.0 and OneImage 1.11.3.
- Requires `RecursiveAI.OneUI` 1.1.0 (preview 2 for scrolling) and `RecursiveAI.OnePlatform` 1.1.0 (pinned to their previews for now).

### Fixed
- Every `oneapp` verb against an app that has stopped (or a forwarded port with nothing behind it) exits 3 with `connect_failed` instead of aborting on an unhandled transport exception.
- An app run on an iOS device records process id -1 in its info file, as one on an Android device does, so `oneapp capture` brings the picture back to this computer instead of asking the app to write to a path on the device, and `oneapp apps` finds the app by connecting through the USB multiplexer.
- The kit's `Dialog` scrolls its content when the window is shorter than it (a soft keyboard is up), so its buttons stay reachable by a finger; the harness's `obscured` message says when the point lies outside the visible page.
- Activating a `<label>` moves focus to the control it labels (its `for` target or first control inside), as browsers do: tapping a field's label puts the cursor in the field and raises the keyboard.
- On a phone, a field that still has focus after the system hid the soft keyboard (Back, or the keyboard's hide key) now loses focus, so the keyboard does not come straight back and the next Back closes the dialog or screen behind it.
- Browser apps under `dotnet watch`: a code or template change now mounts the elements' components again in place, in the runtime that holds the change. Loading the page again started a runtime from the assemblies on disk and showed the old code. A saved `.css` is applied the same way.
- The accessibility tree (the `a11y` verb and every bridge) is built under the window's own media features, so a layout that hides the sidebar on a narrow window no longer lists it.
- On a phone, no bottom safe-area inset is kept above an open keyboard (the keyboard replaces the navigation bar), so the page ends at the keyboard's top edge with no empty band.
- `oneapp package --format apk|aab` and `oneapp run --android` fetch the Android compiler and runtime packs on a first restore for an ABI (a restore leaves out a package's own build files, so the tool names them).
- A tap that hides the on-screen keyboard keeps its target: the layout that makes room for the keyboard changes only after the finger lifts, so the control under the finger is not moved away mid-tap.
- Harness: `click`, `double_click`, `tap`, `hover`, `wheel`, `swipe` and `focus` describe the element as it was when the pointer hit it (`hittable` is true for a click that worked) and report what the input caused under `effect` (`opened`, `closed`, `focusMoved`, `windowsOpened`, `elementNow` with `coveredBy`).
- `layout_check` measures a box's content from its descendants' boxes and skips empty-client and one-pixel boxes and out-of-flow positioned labels on non-clipping boxes; it no longer flags a card footer pulled into the padding, a vertically centred table cell, a screen-reader-only box or a chart tick label. Kit `Card` pads its last part's margin instead of giving the footer a negative one; the look is unchanged.
- A browser app run with `dotnet run` or `dotnet watch` got `oneui-browser.js` as an empty file; the package's build targets now define it as a static web asset served from the package, so nothing is written into the project's source tree.
- `oneapp install` on Windows upgrades an MSIX app that is running: it passes `-ForceApplicationShutdown` to `Add-AppxPackage`, so the install no longer stops with 0x80073D02 ("resources it modifies are currently in use"); the running copy is closed and the new version is in place when the command returns. Proven on a Windows machine: install, upgrade over a running v1 with the user's data kept, removal.
- `click` (and `hover`, `double_click`, `focus`) report the element they acted on with its text and bounds; for a component page the result was written from a node handle that the click's own update had made stale.
- The MCP server reports the OneApp assembly's version, not `0.1.0`.
- `OneApp.Browser` no longer logs "No listener for 'keydown' ... event dropped" to the console when a handler removes an ancestor of the focused element (a dialog closing on a key press); the late event is dropped silently.
- A failed NativeAOT publish on Linux or macOS says when the temporary folder has a space in its path, which makes MSBuild report an installed `clang` as missing.
- `oneapp package --format deb --no-aot` no longer fails on `liblttng-ust.so.0`: the runtime's optional trace provider is left out of the package.
- `oneapp` finds `dotnet` in `DOTNET_ROOT`, beside its own runtime and in the usual install folders, and says what it looked in when there is none.
- `oneapp package --format msix` accepts a publisher whose quotes Windows PowerShell 5 removed (`CN="Name, LLC"` arrives as `CN=Name, LLC`).

### Removed
- `oneui-browser.js` no longer exports its host-specific fetch helper, which served one host only; pass that host's own fetch function to `boot({ fetch })` instead.

## [1.0.0] - 2026-12-01

### Changed
- Built on OneRender 1.5.0 and OneFont 1.5.0: variable fonts are drawn at the weight, width, style and optical size the CSS asks for, and a relative `url()` in a linked style sheet resolves against that sheet.

### Added
- Signing set up once for `oneapp package` and `oneapp install`. Settings come from a flag, an environment variable, a project property or the per-user `signing.json`, first found wins (`docs/packaging.md`). macOS: the bundle and disk image are signed with a Developer ID Application certificate, submitted with `notarytool` and stapled. Windows: the MSIX is signed by `oneapp` itself (Authenticode, RSA or ECDSA, optional RFC 3161 timestamp, so it also works when packaging on Linux or macOS) from a `.pfx` file or a certificate store thumbprint, or through Microsoft's cloud signing service with `signtool`. A missing or wrong setting is a typed error that names it.
- `oneapp install` and `oneapp uninstall` on Windows. With a certificate it installs the signed MSIX; without one (or with `--unpackaged`) it installs the files for the current user with a Start-menu shortcut and an Apps & features entry that removes them.

### Fixed
- On NVIDIA's proprietary driver with no X display answering (an app started from the menu on Wayland), the EGL vendor library list is limited to NVIDIA's while the GPU device is made, so Mesa's EGL and its compiler runtime are not loaded (about 50 MB less resident memory). A value the user set is kept.
- Global shortcuts, notifications and the other desktop portals work for an app started directly. OneApp declares `AppOptions.AppId` and `Title` to the portal (not the default id `oneapp`, which is not a reverse-DNS id), and for an AppImage run without installation the platform layer writes a hidden desktop entry for the id if none exists, never overwriting one. Before, the portal answered "An app id is required".

### Added
- The app's own icon. `AppOptions.Icon` (bytes) and `AppOptions.IconFile` (path) name a PNG, JPEG, WebP or SVG; without them the picture named by the project's `OneAppIcon` property, which the build now embeds, is used. OneApp gives it to every window on Wayland (`xdg-toplevel-icon`) and X11 (`_NET_WM_ICON`) and publishes it as the pixels of the tray item, so the title bar, taskbar and tray show it from an AppImage with nothing installed in an icon theme. `ShowTrayAsync` passes the themed icon name only when the icon theme has it. `ShellDemo` and the `dotnet new` template need no code for it.

### Changed (release preparation)
- One switch for the sibling libraries: `OneAppSiblingSources` (default in `Directory.Build.props`) is `true` for project references to the sibling checkouts and `false` for package references to `RecursiveAI.OnePlatform` and `RecursiveAI.OneUI`, whose versions (`OnePlatformVersion`, `OneUIVersion`) sit with the engine pins in `Directory.Packages.props`. Both modes build with no warnings and pass the tests. In package mode OneUI's markup build also reaches projects that reference only OneApp, so `samples/Hello` (a plain HTML page) sets `OneUIMarkupGlob=false`.
- `ci.yml` builds, tests and packs in package mode with actions pinned by commit; `release.yml` packs the solution's five packages (OneApp, Kit, Browser, Cli, Templates) in package mode.
- The `NU5104` suppression is gone: packing a stable version against prerelease engine pins warns (as an error in the release workflow) until OneHtml and OneRender are stable.
- The template package's default `--oneappVersion` is stamped from the version being packed.

### Changed (API, before 1.0)
- Every `AppShell` async method takes a trailing `CancellationToken cancellationToken = default`: `NotifyAsync(notification, ct)`, `CloseNotificationAsync(id, ct)`, `OpenFilesAsync`/`OpenFolderAsync`/`SaveFileAsync(options, ct)`, `ShowTrayAsync(title, icon, menu, ct)`, `BindHotkeysAsync(hotkeys, ct)`, `TakeScreenshotAsync(interactive, ct)`. Cancelling completes the task as canceled and closes the portal request where the platform has one (Linux file dialogs, screenshot, shortcuts); OS dialogs on macOS and Windows stay until the user closes them and their answer is dropped. A tray item created after cancellation is removed again.
- `AppShell.ShowTrayAsync` returns the new `TrayHandle` (was `Task<IDisposable>`), with `SetMenu`, `SetIcon`, `Dispose`, `IsDisposed` and, on Linux, `Icon` (the `TrayIcon`). `AppShell.Tray` is now the `TrayHandle?`; `AppShell.TrayHandle` is removed.
- `new AppOptions(html)` and `new AppWindowOptions(html)` throw `ArgumentException` (parameter `html`) for empty or white-space HTML. With the component constructor, a page and a root can never both be set, and one of them always is.

### Added
- Linux: before it makes the GPU device the app tells the Vulkan loader to use only the driver of the machine's best GPU (NVIDIA, then AMD, then Intel), so software and other vendors' drivers and the compiler runtime they bring are not mapped (about 80 MB less resident memory on a machine with NVIDIA, AMD and software drivers). Setting `VK_DRIVER_FILES`, `VK_ICD_FILENAMES`, `VK_LOADER_DRIVERS_SELECT`, `VK_LOADER_DRIVERS_DISABLE`, `ONEGPU_ADAPTER` or `ONEGPU_VULKAN_LIBRARY` turns this off. Needs `OnePlatform.NativeEnvironment`. See `docs/shell.md`.
- `AppWindow.Presenter`, `AppHost.Presenter` (`PresenterStatus`, `PresenterKind`, `PresenterReason`): how a window is presented and why it is not on the GPU; the harness `status` verb reports `presenter`, `presenterReason` and `presenterDetail`. `ONEAPP_PRESENTER=cpu` forces the CPU path (as `AppOptions.UseGpu = false` does from code).
- A window whose GPU swapchain, drawing or presenting fails moves to the CPU path once, with a log line. On Wayland a first GPU frame the compositor refuses (a fatal protocol error) stops the app with `PresenterUnavailableException`. Where the window cannot show CPU pixels, `PresenterUnavailableException` says what was expected instead of an unhandled `PlatformException` or a window that never draws.

### Fixed
- Hovering a kit tooltip's trigger (or any element whose `mouseenter` handler changes the page's structure) with a real pointer threw "The target belongs to another document" and ended the app. Boundary events (`mouseenter`, `mouseleave`, `mouseover`, `mouseout` and the pointer ones) now reach component handlers once the page has finished its hover bookkeeping.
- Text: the command, shift and other key symbols, arrows and stars that no text family has draw from the symbol face of the fonts package (and from any opt-in fonts package the app references) instead of as empty boxes.
- A translucent sheet over part of the window that no page content reaches (a dialog's dimming sheet over a page shorter than the window) is the same grey as over content. The page now starts on an opaque canvas, and a backdrop filter covers its whole box.
- `<img src>` and `url()` accept `data:` URLs (SVG and raster images) without the app registering them.
- A pointer move during a press carries the held button, so dragging a scrollbar thumb works (it ended on the first move before).

### Changed
- Windows: the notifications section of `docs/shell.md` says why a packaged app's toast can be invisible although `NotifyAsync` completed (notifications switched off for the app in Windows settings, which an uninstall does not reset).
- The documentation comments of the drawing code describe an app, not a game.
- OneHtml and OneHtml.Accessibility 1.7.0-preview.3 and OneRender 1.5.0-preview.5 (fix an AccessViolation and memory corruption on Apple silicon and arm64 Linux).
- OneRender 1.5.0-preview.4: `ComponentHost` no longer holds a handler's changes until the page finishes dispatching an event; the page now keeps its event paths and default actions right across a commit made in a listener.
- Scrollbars. Scroll containers that overflow, and the document, get classic scrollbars with their space (15 px), as Chrome lays out a page with classic scrollbars; `AppOptions.Scrollbars` and `AppWindowOptions.Scrollbars` (`ScrollbarMode`) choose `Hidden` instead. Pages that scroll lay out 15 px narrower than before. See docs/components.md.
- `text-overflow` and `cursor` work in component stylesheets.
- Kit: `ScrollArea` uses the thin scrollbar with the thumb in `--border`; the icon strokes of the dialog, select, dropdown and toast components are set from the stylesheet (`currentColor`) instead of presentation attributes. Pixels are unchanged.
- `RecursiveAI.OneApp`, `.Kit` and `.Browser` depend on `RecursiveAI.OneUI` with its build assets included, so the markup build and generator reach an app that references only them.

### Added
- Windows: windows draw with the GPU where there is a driver and otherwise with OneRender's rasterizer on the CPU, shown through the platform layer's `Window.PresentPixels` (`status` reports the `presenter`). `AppShell` runs on the Windows services: menu bar (`HasMenuBar` is true), tray icon, notifications, file dialogs, global hotkeys with release, own-window and region screenshots; a second launch is handed to the first. The page's accessibility tree is offered to UI Automation. `AppShell.NotificationButtons` says whether a notification can carry buttons. The harness verbs `menu_bar` and `press_hotkey` work on Windows. `oneapp package --format msix` writes an unsigned MSIX (`--publisher`, `--rid win-x64|win-arm64`). `ShellDemo` and `Native` are windowed (no console) apps on Windows. See `docs/shell.md`, `docs/packaging.md` and `docs/accessibility.md`.
- `AppOptions.Scrollbars` and `AppWindowOptions.Scrollbars` (`ScrollbarMode`, default `Classic`).
- `RecursiveAI.OneApp.Templates`: `dotnet new oneapp` makes an app with a kit-based markup component, the app host, an app id and icon, and the `oneapp` tool as a local tool. The app references only `RecursiveAI.OneApp` and `RecursiveAI.OneApp.Kit`; the markup build reaches it through them.

### Fixed
- An `await` begun on the UI thread now resumes on it: the host installs a synchronization context for the thread that created it. Before, shell calls (tray, hotkeys, dialogs, notifications) continued on a pool thread, where touching a page while the window was drawing it corrupted the display list (a crash or a spinning loop at start-up).

### Changed (API)
- `HostFetchException` is sealed.
- The generated shader bindings (`OneApp.Shaders.*`, about forty types) are internal; they were public by default.
- Documentation and comments are written for app authors; the harness is described as serving automation tools.
- Each package has its own PACKAGE.md (`src/<package>/PACKAGE.md`), and the repository README describes the four packages. The examples in them are checked by tests.

### Added
- AT-SPI: relations (labelled-by, described-by, controller-for, details, error message, flows-to, with their reverses), the `Selection`, `Table`, `TableCell`, `Hypertext`, `Hyperlink` and `Image` interfaces, text attribute runs, `SelectionChanged`, and live regions (object attributes plus `Announcement` events, so a toast is spoken). `Native access` is a sample page for checking it with a screen reader. See `docs/accessibility.md`.
- `Input.AriaDescribedBy`.
- `oneapp install` on macOS signs every file of the bundle, then the bundle, and verifies it with `codesign --verify --deep --strict`, so `--no-aot` bundles seal and launch like NativeAOT ones. `--identity NAME` (or `ONEAPP_SIGN_IDENTITY`) signs with a certificate, with the hardened runtime and a timestamp, and signs the disk image; `--entitlements FILE` replaces the runtime entitlements a managed bundle gets under the hardened runtime. The result object has a `signed` field. See `docs/packaging.md`.
- `Hotkey.Released`: a callback for the keys being let go (the GlobalShortcuts portal's `Deactivated`), for hold-to-talk keys. macOS reports presses only, so it never runs there.
- `AppWindow.KeepAbove` and `CanKeepAbove`, `AppOptions.KeepAbove`, `AppWindowOptions.KeepAbove`, `AppWindow.KeepAboveFailed`/`KeepAboveFailure`: a keep-on-top toggle over the platform layer's `Window.SetKeepAbove`. Setting it before a Wayland window is shown is held until its first frame. The harness gets a `keep_above` verb (read, set, per `window`) and `windows` lists `keepAbove`; ShellDemo has a "Keep on top" toggle that dims itself with the reason where the window system cannot. See `docs/shell.md`.
- The native host and `OneApp.Browser` answer OneUI's layout and focus queries (`UiContext.GetBoundingClientRect`, `GetViewportSize`, `GetScrollMetrics`, `GetTabbableNodes`, `FocusFirstTabbable`, `GetActiveElement`, `Contains`, `IsInert`; native from onerender's CSSOM View queries and tab order, browser from the DOM through new bridge functions) and set `UiContext.Scheduler` (native: timers whose expiry is posted to the loop, which sleeps until then; browser: `setTimeout`).
- Kit overlays use them: the popover, dropdown menu and tooltip flip and shift near the window's edge with `Placement.Resolve` (`data-side`, and the tooltip's arrow follows the side), `SelectBox` stays inside the window, Dialog, AlertDialog and Popover focus their first control on open, a dialog traps Tab with the document's tab order, and the tooltip delay and toast duration run on the host's clock. `KitTimers` stays as a fallback for hosts without a scheduler.

### Fixed
- AT-SPI: `Component.GetPosition` and `GetSize` and the text interface's character and range extents answer as separate results, as the interface definition has them (a client library rejected the structure).
- The harness chooses its socket folder by measuring the Unix socket address limit (103 bytes on macOS): `oneapp-harness-<user>` under the temp folder when `<pid>.sock` fits, under `/tmp` when it does not, the same code in the app and in `oneapp`. An explicit `unix:PATH` that is too long is refused with a message instead of failing inside the socket call. `oneapp apps` looks in both places.
- The disk image is built with `ditto`, which keeps extended attributes, instead of `cp -R`.
- Kit icons drawn natively take the muted token colour instead of black: the engine now paints inline SVG `currentColor` from `oklch()` and other modern colour functions (OneRender 1.5.0-preview.3). A `flex: 1` item in an auto-height column sizes to its content.
- The native host moves focus to a component's element by node identity (`Focus(MutableNode)`, `FocusedMutableNode`) instead of looking the element up in a snapshot.
- Inline SVG (the kit's dialog close glyph, select chevron, radio dot and the like) draws in the GPU window. The page renderer handed the decoder SVG markup without the `xmlns` HTML doesn't need, and the decoder refused it ("root element is not an SVG"); the namespace is added before registering. A test compares the GPU frame with the rasterizer's.
- `Checkbox`, `Switch` and `DropdownMenuCheckboxItem` are controlled when `OnCheckedChange` is set: they ask for the opposite value and show only `Checked`, so a parent that refuses the change leaves them as they were. Without a handler they keep their own state as before.

### Added (samples)
- `Native overlays [--show NAME]` opens the kit's overlay page, optionally with one overlay already open.

### Changed
- The engine pins are OneHtml 1.7.0-preview.2 and OneRender, OneRender.Fonts and OneRender.Image 1.5.0-preview.2. They fix a layout query from inside a click handler (an overlay opened by a click and measured at once), keep a field's placeholder colour after focus, blur and hover, and centre flex buttons' labels like a block's.

- The harness now ships in the `RecursiveAI.OneApp` package and the consuming app's build switches it: the `OneAppHarness` MSBuild property (default true in Debug, false otherwise) sets the feature switch `OneApp.Harness.Enabled`. An app built from the package listens in Debug, and a Release (trimmed or NativeAOT) app contains no harness code and cannot be made to listen. `RecursiveAI.OneModelContext` is now a dependency of the package. See `docs/harness.md`.
- A dialog no longer has focus sentinels or a focus anchor; its first control takes focus when it opens.
- The macOS desktop services moved to OnePlatform (`OnePlatform.Shell.MacDesktop`); `AppShell` drives them the way it drives the Linux ones, and OneApp itself has no native interop left. `ShellUnavailableException` is now OnePlatform's type (`OnePlatform.Shell`, a `PlatformException`): code that named `OneApp.ShellUnavailableException` needs `using OnePlatform.Shell;`. An app that imports both namespaces must qualify `MenuBarMenu`, which both define. Behaviour is unchanged.
- A window resize or scale change lays the page out in place (`InteractivePage.SetViewport`): typed values, focus, listeners and scroll positions stay, and `AppOptions.Setup` runs once.
- `AppShell.ShowTrayAsync` returns `IDisposable` (the `TrayIcon` on Linux, also in `Tray`); `Shell.TrayHandle` holds it on every desktop.
- `OneApp.Browser` speaks OneUI change-set protocol 2: inline SVG elements (`CreateElementNS`) and focus from code (`Focus`, applied after the commit; the events it raises are delivered after the commit has applied). Protocol 1 commits still apply; versions above 2 are refused.
- The app loop blocks in the operating system and is woken by `PlatformApp.Wake` from `AppHost.Post`, bus replies and harness requests; the 50 ms poll and the harness listener's 100 ms accept poll are gone.

### Fixed
- Typing on a real keyboard entered every character twice (the key and the text it produced both typed); the harness `wheel` verb scrolled the wrong way.

### Added
- macOS accessibility: each window offers the page's accessibility tree to NSAccessibility through OnePlatform's `WindowAccessibility` (roles, names, values, states, text and selection, bounds, press, focus, set value, increment and decrement, and change notifications), so VoiceOver and other assistive clients see OneApp apps. Built only once a client asks; `AppOptions.Accessibility` and `AppHost.AccessibilityStatus` apply as on Linux. `tools/AxProbe` is an out-of-process `AXUIElement` client for checking it. See `docs/accessibility.md`.
- `RecursiveAI.OneApp.Kit` data components: `Table` with `TableHeader`, `TableBody`, `TableFooter`, `TableRow` (hover and `Selected`), `TableHead`, `TableCell` and `TableCaption`; and `ScrollArea` (vertical, horizontal or both, with a focusable viewport). `ScrollArea` uses the platform scrollbars until the component stylesheet language accepts `scrollbar-width` and `scrollbar-color`. Gallery section, `KitGallery --show table|scroll-area…`, tests.
- `RecursiveAI.OneApp.Kit` overlays: `Dialog`, `AlertDialog`, `Popover`, `DropdownMenu` (items, checkbox and radio items, labels, separators, shortcuts), `Tooltip`, `Toaster` with `Toast.Show`, and `SelectBox`, following the WAI-ARIA patterns for focus and keys; `Placement.Resolve` for flip and shift; `KitTimers`. The kit and its tests now reference `OneApp.Kit` instead of compiling its files (`KitSources.props` is gone).
- OneUI components in native windows: `AppOptions(Component)`, `AppWindowOptions(Component)`, `AppWindow.Root`/`Components`. The change-set sink edits a OneHtml mutable document that OneRender follows; events, focus from code and SVG round-trip. Harness verb `component`. `samples/Native`. See `docs/components.md`.
- `oneapp package <project> --format deb|appimage`: publishes the app and writes a Debian package or a type 2 AppImage, with the package files, the SquashFS image and the dependency list (`DT_NEEDED`, glibc symbol versions and the libraries opened at run time) produced by the tool itself. New project properties `OneAppMaintainer`, `OneAppPackageName`, `OneAppDescription`, `OneAppHomepage`, `OneAppLicense`, `OneAppDebSection`, `OneAppDebDepends`. See `docs/packaging.md`.
- `RecursiveAI.OneApp.Kit`: shadcn/ui-style kit (button, input, textarea, label, checkbox, switch, card, badge, separator, avatar, tabs), light and dark tokens, `samples/KitGallery`.
- Linux accessibility: the app's windows are exported as AT-SPI2 objects on the accessibility bus (application, frames, the page's accessibility tree with roles, names, states, `Component`, `Action`, `Text`, `EditableText`, `Value`, `Cache`) and the events screen readers need (focus, state, name, children, text, caret, windows) are announced. `AppOptions.Accessibility` (`AccessibilityMode` `Auto`, `On`, `Off`), `AppHost.AccessibilityStatus` and `AccessibilityStatusChanged` (`AccessibilityStatus`, `AccessibilityState`, `AccessibilityReason`); the harness `status` verb reports it. See `docs/accessibility.md`.
- macOS (Apple silicon): `AppHost` renders through Metal into Cocoa windows; `AppShell` maps to AppKit: `SetMenuBar` (`MenuBarMenu`, `AppShell.HasMenuBar`), `NSStatusItem` tray, `NSOpenPanel`/`NSSavePanel`, `UNUserNotificationCenter` notifications, Carbon global hotkeys, single instance over a private Unix socket. A service macOS will not give the app throws `ShellUnavailableException`. See `docs/shell.md`.
- `AppHost.LaunchedAgain`: a second launch's arguments, on every desktop.
- `oneapp install` on macOS builds an app bundle (`Info.plist`, `.icns`, ad-hoc sealed) in `--prefix` and, with `--dmg`, a disk image with `hdiutil`.
- Harness verbs `menu_bar`, `native_dialog` and `press_hotkey` (macOS).
- A second launch of a single-instance app brings the running instance's main window to the front (`Window.Activate` with the forwarded activation token) before `AppHost.Activated`; `AppHost.ActivationFailed` and `LastActivationFailure` report why it could not; `AppOptions.ActivateOnSecondLaunch` opts out.
- Harness verbs that act on a page take an optional `window` (an id, `main` or `focused`), so dialogs and menu popups can be queried, driven and captured; the CLI takes `--window`. `windows` reports each window's `role` and `parent`.
- Desktop shell: `AppHost.OpenWindow` (dialogs, overlays, several windows), `AppWindow`, `ShowMenu` with `Menu`/`MenuItem`, `AppHost.Shell` (notifications, file dialogs, tray, global hotkeys, screenshots), `AppHost.CreateOrActivate` for one copy per session, `ExitPolicy`. See `docs/shell.md`.
- `oneapp install` and `oneapp uninstall`: desktop entry, icon and published app for the current user.
- `samples/ShellDemo`.
- `AppHost`: an HTML/CSS page in a window, drawn on the GPU, redrawn only on change.
- `PageCapture`: PNG pixels of a page from OneRender's rasterizer or from the GPU path offscreen.
- Harness: Debug builds listen for MCP on a local socket (`ONEAPP_HARNESS`) and answer verbs to query, click, type, press, wheel, focus, wait, resize, capture and read the accessibility tree through the window's real event queue. Release builds contain no listener. See `docs/harness.md`.
- `oneapp` command line tool (`RecursiveAI.OneApp.Cli`): launches an app with the listener on and drives it; `oneapp mcp` bridges stdio to it.
- `AppOptions.Harness`.
- `RecursiveAI.OneApp.Browser`: OneUI components as custom elements on `browser-wasm`, with a JavaScript bridge that applies change sets to the DOM; `samples/Todo.Browser`.
