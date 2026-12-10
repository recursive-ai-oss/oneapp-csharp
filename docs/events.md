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
| Drag and drop | `drag`, `dragstart`, `dragend`, `dragenter`, `dragleave`, `dragover`, `drop` | within the page: a press-and-move on a `draggable="true"` element, on selected text, on a link or an image. `dragstart` sets the `DataTransfer` and `effectAllowed`; `dragenter` and `dragover` must be cancelled to accept and set `dropEffect`; `drop` reads the data. Files dragged in from other apps are not delivered yet | the real events; handlers' `dropEffect` and `effectAllowed` reach the browser |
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
