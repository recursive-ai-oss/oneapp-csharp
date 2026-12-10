# DOM events in components

A template binds any event of the set below with `on:<type>`; the handler takes the payload class for its type (a wrong parameter type or an unknown event is a build error). OneUI's `docs/events.md` has the table of types, payload classes and fields. This page says what each backend raises.

| Group | Types | Native window | Browser |
|---|---|---|---|
| Mouse | `click`, `dblclick`, `auxclick`, `contextmenu`, `mousedown`, `mouseup`, `mousemove`, `mouseenter`, `mouseleave`, `mouseover`, `mouseout` | all fields: `button`, `buttons`, `detail` (click count), client/page/screen/offset position, `relatedTarget`, modifiers | the real event's fields |
| Pointer | `pointerdown`, `pointerup`, `pointermove`, `pointerover`, `pointerout`, `pointerenter`, `pointerleave`, `pointercancel`, `gotpointercapture`, `lostpointercapture` | `pointerType` `mouse`, `touch` or `pen`, `pointerId`, `isPrimary`, `pressure` (a pen reports its own, a finger the screen's, a mouse 0.5 while a button is down), contact size; pen tilt only where the platform reports it (not yet) | the real event's fields, including tilt and twist |
| Wheel | `wheel` | modifiers, `deltaX/Y/Z` in pixels, `deltaMode`; Shift+wheel scrolls sideways when the wheel is vertical, as in a browser; `wheel` is cancelable so Ctrl+wheel can be taken for the app's own zoom | the real event's fields |
| Keyboard | `keydown`, `keyup`, `keypress` | `key`, `code`, `repeat`, `isComposing`, `location`, modifiers | the real event's fields |
| Input | `beforeinput`, `input`, `change` | `beforeinput` is cancelable and runs before every edit with its `inputType` (`insertText`, `insertFromPaste`, `deleteContentBackward`, `insertCompositionText`, `historyUndo`…) and `data`; cancelling it stops the edit | the real event's fields |
| Composition | `compositionstart`, `compositionupdate`, `compositionend` | from the platform's input method; `data` is the text | the real event's fields |
| Clipboard | `copy`, `cut`, `paste` | `clipboardData` holds `text/plain`. On `paste` it is the clipboard's text; a handler that calls `PreventDefault` replaces the paste with its own insert. On `copy` and `cut` a handler that calls `PreventDefault` and `SetData("text/plain", …)` puts its own text on the clipboard. Only plain text: no `text/html` or files yet | `getData` for every type the browser offers, and the files' names, types and sizes (a file's bytes are not readable inside the event) |
| Touch | `touchstart`, `touchmove`, `touchend`, `touchcancel` | from touch input; `touches`, `targetTouches`, `changedTouches` with position, radius and force | the real event's fields |
| Drag and drop | `drag`, `dragstart`, `dragend`, `dragenter`, `dragleave`, `dragover`, `drop` | within the page: a press-and-move on a `draggable="true"` element, on selected text, on a link or an image. `dragstart` sets the `DataTransfer` and `effectAllowed`; `dragenter` and `dragover` must be cancelled to accept and set `dropEffect`; `drop` reads the data. Drags from and to other programs: see [Drag and drop with other programs](#drag-and-drop-with-other-programs) | the real events; handlers' `dropEffect` and `effectAllowed` reach the browser |
| Selection | `selectionchange`, `select`, `selectstart` | `selectionchange` when page text or a field's selection changes, delivered to every component that listens (the document has no handler of its own in a template) | `selectionchange` is listened for on the document |

## Harness

The harness drives the same input a person gives:

- `wheel` takes `modifiers` (`Shift`, `Ctrl+Shift`…), held during the turn.
- `pen` makes contact at an element or point with a `pressure`, optionally strokes by `dx`, `dy`, and lifts: the page sees pointer events of type `pen`.
- `compose` shows an input method's `preedit` in the focused field and, with `commit`, commits the text.
- `drag` (with `selector` and `toSelector`) drags a `draggable` element onto another; `tap`, `click`, `press`, `type` and `clipboard` are as before. `clipboard` sets the text a following Ctrl+V pastes.

## Notes

- Pressing on a `draggable` element starts a drag, not a text selection, as in a browser. Dragging selected text or a link starts a drag too; hold Shift to select instead.
- The pointer events of a finger are followed by `touch*` events, and a drag that starts cancels the pointer (`pointercancel`), as in the specifications: UI Events, Pointer Events, Touch Events, Input Events, the Clipboard API and the HTML drag-and-drop model.

## Drag and drop with other programs

Files, text, HTML and links dragged from another program raise `dragenter`, `dragover`, `dragleave` and `drop` on the element under the pointer, and a `draggable` element, selection, link or image dragged past the window's edge becomes the system's drag. Both follow the HTML drag-and-drop model: the element under the pointer gets `dragenter` (if no handler cancels it the body gets one), `dragover` follows on every move, `dragleave` on the element left, and `drop` when the user releases over an element whose `dragover` was cancelled.

**Into the page** (native windows, Linux, Windows and macOS; the browser has its own):
- `dragover` must be cancelled to accept, as in a browser. The `dropEffect` the handler sets (`copy`, `move`, `link`) is the action the system is told, if the source allows it; otherwise, and for an uncancelled `dragover`, the drag is refused and the system shows its "no drop" cursor. With no handler's say the effect follows the keys held (Shift move, Ctrl copy, Alt link) and then copy, move, link.
- `DataTransfer.Types` lists what is on offer and includes `Files` for a drag of files, so a page can decide in `dragover`. The files, text, HTML and links are readable at `drop`: `Files` (name, media type from the extension, size, and `Open()` for the content), `GetData("text/plain")`, `"text/html"` and `"text/uri-list"` (links). A drag of files carries no `text/plain`. During `dragover` the first events may list `Files` as a stand-in entry with an empty name until the system has said what it holds.
- A `drop` that no handler cancels does nothing: the window never opens the file or navigates. The drag then ends refused, unless the app listens to `AppWindow.FilesDropped`.
- `AppWindow.FilesDropped` (`Action<IReadOnlyList<string>>`) gives the absolute paths of dropped files and folders the page did not take. Listening makes the window accept a file drag anywhere over it, so an app that only wants files needs no markup. `AppWindow.SetAcceptDrops(false)` turns all of it off, and `CanAcceptDrops` says whether the system allows it. On Windows the UI thread must be a single-threaded apartment (`[STAThread]` on `Main`), or the window takes no drops.
- An HTML window made from a string, with no component tree, gets the events at its own listeners without a `DataTransfer`; use `FilesDropped` there.

**Out of the page:** a drag the page started (its `dragstart` ran and was not cancelled) that reaches the window's edge hands over to the system with what the `dragstart` handlers put in the `DataTransfer`: `text/plain` as text, `text/html` as HTML, `text/uri-list` as files (`file:` addresses) and links, any other format as data of that type, and `effectAllowed` as the permitted actions. A page names files to hand to another program with `setData("text/uri-list", "file:///path/to/file")`. When the other program takes or refuses the drag, the page gets `dragend` with `dropEffect` set to the action taken (`none` when cancelled or refused). The system's drag shows no drag image yet, and a `move` does not remove a dragged text selection from its source.

**In the browser** the page's own drag events carry the real `DataTransfer`. Dropped files are read by the bridge before the handlers run, so `File.Open()` works inside the `drop` handler (files over 64 MB are described but not readable); because that read is asynchronous, a page that listens for `drop` takes the files itself, the browser never opens them, and `stopPropagation` on such a drop arrives too late to count. Before the drop `Types` lists `Files` with a stand-in entry, as natively.

The harness has `os_drop` and `os_drag_out` to try all of this headlessly; `samples/Drops` is a small app with a drop zone and a draggable item.
