# Accessibility on Linux (AT-SPI)

A running app offers its windows to screen readers (Orca) and other assistive technology on the desktop's accessibility bus. What it offers is the accessibility tree OneHtml computes for each page (roles, names, descriptions and states from WAI-ARIA, HTML-AAM and the accessible-name algorithm), exported as AT-SPI2 objects. Windows and Cocoa get their own bridges later; today the bridge exists on Linux only.

## Switching it

```csharp
new AppOptions(html) { Accessibility = AccessibilityMode.Auto }   // the default
```

| Mode | What the app does |
|---|---|
| `Auto` | Looks for the accessibility bus at start. Registers when the desktop says assistive technology is wanted (`org.a11y.Status` `IsEnabled` or `ScreenReaderEnabled` is true), and registers later when that turns true. Until then it holds one idle session-bus socket and does no work. |
| `On` | Registers whenever an accessibility bus exists. |
| `Off` | Never connects. |

`AppHost.AccessibilityStatus` says where the bridge is: `Off`, `Waiting` (`Auto`, not asked yet), `Active`, or `Unavailable` with an `AccessibilityReason` and a sentence naming the cause: `NoSessionBus`, `NoAccessibilityBus` (the session bus has no `org.a11y.Bus`), `ConnectionFailed` (the bus or the registry refused), `ConnectionLost`, `UnsupportedPlatform`. `AccessibilityStatusChanged` fires on the UI thread when it changes. A bridge that cannot run never affects the app. The harness `status` verb reports the same under `accessibility`.

## What is exported

- **Application** (`/org/a11y/atspi/accessible/root`, role application, interface `Application`), registered through `org.a11y.atspi.Socket.Embed`; its children are the open windows.
- **Windows**: a frame (a dialog for a window with a parent, a popup menu for a menu), with state `active` while it has focus. Its child is the page's document (`document web`), then the page's tree. Ignored nodes (hidden, presentational, uninteresting generics) are left out and their children take their place.
- **Elements and text**, with the WAI-ARIA role mapped to the AT-SPI role (button, heading, link, entry, check box, slider, list, table, landmark, and so on; generic containers are `section`, text is `static`). Text that a parent already carries as its name (a button's label) is not repeated as a child.
- Interfaces: `Accessible` and `Component` on everything; `Action` (one action: `click`, `jump` for links) on buttons, links, checkboxes, radios, switches, tabs, menu items, options and tree items that are not disabled; `Text` on text fields and static text; `EditableText` on text fields that are not read-only; `Value` on sliders, spin buttons, progress bars and meters (read-only); the registry-side `Cache`.
- States: enabled, sensitive, showing, visible, focusable, focused, checked/checkable/indeterminate, pressed, expanded/collapsed, selected, required, invalid entry, read-only, editable, single/multi line, modal, busy, has popup, horizontal/vertical, active (windows).
- Extents come from the page's layout in device pixels, in window coordinates (screen coordinates add the window position the platform reports, which a Wayland compositor does not give; parent coordinates are relative to the parent).

## Events

Compared after each change the page shows (and after window, focus and input events), so a state change anywhere is found even when the app changed it from its own code:

`StateChanged` (focused, active, checked, sensitive, expanded, showing, …), the legacy `Focus:Focus`, `Window:Create`/`Destroy`/`Activate`/`Deactivate`, `ChildrenChanged` (add and remove, with the child's reference), `PropertyChange` (`accessible-name`, `accessible-description`, `accessible-role`, `accessible-value`), `TextChanged` (insert and delete, with the text), `TextCaretMoved` and `TextSelectionChanged` for the focused text field. An idle app sends nothing and does no work.

The tree is rebuilt in full when something changed and the two pictures are compared, so only the differences are announced; the cost is one accessibility-tree build per visible change, and only while the bridge is active.

## Doing things

Assistive technology acts through the page's own input, never around it:

- `Action.DoAction` moves the pointer onto the element's centre and presses and releases the primary button, so hover and active states, `pointerdown`/`click` listeners and default actions run. An element that is off screen or covered gets the DOM's `click()` instead.
- `Component.GrabFocus` is the DOM's `focus()`.
- `EditableText` focuses the field, selects all and types the new text (Backspace for an empty one); `InsertText` and `DeleteText` compute the new text the same way and put the caret back. Cut, copy and paste are refused: the clipboard belongs to the person.
- `SetCaretOffset` and the selection calls set the field's selection.
- `Value` is read-only; moving a slider is keyboard and pointer input.

Messages from the bus are checked against the interface signatures; a malformed call gets `InvalidArgs`, a call to an object that has gone gets `UnknownObject`.

## Trying it

Start a private session bus with `at-spi-bus-launcher` and `at-spi2-registryd`, set `org.a11y.Status.IsEnabled` to true, run an app, and walk it with any AT-SPI client (Orca, `Atspi` from Python's `gi`, Accerciser). The tests in `tests/OneApp.Tests/AccessibilityBridgeTests.cs` use a fake registry and a hand-written client on private `dbus-daemon`s.

## Limits

- No relations (`labelled-by`, `controls`), no tables interfaces (`Table`, `TableCell`), no `Selection`, `Hypertext` or `Image` interface yet.
- Live regions (`aria-live`) are not announced as `Announcement` events.
- Text attributes (fonts, colours) are not reported.
- Child lists of windows with a very large number of elements are rebuilt in full for each change; OneHtml's incremental tree update will replace that when the page exposes its change feed.
