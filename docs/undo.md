# Undo and redo

`OneApp.Editing.UndoHistory` (in `RecursiveAI.OneApp.Core`, safe C# on the base library, native and browser alike) is the undo and redo history of one document: the list items, the notes, the drawing the app itself keeps. The app records each edit as a pair of "take it back" and "do it again"; the history keeps them in order and runs them from the Edit menu and the keys. A text field's own typing history is the field's, and the history here is for everything else (and for text the app edits itself).

```csharp
var history = new UndoHistory();

// Make the change and record it in one place:
history.Do("add line", redo: () => Items = [.. Items, item], undo: () => Items = [.. Items.Where(i => i.Id != item.Id)]);

// Or record a change that has already happened (a drag that just ended):
history.Record("move card", undo: () => card.MoveTo(before), redo: () => card.MoveTo(after));

history.Undo();   // false when there was nothing to undo
history.Redo();
```

A command is anything that implements `IUndoCommand` (`Label`, `Undo()`, `Redo()`, and optionally `TryMerge`); the delegate forms above wrap two actions. `ValueEdit<T>` is the common one: a value changed from `before` to `after` through a setter, with edits that share a `mergeKey` merging into one step.

## What the history does

| | |
|---|---|
| **Merging** | `Record` offers each edit to the newest step's `TryMerge`. A step that takes it becomes one undo for both (typing a word is one undo, not one per letter). Merging stops after an undo, redo or `MarkClean`, and on `Seal()` (call it when the caret moves or another field gets focus). |
| **Transactions** | `using (history.BeginGroup("Paste")) { ... }`: every edit inside is one step, undone in reverse order and redone in order. Groups nest. An empty group records nothing. Undo and redo are unavailable while one is open, and `Changed` is raised once, when the outermost ends. |
| **Redo** | A new edit discards the redo list, as everywhere. |
| **Limit** | `Limit` (default 100) steps; the oldest fall off. Lowering it drops them at once. |
| **Clean mark** | `MarkClean()` after a save; `IsClean` is true while the document is in the saved state, including after undoing back to it, and false for good once the saved state can no longer be reached (a new edit discarded the redo list that led to it, or it fell off the limit). The next edit never merges into the saved step. Use it for "unsaved changes" and for the close-with-unsaved-work question. |
| **Binding** | `CanUndo`, `CanRedo`, `UndoLabel`, `RedoLabel` (what the Edit menu puts after "Undo" and "Redo"), `IsClean`, and the `Changed` event. Copy them into `[State]` properties from a `Changed` handler; the markup binds those. |
| **Replaying** | An edit recorded while an undo or redo is running (a handler of the data's own change event) is ignored, so replaying never adds to the history. A command that throws leaves its step where it was. |

Use one history per document, from the UI thread. Opening or closing a document calls `Clear()`.

## Keys and the Edit menu, native

Each `AppWindow` has an `UndoHistory` property, created on first use and settable, to share one document's history or to bring your own:

```csharp
host.MainWindow.UndoHistory = history;
```

With a history in place, the window handles **Ctrl+Z**, **Ctrl+Shift+Z** and **Ctrl+Y** (Command+Z and Command+Shift+Z on macOS) as a person expects:

1. The page's `keydown` listeners run first. A listener that calls `preventDefault()` keeps the key, as long as no text field is focused.
2. A focused text field or editing host with something to undo takes the key (HTML's rule: an editable element's own history comes first). With nothing to undo, the key goes on to the app's history, so a person who has finished typing can undo the last list edit without leaving the field.
3. Otherwise the history undoes or redoes.

`window.UndoMenuItems()` returns the two Edit-menu rows as they stand now: `Undo add line` and `Redo` greyed, with the platform's shortcut hint. Choosing one runs `window.RunUndo(redo)`, the same command as the keys. Where the desktop has a menu bar (macOS, Windows) put them in `AppShell.SetMenuBar` and call it again from `history.Changed`; elsewhere the menu is the page's own, so open it with `host.ShowMenu(window, new Menu(window.UndoMenuItems()), x, y)` and the rows are current each time.

## The browser

The browser keeps a field's typing history and undoes it itself, and the page cannot ask a field whether it has one, so there the app's keys are for the page outside fields. Use the same chord reader from a window-level `keydown` listener, and let a field's own keys stay the browser's:

```html
<window on:keydown="WindowKey" />
<input on:keydown="FieldKey" ... />
```

```csharp
private static void FieldKey(KeyboardEvent e)
{
    if (UndoShortcuts.Match(e.Key, e.CtrlKey, e.MetaKey, e.ShiftKey, e.AltKey, mac: e.MetaKey && !e.CtrlKey) != UndoShortcut.None)
    {
        e.StopPropagation();   // the field's own history, which the browser runs
    }
}

private void WindowKey(KeyboardEvent e)
{
    var chord = UndoShortcuts.Match(e.Key, e.CtrlKey, e.MetaKey, e.ShiftKey, e.AltKey, mac: e.MetaKey && !e.CtrlKey);
    if (chord == UndoShortcut.None) return;
    e.PreventDefault();
    if (chord == UndoShortcut.Redo) History.Redo(); else History.Undo();
}
```

Also put Undo and Redo buttons in the page (bound to `CanUndo`, `UndoLabel`): they work whatever has focus. The same component runs natively too; there the window handles the keys, so a component shared between the two skips its own `WindowKey` when the host does (`samples/Jotter` has a `HostHandlesUndoKeys` flag for it).

## Record edits when they are committed

A field's text is undone by the field while it has focus, so record the app's step when the edit is *committed* (the `change` event: Enter or leaving the field), with the text before and after. The step then is the whole edit, and the Edit menu can undo it after the field has lost focus. `samples/Jotter` does this for its title and lines, records list changes with `Do`, and adds three lines as one group.

## Sample

`samples/Jotter` is a small notebook (native) and `samples/Jotter.Browser` (the same components as `<jotter-app>`): a title, a list with add, edit and delete, an Edit menu, in-page Undo and Redo, a Save that marks the document clean, and a database ([data.md](data.md)).
