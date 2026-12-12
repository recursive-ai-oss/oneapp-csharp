# DOM events in components

A template binds any event of the set below with `on:<type>`; the handler takes the payload class for its type (a wrong parameter type or an unknown event is a build error). OneUI's `docs/events.md` has the table of types, payload classes and fields. This page says what each backend raises.

| Group | Types | Native window | Browser |
|---|---|---|---|
| Mouse | `click`, `dblclick`, `auxclick`, `contextmenu`, `mousedown`, `mouseup`, `mousemove`, `mouseenter`, `mouseleave`, `mouseover`, `mouseout` | all fields: `button`, `buttons`, `detail` (click count), client/page/screen/offset position, `relatedTarget`, modifiers | the real event's fields |
| Pointer | `pointerdown`, `pointerup`, `pointermove`, `pointerover`, `pointerout`, `pointerenter`, `pointerleave`, `pointercancel`, `gotpointercapture`, `lostpointercapture` | `pointerType` `mouse`, `touch` or `pen`, `pointerId`, `isPrimary`, `pressure` (a pen reports its own, a finger the screen's, a mouse 0.5 while a button is down), contact size; pen tilt only where the platform reports it (not yet) | the real event's fields, including tilt and twist |
| Wheel | `wheel` | modifiers, `deltaX/Y/Z` in pixels, `deltaMode`; Shift+wheel scrolls sideways when the wheel is vertical, as in a browser; `wheel` is cancelable so Ctrl+wheel can be taken for the app's own zoom | the real event's fields |
| Keyboard | `keydown`, `keyup`, `keypress` | `key`, `code`, `repeat`, `isComposing`, `location`, modifiers | the real event's fields |
| Input | `beforeinput`, `input`, `change` | `beforeinput` is cancelable and runs before every edit with its `inputType` (`insertText`, `insertFromPaste`, `deleteContentBackward`, `insertCompositionText`, `historyUndo`…) and `data`; cancelling it stops the edit | the real event's fields |
| Composition | `compositionstart`, `compositionupdate`, `compositionend` | from the platform's input method; `data` is the text: the pre-edit in `compositionupdate`, and the committed string in the last `compositionupdate` and in `compositionend` (empty when the composition was cancelled), with one `beforeinput` and one `input` (`isComposing` true) for it, however the system splits the cleared pre-edit and the commit between turns | the real event's fields |
| Clipboard | `copy`, `cut`, `paste` | `clipboardData` holds the clipboard's formats and files. On `paste`: `text/plain`, `text/html`, files and a copied picture (a file named `image.png` of type `image/png`) from the system clipboard, whoever copied them, plus the custom formats this app has put there (a system clipboard cannot be asked which formats it holds, so other programs' custom formats are not listed). A handler that calls `PreventDefault` replaces the paste with its own insert. On `copy` and `cut` a handler that calls `PreventDefault` and `SetData`s any formats (`text/plain`, `text/html`, a media type such as `application/x-notes-item`, …) or adds files that have a local path, or an `image/png` file whose bytes it supplies (the clipboard's picture), decides what is copied: they all go on the system clipboard together, so another program pastes the richest one it understands. Custom format names must look like `type/subtype`; others are dropped. Wayland hands a program another program's clipboard only while its window has the keyboard focus | `getData` for every type the browser offers, and the files' names, types and sizes (a file's bytes are not readable inside the event) |
| Touch | `touchstart`, `touchmove`, `touchend`, `touchcancel` | from touch input; `touches`, `targetTouches`, `changedTouches` with position, radius and force | the real event's fields |
| Drag and drop | `drag`, `dragstart`, `dragend`, `dragenter`, `dragleave`, `dragover`, `drop` | within the page: a press-and-move on a `draggable="true"` element, on selected text, on a link or an image. `dragstart` sets the `DataTransfer` and `effectAllowed`; `dragenter` and `dragover` must be cancelled to accept and set `dropEffect`; `drop` reads the data. Drags from and to other programs: see [Drag and drop with other programs](#drag-and-drop-with-other-programs) | the real events; handlers' `dropEffect` and `effectAllowed` reach the browser |
| Selection | `selectionchange`, `select`, `selectstart` | `selectionchange` when page text or a field's selection changes, delivered to every component that listens (the document has no handler of its own in a template) | `selectionchange` is listened for on the document |

## Element events

OneUI's element events (`cancel`, `close`, `beforetoggle`, `toggle`, `invalid`, `scrollend`, `slotchange`, `formdata`, `fullscreenchange`, `fullscreenerror`, `beforematch`, `cuechange`, `contextlost`, `contextrestored`, and the picture-in-picture pair) are the browser's own in the bridge. Natively:

| Event | Raised |
|---|---|
| `toggle` on `details` | After a click or Enter or Space on the first `summary` opens or closes it (the page does that, as the click's default action), or after a component changes `open`. Raised once the change is applied, not inside it. Not raised when a click handler cancelled the click. |
| `beforetoggle`, `toggle` on a popover | When a `button` with `popovertarget` is clicked (`popovertargetaction` `show`, `hide` or `toggle`), on Escape (the newest popover that is not `manual`), on a click outside every open non-`manual` popover, or from `AppWindow.SetPopover` or `ElementRef.ShowPopover`. Showing an auto popover hides the other auto popovers that do not contain it. `beforetoggle` is cancelable only when showing; a cancelled one leaves the popover closed. |
| `cancel`, `close` on `dialog` | `AppWindow.ShowModalDialog(id)` makes a dialog a close-request target. Escape raises `cancel` (cancelable: `PreventDefault` keeps it open), then removes `open` and raises `close`. `ShowDialog` opens it without that (as `show()`); `CloseDialog` closes it and raises `close` only. A component opens a modal with `ElementRef.ShowModal()` (the window call and the harness verb `element` do the same): focus moves to the first `autofocus` element or the first one Tab reaches, and returns to the element that had it when the dialog closes. `ElementRef.Close(value)` sets `returnValue` before `close`. The `closedby` attribute decides what Escape (a close request) does, as in the HTML Standard and Chrome: a non-modal dialog (`show()`) with `closedby="closerequest"` or `"any"` gets `cancel` and closes, the newest first, and one without it stays open; a modal dialog with `closedby="none"` ignores Escape. An open modal dialog or auto popover takes the Escape first, then the non-modal dialogs. The engine keeps this order (OneRender's close stack); the back button on a phone is a close request too. The same page behaves alike in the browser, where the DOM does it (`tools/web/run-close-request.mjs`). Commands from a commit run once it is settled, so a `beforetoggle` handler can cancel a `ShowPopover`; in the browser bridge they run at the end of the commit and the event is delivered after it, so it cannot be cancelled there. |
| `invalid`, `scrollend`, `cancel` on a file input, `fullscreenchange` on a media element | Raised by the engine. |
| `enterpictureinpicture`, `leavepictureinpicture` | See `media.md`. |

Not raised natively yet, because the engine does not run the behaviour behind them: `slotchange` (no shadow tree to slot into), `formdata` (no form submission step the host can hook), `beforematch` (no hidden-until-found), `cuechange` (no text tracks), `contextlost` and `contextrestored` (a canvas here is not lost), and `toggle` events carry no `oldState` and `newState`.

## Harness

**Forms.** `AppWindow.FormSubmitted` is raised when a form is submitted and no `submit` listener cancelled it, after the page's `formdata` event, with the entries (`FormSubmission`). The page sends nothing; the app does. **Modal dialogs** make the rest of the page inert while open, and a `#fragment` that points into `hidden="until-found"` content reveals it (`beforematch`).

The harness drives the same input a person gives:

- `wheel` takes `modifiers` (`Shift`, `Ctrl+Shift`…), held during the turn.
- `pen` makes contact at an element or point with a `pressure`, optionally strokes by `dx`, `dy`, and lifts: the page sees pointer events of type `pen`.
- `compose` shows an input method's `preedit` in the focused field and, with `commit`, commits the text.
- `element` (`selector`, `action`: `show`, `showModal`, `close`, `showPopover`, `hidePopover`) opens and closes a dialog or popover as the DOM methods do; press Escape with `press`.
- `drag` (with `selector` and `toSelector`) drags a `draggable` element onto another; `tap`, `click`, `press`, `type` and `clipboard` are as before. `clipboard` sets the text, HTML and files a following Ctrl+V pastes.

## Window and document

`<window on:type="Handler" />` and `<document on:type="Handler" />` listen on the page's window and document (see OneUI's `docs/events.md`). The native host and the browser bridge raise them like this:

| Event | Native window | Browser |
|---|---|---|
| `resize` (`ResizeEvent`: `InnerWidth`, `InnerHeight`, CSS pixels) | once when the viewport's size changed (a window resize, a zoom step, a keyboard coming up); not for a repaint or a change of scale alone, and not at load | the real `resize` |
| `visibilitychange` (`VisibilityChangeEvent.Hidden`), on the document, bubbling to the window | the window is minimized or hidden (`AppWindow.Hide`), and when it comes back. A window covered by another, or on another workspace, is not reported: no window system tells a program that portably | the real event (another tab comes forward, the window is minimized) |
| `pageshow`, `pagehide` | `pageshow` once after the first layout; both again when `AppWindow.Hide` and `Show` take the window off the screen and back | the real events |
| `beforeprint`, `afterprint` | around every print the person accepted (`AppWindow.PrintAsync`, Ctrl+P, the `print` verb); `afterprint` follows however the job ended | the real events (the browser's own print) |
| `online`, `offline` | when the system says the network came or went (`NetworkChange`); watched only once a component listens. Platforms with no such notice (phones, sandboxes) never raise them | the real events |
| `languagechange` | not raised by the system, because no portable notice exists; `AppHost.NotifyLanguageChanged()` raises it when the app knows | the real event |
| `fullscreenchange` (on the document) | the window enters or leaves fullscreen, by `AppWindow.Fullscreen`, the window system or an element's request | the real event |
| `fullscreenerror` | never raised: a window system gives no refusal notice | the real event |
| `keydown`, `keyup`, `paste`, `pointerup` and every other type of the table above | after the focused element's own handlers (and the root elements', with nothing focused), the document hears it, then the window; `StopPropagation` stops it there and `PreventDefault` is honored | the real event bubbling to the window |

Each component that listens gets its own call; a handler that changes state is committed as for any event. A browser path element's listeners on the window and document go away with the element.

## Notes

- Pressing on a `draggable` element starts a drag, not a text selection, as in a browser. Dragging selected text or a link starts a drag too; hold Shift to select instead.
- The pointer events of a finger are followed by `touch*` events, and a drag that starts cancels the pointer (`pointercancel`), as in the specifications: UI Events, Pointer Events, Touch Events, Input Events, the Clipboard API and the HTML drag-and-drop model.

## Drag and drop with other programs

Files, text, HTML and links dragged from another program raise `dragenter`, `dragover`, `dragleave` and `drop` on the element under the pointer, and a `draggable` element, selection, link or image dragged past the window's edge becomes the system's drag. Both follow the HTML drag-and-drop model: the element under the pointer gets `dragenter` (if no handler cancels it the body gets one), `dragover` follows on every move, `dragleave` on the element left, and `drop` when the user releases over an element whose `dragover` was cancelled.

**Into the page** (native windows, Linux, Windows and macOS; the browser has its own):
- `dragover` must be cancelled to accept, as in a browser. The `dropEffect` the handler sets (`copy`, `move`, `link`) is the action the system is told, if the source allows it; otherwise, and for an uncancelled `dragover`, the drag is refused and the system shows its "no drop" cursor. With no handler's say the effect follows the keys held (Shift move, Ctrl copy, Alt link) and then copy, move, link.
- `DataTransfer.Types` lists what is on offer and includes `Files` for a drag of files, so a page can decide in `dragover`. The files, text, HTML and links are readable at `drop`: `Files` (name, media type from the extension, size, and `Open()` for the content), `GetData("text/plain")`, `"text/html"` and `"text/uri-list"` (links). A drag of files carries no `text/plain`. During `dragover` the first events may list `Files` as a stand-in entry with an empty name until the system has said what it holds.
- A `drop` that no handler cancels does nothing, except that dropped `text/plain` is inserted into a text field or `contenteditable` element under the pointer (those accept a text drag without any handler, as in a browser). The window never opens a dropped file or navigates. The drag then ends refused, unless the app listens to `AppWindow.FilesDropped`.
- The drag runs through the page engine's own drag session, so listeners added to the page itself (`InteractivePage.Events`, below the component handlers) see the same `DragEvent` with a `DataTransfer` whose `Files` are real (`DataTransferFile.Open()` reads them, `Handle` is the path). A drag over the window waits for the system to hand over what it holds before the page's first `dragenter`; a source that gives its data only at the drop sees `Files` as a nameless stand-in until then, and the page's drag starts again at the drop.
- `AppWindow.FilesDropped` (`Action<IReadOnlyList<string>>`) gives the absolute paths of dropped files and folders the page did not take. Listening makes the window accept a file drag anywhere over it, so an app that only wants files needs no markup. `AppWindow.SetAcceptDrops(false)` turns all of it off, and `CanAcceptDrops` says whether the system allows it. On Windows the UI thread must be a single-threaded apartment (`[STAThread]` on `Main`), or the window takes no drops.
- An HTML window made from a string, with no component tree, gets the events at its own listeners without a `DataTransfer`; use `FilesDropped` there.

**Out of the page:** a drag the page started (its `dragstart` ran and was not cancelled) that reaches the window's edge hands over to the system with what the `dragstart` handlers put in the `DataTransfer`: `text/plain` as text, `text/html` as HTML, `text/uri-list` as files (`file:` addresses) and links, any other format as data of that type, and `effectAllowed` as the permitted actions. A page names files to hand to another program with `setData("text/uri-list", "file:///path/to/file")`. When the other program takes or refuses the drag, the page gets `dragend` with `dropEffect` set to the action taken (`none` when cancelled or refused). The system's drag shows no drag image yet, and a `move` does not remove a dragged text selection from its source.

**In the browser** the page's own drag events carry the real `DataTransfer`. Dropped files are read by the bridge before the handlers run, so `File.Open()` works inside the `drop` handler (files over 64 MB are described but not readable); because that read is asynchronous, a page that listens for `drop` takes the files itself, the browser never opens them, and `stopPropagation` on such a drop arrives too late to count. Before the drop `Types` lists `Files` with a stand-in entry, as natively.

The harness has `os_drop` and `os_drag_out` to try all of this headlessly; `samples/Drops` is a small app with a drop zone and a draggable item.

## Form controls that need the system

- **File input.** Activating `<input type="file">` (click, Space or Enter) opens the system's file chooser through `AppShell.OpenFilesAsync`, so it is the portal's chooser on Linux, the Open dialog on Windows and the open panel on macOS, with the window as parent. `multiple` allows several files. `webkitdirectory` opens the folder chooser (`AppShell.OpenFolderAsync`; the photo and document picker's folder mode on a phone) and every file below the folder, symbolic links not followed, fills the input, each with `File.webkitRelativePath` set to `folder/sub/file` (the folder's own name first, `/` separated); `AppWindow.GetInputFiles` gives it as `AppFile.RelativePath`, and form submission uses it as the part's file name. `accept` becomes a filter: extensions (`.png`), media types (`image/png`) and families (`image/*`) are turned into globs for the types the window knows, and "All files" stays one choice away. The chosen files fill the input (`File.name`, `size`, `type` from the extension), then `input` and `change` fire; closing the chooser without a choice fires `cancel`. If the system has no chooser (a Linux session with no portal) the page sees a cancelled chooser. On a phone there is none and the control reports the request as unavailable.
- **Colour inputs** open the system's colour dialog on Windows and macOS (the chosen colour fires `input` and `change`; cancelling changes nothing). On Linux, where no portal offers one, and in the headless backend the engine's own popup shows. **Date and time inputs** always show the engine's own popup, since no system gives an app a date picker it can place.
- **Headless runs** answer the chooser with the `native_dialog` verb: `status` lists the open chooser with its `multiple` flag and filters, `accept` with `paths` chooses, `cancel` closes it.
- Choose in code with `InteractivePage.ChooseFiles`, `ChooseColor` and `ChooseDateTime`; read with `GetFiles`.

`samples/Forms` has a file input, a colour and a date input, a drop zone and a text field whose copy and paste carry HTML.

## Fullscreen from a component

`ElementRef.RequestFullscreen()` takes the whole window (there is no browser around the element to hold it) and the element hears a bubbling `fullscreenchange` when the window has gone fullscreen, `fullscreenerror` when it cannot. `ExitFullscreen()` leaves it. In the browser the element is fullscreened by the browser.
