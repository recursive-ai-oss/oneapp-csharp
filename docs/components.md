# OneUI components in a native window

An app window can show a OneUI component tree instead of an HTML page. The window mounts the root component; every state change the
components make is one change-set commit (see OneUI's `docs/change-sets.md`, protocol versions 1 to 6), which OneApp applies to a
OneHtml `MutableDocument` that a OneRender `InteractivePage` follows. The page restyles and lays out only what the edit reaches, and the
window draws on damage only: an idle component window uses no CPU and draws nothing.

```csharp
using var host = AppHost.Create(new AppOptions(new TodoApp()) { Title = "Todo" });
host.Run();
```

`AppWindowOptions(Component root)` does the same for further windows of `AppHost.OpenWindow`. HTML windows are unchanged.

## API

| | |
|---|---|
| `new AppOptions(Component root)`, `new AppWindowOptions(Component root)` | Show a component tree. `Html` is empty then. |
| `AppWindow.Root`, `AppWindow.Components` | The mounted component and its `UiContext` (to batch state changes or read state by path); null for an HTML window. |
| `AppWindow.Page` | The `InteractivePage`; it shows the components' pending edits before you read it. `Page.MutableDocument` is the document. |

Everything runs on the UI thread. A state change made from another thread goes through `AppHost.Post`.

## What the sink does

- **Document.** Node 1 is the body. A `style` element in the head holds `html,body{margin:0}`; each `AddStyleSheet` adds a `<style>` once, which
  makes OneRender build the page again (state is kept). Inline SVG (`CreateElementNS`) is created in the SVG namespace; any other namespace is a `ChangeSetException`.
- **Properties.** `SetProperty value` and `checked` set the live state of a control (script semantics: no event is raised, and a value equal to the
  current one is left alone so the caret does not move). Before the first frame they are written as attributes.
- **Events.** For each type a component listens to, one capturing listener on the page's window finds the nodes on the event's path that have a
  component listener and calls them target first, so `StopPropagation` and `PreventDefault` act on the page's event. Events that do not bubble
  (`focus`, `blur`) go to the target only. `input` and `change` carry the control's value and `checked`.
- **Focus.** A `Focus` change runs the HTML focusing steps after the whole commit is applied. The `focus`/`blur`/`focusin`/`focusout` events it raises
  (and any the page raises while a commit is being applied, such as focus leaving a removed element) are delivered after the commit, never from inside it.
- **Removal.** Removed subtrees are forgotten by id at once and freed in the document after the page has shown the removal.
- A change that names a missing node, or an `Insert` that breaks the DOM's rules, is a `ChangeSetException`; the commit is not retried.

`page.LastMutationRebuildReason` names why OneRender built the page again instead of patching it (a style sheet, an edit inside a form control, a
table or an SVG, `value`/`type`/`src` attributes, generated content).

## Tab focus

Tab moves focus to the next focusable element and Shift+Tab to the previous one. In an app window focus **wraps**: Tab on the last element goes to the first, Shift+Tab on the first goes to the last, as it does in a native toolkit's window. (A browser page instead hands focus to its own toolbar; an app window has none.) `AppOptions.WrapTabNavigation` (and `AppWindowOptions.WrapTabNavigation`) turns that off, in both directions: Tab on the last element and Shift+Tab on the first clear focus, so an app that has controls of its own outside the page can take it from there. With nothing focused, Tab goes to the first element and Shift+Tab to the last, wrapping on or off; so the next Tab after focus was cleared enters at the first element and the next Shift+Tab at the last. The key events still reach the page's listeners. A Shift+Tab that clears focus shows listeners `blur`/`focusout` on the first element, then `focus`/`focusin` and `blur`/`focusout` on the last one (the page moves focus there before OneApp clears it), and the window-level `blur` event does not fire (it does after Tab on the last element). The engine's own default for the option is the opposite, so OneApp sets it for every page it creates.

## Scrollbars

A box with `overflow: scroll`, or `overflow: auto` and content beyond its box, gets a classic 15 px scrollbar (10 px with `scrollbar-width: thin`) that narrows its content, and so does the document when it is taller or wider than the window. Presses on the arrows, the track and the thumb (and dragging it) work like any window's. A box whose content fits keeps its full width. That is the layout Chrome gives a page with classic scrollbars (Linux, Windows), so the same component lays out the same natively and as a custom element in a browser there. We checked clientWidth of an overflowing `auto` box, a fitting one, an `overflow: scroll` box, a `scrollbar-gutter: stable` box and the document against headless Chrome: 185, 200, 185, 185 and 785 in both.

`AppOptions.Scrollbars` (and `AppWindowOptions.Scrollbars`) chooses: `ScrollbarMode.Classic` (the default) or `ScrollbarMode.Hidden`, which reserves no space and draws no bars, as a browser with overlay scrollbars (macOS) lays out. An element can opt out with `scrollbar-width: none`. `scrollbar-color` and `scrollbar-gutter` are supported.

## Resizing

A window resize or scale change calls `InteractivePage.SetViewport`: the page, its listeners, focus, typed values, scroll positions and running
transitions stay. `AppOptions.Setup` runs once when the page is created. This holds for HTML windows too.

## Cursors

CSS `cursor` works on any element of a window's page: the window shows the cursor of the element under the pointer, using the platform's own cursor theme. It follows pointer moves, and also changes that happen under a still pointer (layout, scroll, a class or style edit, `:hover`). Nothing runs while the app is idle, and nothing reaches the window system when the shape is unchanged.

- All the keywords of CSS UI 4 section 5.1 are shown: `default`, `pointer`, `text`, `grab`, `grabbing`, `not-allowed`, `help`, `wait`, `progress`, `crosshair`, the resize family, `zoom-in` and the rest. `none` hides the cursor while the pointer is over the element and shows it again after; a hide the app made itself with `Window.SetCursorHidden` is left alone.
- `auto`, the default, is the text beam over text and editable controls and the arrow elsewhere. So `<input>` (text types), `<textarea>`, `contenteditable` text and plain text show the beam with no CSS; buttons, checkboxes and the rest show the arrow.
- A `url(...)` cursor shows its fallback keyword; image cursors are not drawn yet.
- In the browser the page is the real DOM, so the browser applies `cursor` itself.
- OneApp's windows show markup pages only; a host that draws a OneUI builder tree itself reads `UiTree.Cursor` and passes it through `CursorMapping.From` to `Window.SetCursor`.
- Text-like content inside an empty `contenteditable` box shows the arrow past its glyphs today (the engine's answer); a `<textarea>` shows the beam over its whole box.
- Tests read the cursor through the harness: `effect.cursor` (the CSS keyword) and `effect.cursorHidden` after `hover`, `click` and the other pointer verbs, or the `cursor` verb. Over a `cursor: none` element `cursorHidden` is true and `cursor` keeps the last shape, never `none`.

## Selecting and copying text

Page text in a native window is selectable with the mouse and copyable, as in a browser. This is the page's own text; a text field, a text area and `contenteditable` keep the selection they always had.

- **Drag** over text to select it, across elements and lines, forward or backward. **Double-click** selects a word, **triple-click** the paragraph (the block the text is in), **Shift+click** extends the selection, and a click elsewhere clears it. The selection is painted as a translucent blue over the text and repaints only when it changes; it is not part of a PDF export. Pressing a text field moves the selection into it; pressing a button leaves the page selection alone.
- **Ctrl+C** (**Cmd+C** on macOS) copies the selected text through the platform clipboard when no text field has the keyboard, after a cancelable `copy` event (a listener that calls `preventDefault` stops the copy). **Ctrl+A** (Cmd+A) selects the page. In a text field the same keys act on the field.
- The copied text is what a reader sees: white space is collapsed as the page shows it (`white-space: pre` is kept), a line break separates blocks, a blank line follows a `<p>`, a tab separates table cells, and text that is not rendered or not selectable is left out. `AppWindow.SelectedText` returns it.
- **`user-select`** controls it per element: `auto` (the default, selectable like a browser's text; it takes its parent's value), `text`, `none` (not selectable: a press starting on it selects nothing and leaves the current selection, and a selection that crosses it skips it) and `all` (a click, or a drag or Shift+click that reaches into the element from either side, selects the whole element, and a drag that starts inside it keeps it whole). A `<select>` is `none` by default, and a text area's or select's inner content is never page text.
- **Cursor:** `cursor: auto` is the text beam over selectable text and the arrow over text that is `user-select: none`; an explicit `cursor` is always honored.
- Dragging past the edge of the window does not scroll it yet, and `::selection` colors are not read: the highlight is the browser default blue. Touch selection and the edit menus are below.
- **Clipboard keys:** besides Ctrl+C, Ctrl+X and Ctrl+V (Cmd on macOS), Windows and Linux also take **Shift+Insert** (paste), **Ctrl+Insert** (copy) and **Shift+Delete** (cut) in a text field, and Ctrl+Insert copies selected page text. PageUp and PageDown in a `textarea` do not move the caret yet.
- Tests drive it with the harness: `drag` selects, `selection` reads or sets the selection, `press Ctrl+C` copies and `clipboard` reads the clipboard back (see [harness.md](harness.md)).

### Touch selection

On a touch screen a **long press** (the system's long-press delay: Android's setting, half a second elsewhere) on a word in an `input`, `textarea`, `contenteditable` element or selectable page text selects the word, gives a light selection haptic and shows two **handles** at the ends of the selection with the platform's **edit menu** over it: Cut, Copy, Paste and Select All as they apply (Cut and Paste only in an editable field, Paste only when the clipboard has text), and Share on Android and iOS. A long press on an empty field puts the caret there and offers Paste; a tap on the caret of a focused field offers Paste too. Dragging a handle moves that end of the selection and the menu waits until the finger lifts; scrolling hides the menu. Copy, Cut and Paste end the selection, Select All keeps it. A tap elsewhere clears it. Text the page keeps from being selected (`user-select: none`) and a long press whose `contextmenu` event the page cancels do nothing.

The menu is Android's floating action mode and iOS's edit menu where the system has one, and a popup the app draws (the same one as the right-click menu) on any other touch screen. The handles are drawn by the app.

### Edit menu on right click

A right click (or the Menu key, or Shift+F10) fires the page's cancelable `contextmenu` event first. If nothing cancels it:

- in a text field or `contenteditable` element it focuses the field, keeping its caret and selection, and opens **Undo, Redo, Cut, Copy, Paste, Delete, Select All** with the ones that cannot apply greyed out; a read-only field has Copy and Select All only;
- over selected page text it opens **Copy, Select All**;
- over a loaded `img` (with no field or selection under the pointer) it opens **Copy Image**, which puts the picture on the clipboard as PNG;
- anywhere else it opens nothing.

On Windows and macOS this is the system's own popup menu; on Linux it is a popup window the app draws (keyboard navigable: arrows, Enter, Escape; a click elsewhere closes it). In the browser path the browser's own menu applies.

Turn it off for the whole app with `AppOptions.DefaultContextMenu = false`, or for one element by calling `preventDefault` on its `contextmenu` event; either way the event still reaches the page, which can open a menu of its own (`AppHost.ShowMenu`).

Known limits: a right click in a field keeps the caret where it was instead of moving it to the click; Undo and Redo are always enabled in an editable field.

A component with selectable text and a toolbar that is not selectable. `user-select` goes in the component's own stylesheet like any other property, and the build checks its value:

`Notes.html`

```html
<main>
  <div class="toolbar">
    <span>Toolbar (not selectable)</span>
    <button>Copy link</button>
  </div>
  <p>Drag across this sentence, double-click a word or triple-click the paragraph, then press Ctrl+C.</p>
  <p>A second paragraph. Dragging from the first into this one copies both, with a blank line between.</p>
</main>
```

`Notes.css`

```css
main { margin: 0; font: 16px/24px sans-serif; }
.toolbar { user-select: none; padding: 8px; background: #eee; }
p { margin: 16px; }
```

`Notes.cs`

```csharp
public partial class Notes
{
}
```

`Program.cs`

```csharp
using OneApp;

using var host = AppHost.Create(new AppOptions(new Notes()) { Title = "Selecting text", Width = 640, Height = 260 });
host.Run();
```

Under test the same page is selected and copied without a window: `drag` from the first paragraph to the second, `press` `Ctrl+C`, then `clipboard` returns both paragraphs.

## Limits and rejected changes

The native page holds values up to the limits of its document: 1 MiB of characters in one attribute, text node or style value, 1024 attributes on an element, 4096 levels of nesting, 4 Mi nodes. Browser pages have none of these, so a value that works in the browser can be too big here (an image as a `data:` address is the usual case: put the picture in a file or an image source instead).

A change the page refuses because of its value does not stop the app. That one change is dropped, the attribute, text or style keeps what it had (an attribute that was never set stays absent), and every other change of the same commit is still applied, so the page stays in step with the component and later changes work. A text node refused at creation is made empty.

The app is told, with the length of the value and never the value: `AppHost.ChangeRejected` (and `AppOptions.ChangeRejected`, which also sees the changes refused while the first window mounts) raises `ChangeRejectedEventArgs` with the change kind, the component node id, the attribute or property name, the value length and the limit's name (`MaxValueLength`, `MaxAttributesPerElement`, `MaxNodes`, `MaxDepth`, or `InvalidValue` for a scroll alignment or offset that is not one). A line also goes to the standard error stream, once for each node and name. Change sets that break the protocol (an unknown node, a text change on an element, a node created out of order) are not data and still throw `ChangeSetException`.

## Harness

`component` (no arguments) returns the mounted component tree with each component's state as text; with `path` (`TodoApp/Items`,
`TodoApp/TodoRow[1]/Title`) it returns one value, and a list gives its count and first items. HTML windows answer `unavailable`.

## Sample

`samples/Native` opens the browser sample's todo list (`Native todo`), its roving tab strip (`Native tabs`) or the kit gallery (`Native gallery`)
in a native window. The components are the other samples' source files, compiled again; the kit is a reference to `RecursiveAI.OneApp.Kit`.


### Spell checking

Text fields (`input` of type text and search, `textarea`) and `contenteditable` elements are spell checked by default, in the language of the element's `lang` (inherited), else `AppOptions.Spellcheck`'s language, else the user's. The system's checker does the work: Hunspell dictionaries on Linux (install one such as `hunspell-en-us`; the folders searched are `/usr/share/hunspell`, `/usr/share/myspell` and the XDG data folders), the system spell checkers on Windows, macOS, iOS and Android. A misspelled word gets a red squiggle (style it with `::spelling-error`); a word the caret is still in is checked when the caret leaves it. `spellcheck="false"` on a field or an ancestor turns it off, `spellcheck="true"` turns it on for a read-only field.

The right-click menu (and the Menu key and Shift+F10) on a misspelled word shows up to five suggestions first, then **Add to dictionary** (the app's personal word list, kept between runs) and **Ignore** (until the app closes), then the usual rows. A right click on the word selects it. Choosing a suggestion replaces the word as typing does: undoable, one step, with `beforeinput` and `input` of type `insertReplacementText`.

`AppOptions.Spellcheck = SpellcheckSetting.Off` turns it off for the app; `SpellcheckSetting.ForLanguage("de-DE")` sets the language for text that names none. When the system has no checker or no dictionary for a language nothing is marked and `AppHost.SpellcheckStatus` says why (`State` `Unavailable`, with a `Reason` naming the package to install); `SpellcheckStatusChanged` reports changes. The harness verb `spelling` lists the marked words with their boxes and can replace one; open the menu on one with `click` `button: right` at its `x`, `y`, then `edit_menu`. Suggestions arrive a moment after the click, so poll `edit_menu` until `menuOpen`.

In the browser (`OneApp.Browser`) the browser's own spell checker does this: the `spellcheck` attribute passes through to the real element and nothing here runs.
