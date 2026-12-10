# The harness: driving a running app

Every **Debug** build of an app built on the `RecursiveAI.OneApp` package can listen on a local socket for [MCP](https://modelcontextprotocol.io) and be driven the way a person uses it: click, type, press keys, wait, look at the accessibility tree, capture pixels. Tests and automation tools use this instead of a window system they do not own. A **Release** build carries no listener: the harness ships in the package, and the app's build decides whether it is in the app (see the next section), so a shipped app has nothing to turn on.

Input goes through `OnePlatform`'s input injector into the window's own event queue, so hover, focus, transitions and listeners run as for a device. Nothing calls a listener directly.

## Building with or without the harness

The package's build targets set the MSBuild property `OneAppHarness` and pass it to the app as the runtime feature switch `OneApp.Harness.Enabled`:

| `OneAppHarness` | When |
|---|---|
| `true` | the default when `Configuration` is `Debug` |
| `false` | the default for every other configuration |

Set it in the project file (or with `-p:OneAppHarness=true`) to override the default either way. With `false` the switch is a build-time constant: the trimmer and NativeAOT remove the listener, every verb and the `RecursiveAI.OneModelContext` assembly from the app, and neither `ONEAPP_HARNESS` nor `AppOptions.Harness` can start it. The same applies to `ONEAPP_BACKEND`. Check a shipped binary with `strings` for `HarnessListener`: there should be no hit. A framework-dependent (untrimmed) app still carries the code but never runs it while the switch is `false`.

## Turning it on

| | |
|---|---|
| `ONEAPP_HARNESS=unix:auto` (or `1`) | Unix socket `<private folder>/<pid>.sock` (see below for the folder) |
| `ONEAPP_HARNESS=unix:PATH` | Unix socket at `PATH`; at most 103 bytes, or the app refuses to start the listener and says so |
| `ONEAPP_HARNESS=tcp:PORT` | loopback TCP, `0` picks a port; needs the token below |
| `ONEAPP_HARNESS_INFO=FILE` | where to write the discovery file (default `<private folder>/<pid>.json`) |
| `ONEAPP_HARNESS_TOKEN=…` | the TCP token (default: random, written to the discovery file) |
| `ONEAPP_BACKEND=headless` | run with no window system at all (any `PlatformBackendKind` name works) |
| `AppOptions.Harness` | the same as `ONEAPP_HARNESS`, from code; the variable is read when this is null |

The private folder is `oneapp-harness-<user>` under the temp folder (`TMPDIR`), when the longest path in it (`<pid>.sock`, ten-digit pid) is at most 103 bytes, the size of a Unix socket address on macOS (`sun_path` is 104 bytes there, 108 on Linux). When it is not, which is the normal case on macOS where `TMPDIR` is `/var/folders/xx/…/T/`, the folder is `/tmp/oneapp-harness-<user>`. The app and the `oneapp` tool choose with the same code, and `oneapp` also looks in the other candidate when it lists running apps, so a different `TMPDIR` in the two processes does not hide an app. An explicit `unix:PATH` is never rewritten.

`oneapp run` sets these for you. The discovery file is JSON: `{"pid":…,"address":"unix:…" | "tcp:127.0.0.1:PORT","token":"…"}` (the token only for TCP).

## Transport and security

- MCP over the stdio framing: one JSON-RPC message per line, UTF-8, at most 1 MiB per line.
- **Unix socket** (default): in a folder created `0700` (an existing folder that is readable by others is refused), the socket and the discovery file `0600`. Only the same user can connect.
- **TCP** binds `127.0.0.1` only, never another interface. The first line a client sends must be the token (compared in constant time, 5 s to send it, 256 bytes at most); otherwise the connection is dropped before MCP starts. The `oneapp` tool and `oneapp mcp` do this from the discovery file.
- Every verb runs on the app's UI thread, between loop turns. The loop sleeps in the operating system until input, a page timer or a request arrives; a request ends the sleep (`PlatformApp.Wake`), so there is no polling. Idle with a listener and no requests: no frames are drawn and no CPU is used.

## Conventions

- Coordinates and sizes in arguments and results are **CSS pixels** of the window's client area (device pixels divided by the window's scale). Captures are in device pixels.
- Elements are picked with a CSS selector; `index` picks the nth match when several match (default 0).
- Results are JSON text. A failing verb returns an MCP tool error whose text is `{"error":{"code":"…","message":"…"}}`. Codes: `invalid_argument` (the message says what was expected, including unknown argument names), `no_match`, `not_visible`, `obscured`, `no_focus`, `timeout`, `unavailable`, `no_window`, `internal_error`.
- `tools/list` returns each verb's JSON Schema.

- **Windows.** An app can have several windows (dialogs, overlays, menu popups). Every verb that acts on a page (`query`, `page_text`, `status`, `a11y`, `click`, `double_click`, `tap`, `swipe`, `hover`, `type`, `press`, `drag`, `os_drop`, `os_drag_out`, `selection`, `wheel`, `focus`, `capture`, `wait`) takes an optional `window`: an id from `windows`, `main` (the first main window still open, the default) or `focused`. A menu popup is driven like any window: `press` ArrowDown/Enter or `click` one of its `#mi<N>` rows with `window` set to its id. A click that picks a menu item or closes a dialog closes the window it went to, and the result then says `effect.windowClosed: true`. `resize` and `close_window` keep their own `id` argument. In the CLI every such command takes `--window`.

## Verbs

**Queries**

| Verb | Arguments | Result |
|---|---|---|
| `query` | `selector`, `limit` (20, ≤200) | `{count, matches:[element…]}`; an *element* is `{tag, id, classes[], text, attributes{}, bounds{x,y,width,height}\|null, visible, hittable, focused, hovered, active, disabled, value?, checked?}`. `visible`: a non-empty box that meets the viewport. `hittable`: the element is the topmost thing at its own centre. `text`: a text control's value, else the text with whitespace collapsed. |
| `page_text` | `selector?` | `{text}` of the body, or of the first match |
| `windows` | | `{backend, windows:[{id,title,width,height,scale,focused,minimized,maximized,fullscreen,closed,keepAbove,role,parent?}]}`; `role` is `toplevel`, `dialog`, `overlay` or `popup` |
| `status` | | `{pid, backend, gpu, presenter, presenterReason?, presenterDetail?, gpuUnavailable?, presentedFrames, pageCreations, accessibility{state, reason?, detail?}, animating, viewport{width,height,scale}, focused}`. `presenter` is `gpu`, `cpu` (OneRender's rasterizer draws the page and the window shows the pixels) or `none` (headless); `presenterReason` says why it is not the GPU (`Requested`, `Environment`, `NoGpuDevice`, `GpuFailed`, see `docs/shell.md`). Call it twice with nothing between to see whether the app draws while idle. |
| `a11y` | `selector?`, `includeIgnored` (false), `maxDepth` (64) | OneHtml's accessibility tree, nested: `{role, name, description?, element, focused?, tabbable?\|focusable?, states…, children[]}`; text nodes are `{role:"text", name}`. State fields appear only when set: `disabled required readOnly busy modal expanded selected checked pressed level invalid value valueText valueNow`. |

**Layout diagnosis** (find a layout bug from outside the app; all take `window?`)

| Verb | Arguments | Result |
|---|---|---|
| `layout` | `selector`, `limit` (10, ≤100) | `{count, matches:[{element, selector, borderBox, paddingBox, contentBox, border{top,right,bottom,left}, padding{…}, margin{…}, display, position, overflow-x, overflow-y, box-sizing, scroll{width, height, clientWidth, clientHeight, overflowsX, overflowsY, left, top}, source?}]}`. Boxes are `{x,y,width,height}` in CSS px of the window; `scroll` is the CSSOM `scrollWidth`/`clientWidth` pair, so `overflowsX` says the content is wider than the box. `selector` is a selector that finds the element again. `source` is `{component, file, line, approximate}` for an element a markup component made: the component class, its template file and the template line of the opening tag, taken from the position the markup compiler recorded for the element (`approximate` is false; it is true only for a build that recorded none, where the line is a search of the template for a tag that fits). It is null for an element that is not a component's (a plain HTML page, an element made in code). |
| `computed_style` | `selector`, `index`, `properties[]` (longhand names) | `{element, values{name: text\|null}}`: what `getComputedStyle` returns (`user-select` is the keyword the page wrote, `auto` by default; the engine resolves it to what applies when a selection is made), with `width`, `height`, `padding-*` and `margin-*` as used px. A followed link answers with its unvisited colour, as a page would read it. A property the engine does not compute is null. |
| `fonts` | `selector`, `index`, `text?`, `family?`, `lang?` | `{systemFonts, family, lang, missing, runs:[{text, family, installed}]}`: shapes the element's text (or `text`) with its computed font-family and the nearest `lang` (or the ones given) and reports which font draws each run. `installed` is true for a system font; `missing` counts characters no font has. See `docs/fonts.md`. |
| `appearance` | `colorScheme?`, `reducedMotion?`, `reducedTransparency?`, `forcedColors?`, `contrast?`, `textScale?`, `pointer?`, `hover?`, `accentColor?`, `reset?`, `appColorScheme?`, `windowColorScheme?` | `{system, window, appColorScheme, windowColorScheme, textZoom, source, media}`: reads the system's appearance, what the window shows after the app's and window's choices, and the media features the page answers with now; arguments override the system's values through the platform's appearance override (nothing on the machine changes), `reset` follows the system again. See `docs/appearance.md`. |
| `layout_check` | `selector?` (a subtree), `includeScrolling` (false), `limit` (50, ≤500) | `{count, truncated, viewport, findings:[{kind, element, selector, detail, bounds, other?, otherSelector?, otherBounds?, source?}]}`. `overflow`: an element whose content is bigger than its box and spills out of it or is cut off by `overflow: hidden`; a box that scrolls is listed only with `includeScrolling`. `overlap`: two siblings in normal flow whose boxes cross (`other` is the second). `outside`: a box that leaves the window on the left, top or right, or the bottom when the page does not scroll; boxes inside a clipping ancestor are judged through that ancestor. What a box holds is measured from its descendants' boxes, not from the engine's scroll size (which counts the end padding after a negative-margin item, and a table cell's vertical centring, as overflow). Not reported: a box whose client area is empty or one pixel across (a rule, a screen-reader-only box); content positioned absolutely out of a box that does not clip (labels, badges, popups are placed on purpose; if the box clips, they count); the contents of a `position: fixed` box, which is placed against the window. Text written straight into a box is judged by the engine's scroll size. No findings means none of these were found; it does not mean the layout is what the design wanted. |

**Hot reload**

| Verb | Arguments | Result |
|---|---|---|
| `reload` | `wait` (false), `since`, `timeoutMs` (120000) | `{enabled, generation, pending, last}`; `last` is null before the first reload, else `{generation, result, summary, files[], milliseconds, sheets[], diagnostics[{severity, id, message, file, line, column}]}` with `result` `applied`, `restarted` or `failed`. With `wait` the app runs until a reload newer than `since` (default: the generation when the call came in) has finished; `timeout` otherwise. See [hot-reload.md](hot-reload.md). `enabled` is false in a build without hot reload; `wait` is then `unavailable`. |

**Input**

| Verb | Arguments | What it does |
|---|---|---|
| `click`, `double_click` | `selector`+`index`, or `x`+`y`; `button` (left, middle, right) | Scrolls the element into view, moves the pointer to its centre, presses and releases. `obscured` when something else covers that point. Result `{at{x,y}, element?, effect}`. `element` is the element as `query` describes it (text and bounds included) **when the pointer hit it, before the input ran**; with `x`+`y` it is the element under that point (so `hittable` is true for a click that worked). `effect` says what the input then caused: `focusMoved` and `focus` (the focused element, `tag#id.class`), `opened` and `closed` (roles of dialogs, menus, listboxes and tooltips that appeared or went away: `["dialog"]`), `windowsOpened`, and `elementNow` (`text`, `visible`, `hittable`, and `coveredBy` when something now sits over it, as a dialog does over the button that opened it) or `elementRemoved: true`. A click that closes its window gives `effect: {windowClosed: true}`. `hover`, `wheel`, `tap`, `double_click`, `swipe` and `focus` use the same shape. `effect` also carries `cursor` (the CSS keyword of the window's pointer shape, `pointer`, `text`, `default`…) and `cursorHidden` (true while the page's `cursor: none` is in force). `cursor: none` hides the cursor without changing the shape, so over such an element `cursor` still names the last shape (it is never `none`) and `cursorHidden` is true: test `cursorHidden` for a hidden cursor. |
| `tap` | as `click` | A finger tap: touch down and up at the element's centre or `x`,`y`; the page sees pointer events of type `touch`, then `click`. `obscured` as for `click`. |
| `swipe` | `selector`+`index` or `x`+`y`; `dx`, `dy` (CSS px, the finger's travel; a negative `dy` scrolls down), `durationMs` (default 300) | One finger drags and lifts; the box under it where it touched scrolls, a fast lift flings. Follow with `wait {ms}` to let a fling finish. |
| `pinch` | as `click` for the centre, `startDistance` (100), `endDistance` (200) in CSS px, `durationMs` (300) | Two fingers either side of the centre moved apart or together and lifted; a window that follows its zoom shortcuts zooms by `endDistance / startDistance`. Returns `zoomBefore` and `zoomAfter` beside the usual point result. |
| `long_press` | as `tap`; `holdMs` (default: the long-press delay plus 80 ms) | A finger rests on the element's centre or `x`,`y` and lifts. In a field or selectable text that selects the word and brings up the handles and the edit menu. Result as `tap`, plus `edit` (see `edit_menu`). |
| `edit_menu` | `action` (`get`, `choose`; default `get`), `item` | Reports the edit menu and the touch selection's handles. `kind` is what an edit command applies to (`field`, `editable`, `text` or `none`) and `selectedText` what Copy would put on the clipboard; `menuOpen`, `source` (`native` system menu, `floating` phone menu, `drawn` popup the app draws), `menuKind` (`context` or `selection`) and `items` (`label`, `enabled`, `shortcut`); `handlesShown` with `start` and `end` (`x`, `y` bottom of the line, `height`, CSS px). `choose` picks the row whose label is `item` (any case) as a click or tap does and returns the state afterwards: `no_menu` when none is open, `no_match` for an absent row, `disabled` for a greyed one. Open the context menu with `click` `button: right`. |
| `spelling` | `selector`, `word`, `replace` | Lists the misspelled words the window marks: `state` (`off`, `waiting`, `active`, `unavailable`), `language`, `reason`, and `misspelled` (`word`, `element`, `x`, `y`, `width`, `height` in CSS px). `click` `button: right` at a word's `x`, `y` opens the edit menu with its suggestions first, then Add to dictionary and Ignore; the menu appears a moment after the click, so poll `edit_menu` until `menuOpen`. `replace` (with `word`) puts the text in place of the first marked `word` as a suggestion does, one undo step; `no_match` when no such word is marked. Marks arrive a moment after typing. |
| `hover` | as `click` | Moves the pointer; `:hover` styles start. Follow with `wait {ms}` for a transition. |
| `cursor` | none | `{cursor, cursorHidden}`: the window's pointer shape and whether the cursor is hidden, without moving the pointer. Under `cursor: none`, `cursorHidden` is true and `cursor` keeps the last shape. |
| `wheel` | as `click`, `dx`, `dy` (notches; positive `dy` scrolls down), `modifiers` (`Shift`, `Ctrl+Shift`…) | Turns the wheel at the point, holding the modifier keys; Shift turns a vertical wheel into a sideways scroll |
| `pen` | as `click`, `pressure` (0 to 1, default 0.5), `dx`, `dy` | Touches down with a pen at the point, strokes by `dx`, `dy` and lifts; the page sees pointer events of type `pen` with that pressure |
| `compose` | `preedit`, `commit`, `text` | Shows an input method's uncommitted text in the focused field (`compositionstart`/`compositionupdate`), and with `commit` ends the composition with `text` (or the preedit); result `{value}` |
| `focus` | `selector`, `index` | Script focus (`focus()`); use `click` or `press Tab` to focus as a person does |
| `type` | `text`, `selector?`, `index`, `clear` | Types text into the focused element; with `selector` it is clicked first; `clear` presses Ctrl+A first. `no_focus` when nothing has focus. Result `{typed, focused}`. |
| `press` | `keys`, `repeat` (1) | A key or chord: `Tab`, `Enter`, `Escape`, `ArrowDown`, `F5`, `a`, `Shift+Tab`, `Ctrl+A`. Modifiers `Ctrl Shift Alt Meta`; keys are `OnePlatform.Key` names (case-insensitive) with aliases `Esc Return Del Up Down Left Right PgUp PgDn`. Key events only, no text. Result `{focused}`. |
| `drag` | `selector`+`index` or `x`+`y` (start); `toSelector`+`toIndex` or `toX`+`toY` (end); `steps` (8) | Presses the left button at the start, moves the pointer in steps, releases at the end. A selector start is just inside the element's left edge at half its height, a `toSelector` end just inside its right edge, so `{"selector":"#a","toSelector":"#b"}` selects from the start of `#a`'s first line to the end of `#b`'s. Result `{from{x,y}, to{x,y}, selectedText, cursor}`. |
| `os_drop` | `selector`+`index` or `x`+`y`; `files?` (absolute paths), `text?`, `html?`, `urls?`, `allowed?` (`copy`, `move`, `link`; default copy and move), `end` (`drop` default, `leave`, `hover`) | A drag from another program over the element's centre, as the system raises it, and by default dropped there. The page sees `dragenter`, `dragover` and `drop`. Result `{accepted, result?, over{x,y}}`: what the page answered to the drag and, after a drop, what the drop did (`none`, `copy`, `move`, `link`). Headless windows only (`unavailable` elsewhere); a bad path is `invalid_argument`. See [events.md](events.md#drag-and-drop-with-other-programs) |
| `os_drag_out` | `finish?` (`copy`, `move`, `link`, `none`) | The drag the page handed to the system after a `drag` that ended outside the window: `{started, text?, html?, files[], urls[], allowed[]}`. With `finish` it ends the drag as a target would, and the page gets `dragend` with that action. Headless windows only. |
| `selection` | `action` (`get`, `select`, `all`, `clear`; default `get`), `selector?`+`index`, `text?`, `occurrence` (0) | Reads or sets the page's text selection, the one a drag, double-click or triple-click makes (a text field's own selection is not it). `select` selects the contents of `selector`, or the `occurrence`th match of `text` (inside one text node) on the page or inside `selector`; `all` is Ctrl+A; `clear` removes it. Result, for every action: `{text, collapsed, backward, anchor{node, offset}, focus{node, offset}}`, where `text` is what Ctrl+C would copy (white space collapsed, a line break between blocks, `user-select: none` text left out). `no_match` when `text` is not found. |
| `clipboard` | `set?`, `setHtml?`, `setFiles?` | `{available, text, html, files[]}`: the system clipboard's text, HTML fragment (null when none) and local file paths, or the run's own private clipboard when headless. With `set`, `setHtml` or `setFiles` those are put there first, together, to set up a paste. `press Ctrl+C` (`Meta+C` on macOS) with a selection, then `clipboard`, shows what a copy put on it. |

**Captures**

| Verb | Arguments | Result |
|---|---|---|
| `capture` | `source` (`auto`, `window`, `gpu`, `raster`), `selector?`+`index`, `path?`, `inline?` | PNG written to `path` (folders are created) and/or returned as an MCP image (inline is the default without a path). `window` is the frame the window shows, read from its back buffer; `gpu` is the same drawing offscreen; `raster` is OneRender's rasterizer and needs no GPU; `auto` tries them in that order. With `selector` the image is clipped to the element's box. Result `{source, width, height, bytes, path?}`; `source` says which drawing was used. |
| `export_pdf` | `path`, `selector?`+`index`, `page` (`a4`, `letter`), `margin?` (CSS px, 0 to 600), `tagged` (true), `printStyles` (true), `title?` | The window's page, or the first element matching `selector` with everything inside it, as a PDF written to `path` (folders are created, an existing file is replaced), with the values typed into fields, the checked boxes and chosen options as they are now. Result `{path, pages, bytes, diagnostics[]}`. A bad margin is `invalid_argument`, no match `no_match`. See [pdf.md](pdf.md) |
| `zoom` | `zoom?` (0.25 to 5), `step?` (`in`, `out`, `reset`) | Reads and sets the window's page zoom. Result `{zoom, scale, viewport{width,height}, devicePixelRatio, shortcuts}`: `scale` is the page's device pixels per CSS pixel (display scale times text scale times zoom), `viewport` the page's size in CSS pixels. `zoom` and `step` together, or a value out of range, are `invalid_argument`. Other verbs that convert between CSS and device pixels (`click`, `capture` with a selector, `query`'s viewport) use that scale. See [window.md](window.md) |
| `find` | `query?` (string), `step?` (`next`, `previous`), `close?` (boolean) | Drives the window's find bar as Ctrl+F does: `query` opens it and searches (empty clears and keeps it open), `step` moves the active match, `close` closes it. Result `{open, query, count, active}`; `active` is the 0-based index of the orange match or -1. The bar is drawn over the page, so `capture` shows it and `dom` does not. `type` types into an open bar even when no field has focus. See [window.md](window.md) |
| `print` | `action?` (`print`, `status`), `cancel?`, `paper?` (`a4`, `letter`), `landscape?`, `path?` | Prints the window's page as Ctrl+P does. On a headless app the dialog and printer are stand-ins: the dialog answers at once with the paper from `paper`/`landscape` (default A4 portrait) or, with `cancel`, as a person closing it; each printed PDF is kept and `path` saves the last. On a real desktop the system's dialog opens and the job follows the person; `status` reads the outcome. Result `{state (done, pending, failed, none), cancelled, pages, paper{widthPoints,heightPoints,landscape}, jobs, path?, error?}`. See [printing.md](printing.md) |

**Control**

| Verb | Arguments | What it does |
|---|---|---|
| `wait` | `selector?`, `index`, `until` (present, absent, visible, hidden, focused, enabled, disabled), `text`, `textContains`, `ms`, `timeoutMs` (5000) | Runs the app until the condition holds. `text` must equal the element's text (the page text without a selector); `textContains` is a substring test. `ms` alone just lets the app run (transitions, timers). On timeout: `timeout`, with what was last seen. |
| `resize` | `width`, `height`, `id?` | Resizes the window to a size in physical window pixels (what `windows` reports as `width`/`height`; divide by the scale for CSS px) and runs the app until it has. The page lays out again in place. |
| `close_window` | `id?` | Closes a window as its close button does |
| `keep_above` | `value?`, `window?` | Reads, or with `value` sets, whether the window is kept above ordinary windows. Result `{keepAbove, canKeepAbove, pending, failure?}`; `pending` while a request waits for the window to be shown. `unavailable` when the window system cannot do it. |
| `window_state` | `state?` (normal, maximized, fullscreen, minimized), `x?`+`y?`, `width?`+`height?` (device pixels), `visible?`, `center?`, `window?` | Reads, and with arguments sets, the window's state and place, and runs the app until the window system agrees (up to a second). Result `{state, minimized, visible, focused, x, y, width, height, normal, scale, decoration, canPlace, canHide, display?, titleBarMoves, edgeResizes, titleBarToggles}`. The three counters are presses on an `app-region: drag` area that asked to move the window, presses on a frameless window's border that asked to resize it, and double clicks that maximized or restored. `unavailable` for what the platform cannot do (move on Wayland, hide on a real window). See [window.md](window.md). |
| `media` | `selector?`, `index?`, `play?`, `seek?`, `volume?`, `muted?`, `rate?`, `loop?`, `pip?`, `window?` | Lists the page's `audio` and `video` elements, or with a selector reads one and applies the actions (in the order volume, muted, rate, loop, seek, play or pause). Result `{media: [{selector, tag, src, paused, ended, seeking, currentTime, duration, readyState, networkState, error, volume, muted, playbackRate, loop, controls, videoWidth, videoHeight, fullscreen, picturesShown, picturesDropped, soundDevice}]}`; `error` is null or `{code, message}`. `soundDevice` false means a silent clock stands in for a machine with no audio output. `invalid` for an action on an element that is no audio or video. `pip` floats the video in the picture-in-picture window (true) or closes it (false); each element reports `pictureInPicture` and the result `pictureInPictureWindow` (the small window's id, for `--window`). |
| `element` | `selector`, `index?`, `action` | Opens or closes a dialog or popover of a component page as the DOM's methods do: `show`, `showModal`, `close` (dialog); `showPopover`, `hidePopover` (an element with the `popover` attribute). The element needs an `id`. Result `{selector, action, done, open}`: `done` is false when nothing changed (already in that state, or a `beforetoggle` handler cancelled showing); `open` is the dialog's `open` attribute or whether the popover shows. A modal dialog answers Escape (the `press` verb) with `cancel`, then `close`. `invalid` for the wrong kind of element. See `events.md`. |
| `displays` | | `{displays: [{id, name, primary, scale, bounds, workArea}]}`, rectangles in screen pixels; empty where the window system gives no screen layout (Wayland). A headless app takes them from `ONEAPP_DISPLAYS`. |
| `gpu_simulate_loss` | `window?` | Marks the window's GPU device lost (as a driver reset would) and runs the app so the window's next frame fails on the GPU. Result `{before, after}`, each `{presenter, reason, detail?}`: after, the window is on the `cpu` presenter with reason `GpuFailed` and keeps drawing. The device is shared, so every window of the app falls back as it next draws. `unavailable` when the window is already on the CPU presenter (the message names why), and where the backend cannot show CPU pixels the loss ends the app as a real one would (`docs/shell.md`). |
| `quit` | | Asks the app to quit; the reply is sent first |
| `menu_bar` | `path?` (titles joined by ` > `) | macOS, Windows, and headless apps (the tray only; see `docs/shell.md`). No `path`: every menu and item as JSON (`title`, `enabled`, `key`, `checked`, `items`), and `tray` (`visible`, window `frame`, `items`) when the app has a tray item. With `path` (`Shell Demo > Quit Shell Demo`, `tray > Open dialog`): chooses that item as a click would. An item that quits the app ends the connection before it replies (the CLI prints `{"closed":true}`) |
| `native_dialog` | `action` (`status`, `cancel`, `accept`), `paths?`, `index?` | macOS: whether a native file dialog is open, and presses its Cancel or Open/Save button. Headless apps (this is also how a page's file input is answered): `status` returns `{open, dialogs: [{kind: open-files\|open-folder\|save, title, folder, suggestedName, multiple, filters}]}`; `accept` answers the oldest dialog (or `index`) with `paths` (existing files or folders, one unless the dialog is `multiple`; for a save dialog a path in an existing folder), `cancel` answers it as the user's cancel. An impossible answer is `invalid_argument` and the dialog stays open; no dialog is `no_match` |
| `notifications` | `action` (`list`, `click`, `close`), `id?`, `button?` | Headless apps. `list` (default) returns `{notifications: [{id, title, body, icon, clickable, buttons}]}` of what `Shell.NotifyAsync` was given (the same `Id` replaces). `click` presses the newest notification (or `id`), or its button by index or label: the callbacks run and `NotificationActivated` is raised, as for a click on a desktop. `close` dismisses it |
| `opened_urls` | `clear?` | `{urls: [...]}`: the addresses the app asked to open (`AppHost.OpenUrl`, followed links) that `AppOptions.UrlOpener` or a headless app's stand-ins received instead of the desktop, oldest first; `clear` empties the list afterwards. See `docs/links.md` |
| `url_open` | `url` | `{posted, schemes}`: delivers a link as if the system had opened it (`AppHost.UrlOpened`); `posted` is false when the text was dropped (no scheme, control character, too long). See [integration.md](integration.md). |
| `lifecycle` | `state?` (`paused`, `resumed`, `low_memory`, `session_ending`) | `{foreground}`: raises `AppHost.LifecycleChanged`. |
| `taskbar_status` | `state?` (`none`, `indeterminate`, `normal`, `error`, `paused`), `fraction?`, `badge?`, `window?` | `{available, state, fraction, badge}`: reads and sets the taskbar button's progress and badge (remembered in a headless app, shown on the desktop otherwise). |
| `permission` | `permission` (`camera`, `microphone`, `notifications`, `location`), `status?` (`granted`, `not_determined`, `denied`, `restricted`, `unavailable`) | `{permission, status}`: what a headless app is answered when it asks; `unavailable` on a real desktop. |
| `autostart` | `action?` (`status`, `enable`, `disable`) | `{state}`: login start of a headless app (remembered only; a real desktop's entries are never touched by the harness). |
| `press_hotkey` | `id` | macOS, Windows and headless apps. Sends the system's own "hotkey pressed" event for a hotkey the app bound, so the registration and handler run without a keyboard |
| `component` | `path?`, `window?` | A window that shows OneUI components (see `components.md`): the mounted tree with each component's state, or one state value by path (`TodoApp/Items`). |

## The `oneapp` tool

```
oneapp run <project|dir> [--headless] [--detach] [--tcp] [--timeout SECONDS] [-- app args]
oneapp apps | tools
oneapp call <verb> [json]
oneapp query <selector> [--limit N]           (all of these take --window <id|main|focused>)
oneapp click <selector> [--index N] [--button b]      oneapp click --at X,Y      oneapp hover …
oneapp type <text> [--into <selector>] [--clear]
oneapp press <keys>
oneapp capture [--selector S] [--source auto|window|gpu|raster] [--out FILE]
oneapp export-pdf [--selector S] [--out FILE] [--page a4|letter] [--margin PX] [--untagged] [--no-print-styles] [--title T]
oneapp wait <selector> [--until U] [--text T] [--contains T] [--timeout MS]     oneapp wait --ms N
oneapp mcp                                    stdio MCP bridge for tools that speak MCP
```

`run` starts `dotnet run -c Debug` with the listener on and prints `{"pid","launcherPid","address","info"}` once it listens, then relays the app's output to stderr until it exits (`--detach` prints and returns; the app's output goes to the `log` file named in the result; stop it with `oneapp call quit`). Other commands take `--app <info file | unix:PATH | tcp:127.0.0.1:PORT>`; without it they use `ONEAPP_HARNESS_INFO`, then the only running app. Output is the verb's JSON. Exit codes: 0 done, 1 the app reported an error (or the launched app failed), 2 bad usage, 3 no app or no connection. `capture` writes `./capture.png` unless `--out` is given, `export-pdf` writes `./export.pdf`. Tools that speak MCP over stdio run `oneapp mcp`.

Run apps under a headless backend (`--headless`) or a session of your own; the tool does nothing to keep an app off the desktop it is started from.

The server reports the OneApp assembly's version (`major.minor.patch`) as its MCP server version.

## Known limits

- Resizing lays the page out again in place: typed values, focus, listeners and scroll positions stay.
- The page keeps text set by a listener (`SetTextContent`) beside its document. `query` and `page_text` read the current text; `a11y` patches names and text of elements that hold a single text node and text controls' values, and nothing else yet.
- Selectors are OneHtml's: no `:hover` or `:focus` matching; use the `hovered` and `focused` fields.
