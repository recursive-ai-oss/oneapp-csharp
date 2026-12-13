# Accessibility (AT-SPI, NSAccessibility, UI Automation, UIAccessibility, Android)

A running app offers its windows to screen readers and other assistive technology through each platform's own accessibility service: AT-SPI on Linux (Orca), NSAccessibility on macOS (VoiceOver), UI Automation on Windows (Narrator, NVDA), UIAccessibility on iOS and iPadOS (VoiceOver, XCUITest) and an accessibility node provider on Android (TalkBack, `uiautomator`). What it offers is the accessibility tree OneHtml computes for each page (roles, names, descriptions and states from WAI-ARIA, HTML-AAM and the accessible-name algorithm). This page starts with AT-SPI, where the tree is exported as AT-SPI2 objects on the accessibility bus; the other four are at the end.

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
- **Scroll buttons and scroll markers** (CSS Overflow 5) of a container are objects beside it, siblings of the container in its parent's list, as a browser's tree lists them: with `scroll-marker-group: before` the marker group, then the buttons, then the container; with `after` the buttons, the container, then the group. The container holds only its own content (with `tabs`, only the current origin, as a `panel`). With `tabs` the group is a `page tab list` of `page tab`s, the marker whose section is in view selected (the tab list announces a selection change as the container scrolls); by default (`links`) it is a `landmark` (navigation) of `link`s. A button is a `push button`, disabled where the container cannot scroll that way; buttons and tabs have the `click` action, which scrolls a page or brings the section into view. The objects follow the scroll position at every look. The harness's `a11y` verb lists the same parts, with `selected`, `disabled`, `tabbable` and `focused`.
- **The find bar**, while it is open, is a `landmark` (search) named "Find in page" beside the document, holding an `entry` (its text, editable, focused while the keyboard is in it), a `status bar` that is a polite live region with the count ("2 of 9", "No results") and three `push button`s (Previous match, Next match, Close find bar) with the `click` action. The same objects reach UI Automation and NSAccessibility.
- Interfaces: see the table below.
- States: enabled, sensitive, showing, visible, focusable, focused, checked/checkable/indeterminate, pressed, expanded/collapsed, selected, required, invalid entry, read-only, editable, single/multi line, modal, busy, has popup, horizontal/vertical, active (windows).
- Extents come from the page's layout in device pixels, in window coordinates (screen coordinates add the window position the platform reports, which a Wayland compositor does not give; parent coordinates are relative to the parent).

## Interfaces

| Interface | Where | What it answers |
|---|---|---|
| `Accessible` | everything | name, description, role, states, children, parent, index, attributes, `GetRelationSet` |
| `Application`, `Cache` | the application object | toolkit name, version, id; the whole tree in one `GetItems` |
| `Component` | everything | extents, position, size, hit test (`GetAccessibleAtPoint`), `GrabFocus`; moving or resizing is refused |
| `Action` | buttons, links, checkboxes, radios, switches, tabs, menu items, options, tree items, combo boxes that are not disabled | one action: `click` (`jump` for links) |
| `Text` | text fields, `contenteditable` elements, static text, and any container that holds links | text, caret, selection, word and line granularities, extents, **attribute runs** |
| `EditableText` | text fields and `contenteditable` elements that are not read-only | set, insert, delete, copy, cut and paste text |
| `Value` | sliders, spin buttons, progress bars, meters, scroll bars | current, minimum and maximum (read-only) |
| `Selection` | `listbox`, `tablist`, `tree`, `grid`, `treegrid`, `menu`, `menubar` that have selectable children | selected count and children, `IsChildSelected`, `SelectChild`; `DeselectChild`, `SelectAll` and `ClearSelection` on multi-selectable containers |
| `Table` | `table`, `grid`, `treegrid` | rows, columns, caption, cell at row and column (spans included), indexes, extents, row and column headers and descriptions, selected rows |
| `TableCell` | `cell`, `gridcell`, `columnheader`, `rowheader` in a table | row and column, spans, the table, header cells |
| `Hypertext` | a container with links in its text | link count, the link at an index, the link at a text offset |
| `Hyperlink` | links | URI, start and end index in the container's text, the link object, `IsValid` |
| `Image` | images | description (the alt text), extents, position, size |

**Relations** (`GetRelationSet`), from the WAI-ARIA references and native labels, with the reverse relation on the target: `labelled-by`/`label-for` (`aria-labelledby`, `<label>`), `described-by`/`description-for` (`aria-describedby`), `controller-for`/`controlled-by` (`aria-controls`), `details`/`details-for` (`aria-details`), `error-message`/`error-for` (`aria-errormessage`), `flows-to`/`flows-from` (`aria-flowto`). A target the tree leaves out is stood for by the nearest object that holds it. `aria-owns` is not a relation: it changes the tree.

**Selection.** The selectable children of a container are its descendants of the item role (`option` for a listbox, `tab` for a tablist, `treeitem` for a tree, `row` for a grid, `menuitem*` for a menu), in tree order. An item is selected when it has `aria-selected="true"`; in a menu it is the item that has focus. Selecting is a press on the item (focus for a menu item), so the page's own handler decides what selection means. `StateChanged:selected` and `SelectionChanged` are sent when it changes.

**Tables.** Cells are placed on a grid by `colspan`/`rowspan` (or `aria-colspan`/`aria-rowspan`, clamped to 1000; a table over a million cells gets no `Table` interface). Indexes count grid slots, so a cell that spans two columns answers for both.

**Text attributes.** Each text object has runs of uniform style, and every run carries its full set of attributes, from the computed style: `family-name`, `size` (points), `weight`, `style`, `underline`, `strikethrough`, `fg-color` and `bg-color` (`r,g,b`, 0–65535 each), `justification`, `direction`. A container with links has one run per piece, the link's colour and underline included. A link is one `U+FFFC` in its container's text.

**Live regions.** `aria-live` (and the implied values of `alert`, `status` and `log`), `aria-atomic`, `aria-relevant` and `aria-busy` are exposed as the object attributes `live`, `atomic`, `relevant` on the region and `container-live`, `container-atomic`, `container-relevant`, `container-busy` on everything inside it. When a region's content changes the bridge sends AT-SPI's `Announcement` event on it (details: text; detail1: 1 polite, 2 assertive): the whole content for an atomic region, otherwise the added text. A region that appears with content is announced only when it is an alert; a busy region, an `aria-live="off"` one and removals are not announced. The kit's toaster is such a region, so a toast is spoken when it appears.

## Events

Compared after each change the page shows (and after window, focus and input events), so a state change anywhere is found even when the app changed it from its own code:

`StateChanged` (focused, active, checked, sensitive, expanded, showing, …), the legacy `Focus:Focus`, `Window:Create`/`Destroy`/`Activate`/`Deactivate`, `ChildrenChanged` (add and remove, with the child's reference), `PropertyChange` (`accessible-name`, `accessible-description`, `accessible-role`, `accessible-value`), `TextChanged` (insert and delete, with the text), `SelectionChanged` (of a selection container), `Announcement` (live regions), `TextCaretMoved` and `TextSelectionChanged` for the focused text field. An idle app sends nothing and does no work.

The picture of the app's objects is kept between looks and brought up to date in place. A look that finds the page changed only in what it keeps beside its document (form text, the caret, a checkbox, the focus, a popover) builds again just the objects that can change that way, so a typed character costs the same on a page of a hundred thousand elements as on a small one. A look that finds the page's document edited asks OneHtml what changed in its accessibility tree (`AccessibilityTree.UpdateWithChanges`: nodes added, removed and changed) and builds again only those objects and the child lists they sit in; the work of OneHtml's update itself still grows with the page, since the engine takes a new snapshot of the document for each commit. What changed is noted as the objects' earlier state, and the bridges announce from that: children added and removed, name, description, role, state, value and text changes and caret moves for AT-SPI; structure, name, value and state notifications for UI Automation and NSAccessibility. Boxes are read from the page's layout when asked, so scrolling or a relayout that touches no object costs no look.

What is worked out over several objects follows the change too, for the objects it reaches. A table's grid (rows, columns, spans, the caption) is put on rows and columns again when rows or cells came, went or moved or a cell's span or role changed; an edit inside a cell leaves it alone. A selection container is looked at again where its items changed. The text of a container with links (the placeholders, the link indices and where each starts) is composed again for the container whose children or whose links' text changed. Relations (`aria-labelledby`, `aria-describedby`, `aria-controls`, a `<label for>`) are worked out again for the objects built again, for the objects that named something that went, and for the objects that name an element a new object now stands for (an index of named elements finds them), at both ends. An object that moves to another parent keeps its number and its subtree; an element whose `id` changes is another object (its number comes from the id), and its children are handed to it. A window that comes or goes is built or dropped alone, a focus or scale change touches the focus mark of one object (boxes are read from the page when asked), and the find bar's few objects are made again each look while it is open. The back relations of an object (`label-for`) list the objects that name it in the order the changes met them, not in document order. None of this builds objects the change did not reach; a table's grid costs the table's cells to place again, and a holder of children costs its number of children, whenever the structure changes.

The whole picture is built again, and the look is counted as a rebuild (`AppHost.AccessibilityWork` in tests, with the reason), only when the change cannot be bounded by what it touched: the page's media features changed (every style is computed again), a change that restyles hundreds of elements, edits the page has not shown yet, a journal of changes that does not reach back to the picture, a page whose document is not a mutable document, two elements trading ids in one look, or an unexpected failure while patching. A look that patches costs the objects it builds; a rebuild costs the page.

## Doing things

Assistive technology acts through the page's own input, never around it:

- `Action.DoAction` moves the pointer onto the element's centre and presses and releases the primary button, so hover and active states, `pointerdown`/`click` listeners and default actions run. An element that is off screen or covered gets the DOM's `click()` instead.
- `Component.GrabFocus` is the DOM's `focus()`.
- `EditableText` on a field focuses it, selects all and types the new text (Backspace for an empty one); `InsertText` and `DeleteText` compute the new text the same way and put the caret back. On a `contenteditable` element the calls select the range they name and type over it (Enter for a line break, Backspace to delete), so the page's own `beforeinput`/`input` handling decides what happens to its markup. The element's text has a line break for each `br` and between blocks, and offsets count UTF-16 units. `CopyText`, `CutText` and `PasteText` use the window's clipboard (a password field gives nothing to copy). Events: `text-changed` (insert or delete, with offset, length and text), then `text-caret-moved`, then `text-selection-changed`.
- On macOS, Windows and mobile a `contenteditable` element that has no role of its own is a text area: `AXTextArea`, a UI Automation Edit, an Android `EditText`, with its text, caret and selection. An author's own role (a `textbox`, a heading) is kept. On Linux it stays a section with the `Text` and `EditableText` interfaces, as browsers export it.
- `SetCaretOffset` and the selection calls set the field's selection, or the page's document selection inside a `contenteditable` element.
- `Value` is read-only; moving a slider is keyboard and pointer input.

Messages from the bus are checked against the interface signatures; a malformed call gets `InvalidArgs`, a call to an object that has gone gets `UnknownObject`.

**Big pages (AT-SPI).** The AT-SPI objects are made as a client asks for them, the way a platform client's picture is (see Big pages under macOS below): an object with 256 or more children (looking through the elements the picture leaves out) reports its `ChildCount` and makes a child when `GetChildAtIndex` (or `GetIndexInParent`, `GetAccessibleAtPoint`, a table's `GetAccessibleAt`) names it; `GetChildren` makes them all, as the client asked for all. An object is exported on the bus, and put in the registry cache, the first time it is handed out, under the path its element's key gives it, so the path of a row nobody has asked for yet is the one it will have. What only AT-SPI reads is worked out for each object as it is made: relations (a target that is not made yet is made when a relation names it), selection, text with links and, for a table, the grid. A table whose rows are not all made has no stored grid: `NRows`, `NColumns`, `GetAccessibleAt`, `TableCell.Position` and the headers are answered from the row and column the page's accessibility tree gives each row and cell, so they follow a row coming or going with no work. Events go only for objects a client has been given: `ChildrenChanged` for a big holder tells of the lost children that were made and of up to 64 new ones (a holder changed wholesale is not told child by child; its `ChildCount` is current when asked); changes to an object nobody has asked for send nothing. What a client reads from any object, and the order of its children, is what it would read if every object were made. Limits: `Selection` on a big list or grid answers `GetSelectedChild` and `NSelectedChildren` by making every item, and a table's `GetSelectedRows` tells of the rows made so far; a change that builds the picture again makes every object once.

## Trying it

`samples/Native` has a view built for this (`Native access`): tabs, a menu, a table, a link, a labelled field, an image and a toast. Start a private session bus with `at-spi-bus-launcher` and `at-spi2-registryd`, set `org.a11y.Status.IsEnabled` to true, run an app, and walk it with any AT-SPI client (Orca, `Atspi` from Python's `gi`, Accerciser). The tests in `tests/OneApp.Tests/AccessibilityBridgeTests.cs` use a fake registry and a hand-written client on private `dbus-daemon`s.

## Limits

- Not exported: `Collection`, `Document`, `Selection` on the document, `Text` bounds-changed events, `aria-owns` as relations, column selection in tables, and `Value` writes. Text attributes are per run, not per style change inside a text field.
- A live region is compared by what it says, so changing its text to the same words is not announced.
- A change to the children of one element with a very large number of children works out that element's child list again, so it costs the number of its children (not of the page).

## macOS (NSAccessibility)

On macOS each window hands OnePlatform's `WindowAccessibility` a provider (`IAccessibilityProvider`) made from the same picture of the pages the AT-SPI bridge uses, so roles, names, descriptions, states, text, ranges and bounds agree on both desktops (`AccessibilityMap` turns the ARIA role into an `AccessibleRole` and the states into `AccessibleStates`; OnePlatform maps those to AX roles, subroles and attributes, see its `docs/accessibility.md`). Bounds are in window pixels, as pointer positions are.

| `AppOptions.Accessibility` | Effect |
|---|---|
| `Auto` (default) | The providers are attached, but nothing is built until a client (VoiceOver, Accessibility Inspector, any `AXUIElement` client) asks. `AppHost.AccessibilityStatus` is `Waiting` / `NotRequested` until then and `Active` after the first request. |
| `On` | The same, reported `Active` from the start. |
| `Off` | No provider is attached; the status is `Off`. |

On macOS, when a window has no platform bridge (the headless backend), `AccessibilityStatus` is `Unavailable` / `UnsupportedPlatform`.

**Cost.** While no client is connected the app builds and compares nothing: a change only marks the picture stale. Once a client is connected, each turn of the loop in which the page changed builds the picture again (one accessibility-tree build, like the AT-SPI bridge), compares it with the last one and posts what differs, then `WindowAccessibility.Flush()` tells the system once. The system does not tell the app when a client goes away, so once one has asked the app keeps comparing after each page change (an idle app still does nothing). Measured on an Apple-silicon Mac mini with a todo list open: 0.00 s of CPU in 60 s with no client, 0.01 s in 60 s with a client connected and listening, 0.00 s in 60 s after it left.

**Ids.** A node's id comes from the same key the AT-SPI bridge uses (the element's `id`, or its tag and position among its siblings, under the window), handed out once and never reused, so a client's reference to a button stays good while the button exists, across re-renders.

**What changes become.** A different list of children is a structure change of the parent; a changed name a name change; changed text of a field or a changed range a value change; any other state bit (checked, expanded, selected, disabled, …) a states change; a field's selection a selection change; and a different focused element a focus change.

**Doing things** goes through the page's own input exactly as AT-SPI does (`PageActions`, shared by both): press is the pointer path with the DOM `click()` as the fallback for an element that is covered or off screen, focus is the DOM's `focus()`, set value focuses the field, selects all and types, set selection moves the field's selection (a range outside the text is refused), and increment and decrement press ArrowUp and ArrowDown on the focused slider or spin button, so the page's own keys decide what a step means.

**Limits.** The macOS provider does not yet use the relations, tables, selection, live regions or text attributes that the Linux bridge exports from the same tree. Password fields are reported masked. VoiceOver itself was not run for this work, because it speaks aloud; the `AXUIElement` client in `tools/AxProbe` stands in for it.

**Big pages.** The picture a platform client reads is made for one question at a time: an object with 256 or more children (looking through the elements the picture leaves out) does not make them until they are asked for, by position (`GetChildCount`, `GetChildId`, `GetIndexInParent`), so the first look at a page with a hundred thousand rows makes a few objects and costs the accessibility tree the engine builds, not three hundred thousand more. What a client reads from an object is what it would read if every object were made; an edit that changes the list of such an object (a row added, removed or moved) keeps the objects already made, and an edit inside a row nobody asked for needs no work, since the row is made from the page as it is when it is asked for. Anything that has to see every object (building the picture again after a wide change, an id handed out before that the new picture does not have yet) makes them all, once. The tables, selection, links and relations that only the AT-SPI bridge reads are not worked out for this picture.

**Tables.** A table's row, column and span numbers come from the page's accessibility tree (`aria-rowindex`, `aria-rowcount` and the HTML table rules), and a platform client gets the table as the page has it: the caption, `thead`, `tbody` and `tfoot` (row-group nodes) are the table's children in document order, with the rows under their group. The platform bridges find a row or cell by its row and column number through the groups and past the caption. A text field's or editing host's text and selection are what the Text pattern and the AX text attributes read.

## Trying it on macOS

`tools/AxProbe` is a small `AXUIElement` client: `AxProbe <pid> tree watch press:Add set:... wait:1 notes`; `rows:AXTable/Orders` reads a table by ranges as a screen reader does (`AXRows` count, `AXVisibleRows`, rows and cells by position). The program that runs it needs the Accessibility permission. It touches only the pid it is given. The in-process tests (`tests/OneApp.Tests/PlatformAccessibilityTests.cs`) drive the provider directly and run everywhere.

## Windows (UI Automation)

On Windows each window hands OnePlatform's `WindowAccessibility` the same provider macOS uses, so roles, names, descriptions, states, text, ranges and bounds are the same picture on every desktop. The platform layer answers the window's `WM_GETOBJECT` with a UI Automation provider tree built from it: control types follow Core-AAM, and the Invoke, Toggle, Value, RangeValue, ExpandCollapse and SelectionItem patterns are offered where the element has the matching action or state. The modes, cost, ids, change reporting and the way actions go through the page's own input are as in the macOS section above; nothing is built until a client (Narrator, Accessibility Insights, any UI Automation client) asks.

| | Linux (AT-SPI) | macOS (NSAccessibility) | Windows (UI Automation) |
|---|---|---|---|
| Tree, names, roles, states | yes | yes | yes |
| Actions (press, focus, set value) | yes | yes | Invoke, Toggle, Value, RangeValue, ExpandCollapse, SelectionItem; `SetFocus` |
| Focus and structure changes | yes | yes | yes |
| Relations, tables, text attributes, live regions | yes | live regions spoken as notifications | live regions spoken as notifications |

`tools/win-display/UiaData.ps1` drives `samples/AccessibleData` through the UI Automation client API and real keys, and prints the tree, the events heard (focus, property, structure, live-region and notification events) and what each step cost the bridge, read from the app's `status`; `tools/ax-data-mac.sh` does the same on macOS through `tools/AxProbe`. Both take `-Rows`/a row count, to see that an edit costs the same on a table of a thousand rows and of a hundred thousand.

To try it, run an app and read it from a UI Automation client in the same desktop session: the window is found by its title, its buttons are children with the `Button` control type, `InvokePattern.Invoke()` runs a click handler and `SetFocus()` moves the keyboard focus (`AutomationElement.FocusedElement` follows).

## iOS and Android

On a phone the same provider as on the desktop is given to OnePlatform's mobile bridges, and nothing is built until the system's service connects (VoiceOver, TalkBack, a UI test runner).

- **iOS and iPadOS (UIAccessibility):** each element of the tree is an accessibility element with the label, value, traits and frame the page gives it; activating one runs a click through the pointer path, and a focused text field is the keyboard's text view, so `typeText` in XCUITest reaches the page.
- **Android (accessibility node provider):** the window's view answers `AccessibilityNodeInfo` queries from the tree: class names follow the roles, `clickable`, `checkable`, `focusable`, `editable` and the bounds (window pixels) come from the node's actions and states, and the actions the service performs (click, focus, set text, set selection, expand, collapse, set progress, scroll) reach the page. `adb shell uiautomator dump` shows it.

While an `aria-modal` dialog is open the tree holds only the dialog, as on every platform.
