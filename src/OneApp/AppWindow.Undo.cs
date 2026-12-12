using OneApp.Editing;
using OneApp.Rendering;
using OnePlatform;
using EventKind = OnePlatform.PlatformEventKind;

namespace OneApp;

public sealed partial class AppWindow
{
    private UndoHistory? _undoStack;

    /// <summary>
    /// The window's undo history for the app's own data. Edits the app records on it are what Ctrl+Z (Command+Z on macOS), Ctrl+Shift+Z, Ctrl+Y and the
    /// items from <see cref="UndoMenuItems"/> take back and apply again. A focused text field's own history comes first, as in a browser: while the field
    /// has an edit to undo, the key undoes that; the app's history gets the key when the field has none, or no field has focus. A page that cancels the key
    /// (<c>preventDefault</c>) keeps it. One stack per window; set it to share a document's stack between windows. Created on first use.
    /// </summary>
    /// <remarks>Use from the UI thread. The window does not unsubscribe from a stack you replace; the old one simply stops getting keys.</remarks>
    /// <exception cref="ArgumentNullException">The value set is null.</exception>
    public UndoHistory UndoHistory
    {
        get => _undoStack ??= new UndoHistory();
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _undoStack = value;
        }
    }

    /// <summary>
    /// The Undo and Redo rows of an Edit menu, as they stand now: labelled with the step they act on (<c>Undo Rename note</c>), greyed when there is none, with
    /// the platform's shortcut hint. Build the menu when it opens (<see cref="AppHost.ShowMenu"/> takes a fresh <see cref="Menu"/> every time), or call
    /// <see cref="AppShell.SetMenuBar"/> again from <see cref="UndoHistory.Changed"/> on macOS and Windows. Choosing a row runs the same command as the keys.
    /// </summary>
    /// <returns>Two items, Undo then Redo.</returns>
    public IReadOnlyList<MenuItem> UndoMenuItems()
    {
        var stack = _undoStack;
        var mac = OperatingSystem.IsMacOS();
        var undo = stack?.CanUndo == true;
        var redo = stack?.CanRedo == true;
        return
        [
            new MenuItem(Describe("Undo", undo ? stack!.UndoLabel : ""), undo ? () => RunUndo(redo: false) : null) { Enabled = undo, Shortcut = UndoShortcuts.UndoHint(mac) },
            new MenuItem(Describe("Redo", redo ? stack!.RedoLabel : ""), redo ? () => RunUndo(redo: true) : null) { Enabled = redo, Shortcut = UndoShortcuts.RedoHint(mac) },
        ];

        static string Describe(string verb, string label) => label.Length == 0 ? verb : verb + " " + label;
    }

    /// <summary>
    /// Does what the Undo or Redo command does: the focused field's own history when it has a step, otherwise the app's <see cref="UndoHistory"/>.
    /// </summary>
    /// <param name="redo">True for Redo.</param>
    /// <returns>True when something was undone or redone.</returns>
    public bool RunUndo(bool redo)
    {
        if (_screen.TextHistoryAvailable(redo))
        {
            return _screen.PerformEdit(redo ? EditActions.Redo : EditActions.Undo);
        }

        var stack = _undoStack;
        return stack is not null && (redo ? stack.Redo() : stack.Undo());
    }

    // The chord of a key press, when the app has a history to act on.
    private UndoShortcut UndoChordOf(in PlatformEvent e, string domKey)
    {
        if (_undoStack is null || e.Kind != EventKind.KeyDown)
        {
            return UndoShortcut.None;
        }

        var m = e.Modifiers;
        return UndoShortcuts.Match(
            domKey,
            control: (m & KeyModifiers.Control) != 0,
            meta: (m & KeyModifiers.Meta) != 0,
            shift: (m & KeyModifiers.Shift) != 0,
            alt: (m & KeyModifiers.Alt) != 0,
            mac: OperatingSystem.IsMacOS());
    }

    // The page and the focused field have had the key; this is for the app's own history when neither used it.
    private bool ApplyUndoChord(UndoShortcut chord) => _undoStack is { } stack && (chord == UndoShortcut.Redo ? stack.Redo() : stack.Undo());
}
