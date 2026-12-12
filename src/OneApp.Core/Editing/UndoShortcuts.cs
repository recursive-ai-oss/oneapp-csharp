namespace OneApp.Editing;

/// <summary>What an undo key chord asks for.</summary>
public enum UndoShortcut
{
    /// <summary>The key is not an undo or redo chord.</summary>
    None,

    /// <summary>Take back the last step.</summary>
    Undo,

    /// <summary>Apply the last undone step again.</summary>
    Redo,
}

/// <summary>
/// The keys of Undo and Redo, so every host reads them the same way: Ctrl+Z, and Ctrl+Shift+Z or Ctrl+Y for redo; Command+Z and Command+Shift+Z on macOS.
/// The native host applies them itself to <c>AppWindow.UndoHistory</c>. In the browser a keydown handler asks this and calls the stack.
/// </summary>
public static class UndoShortcuts
{
    /// <summary>Reads a key chord.</summary>
    /// <param name="key">The DOM <c>key</c> value (<c>"z"</c>, <c>"Z"</c>, <c>"y"</c>); case does not matter.</param>
    /// <param name="control">Control was held.</param>
    /// <param name="meta">Command (macOS) or the Windows key was held.</param>
    /// <param name="shift">Shift was held.</param>
    /// <param name="alt">Alt or Option was held.</param>
    /// <param name="mac">True on macOS, where Command and not Control is the chord's modifier.</param>
    /// <returns>What the chord asks for.</returns>
    public static UndoShortcut Match(string key, bool control, bool meta, bool shift, bool alt, bool mac)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (alt || key.Length != 1 || (mac ? !meta || control : !control || meta))
        {
            return UndoShortcut.None;
        }

        return key[0] switch
        {
            'z' or 'Z' => shift ? UndoShortcut.Redo : UndoShortcut.Undo,
            'y' or 'Y' when !mac && !shift => UndoShortcut.Redo,
            _ => UndoShortcut.None,
        };
    }

    /// <summary>The shortcut text a menu shows beside Undo (<c>Ctrl+Z</c>, <c>Cmd+Z</c>).</summary>
    /// <param name="mac">True on macOS.</param>
    /// <returns>The hint.</returns>
    public static string UndoHint(bool mac) => mac ? "Cmd+Z" : "Ctrl+Z";

    /// <summary>The shortcut text a menu shows beside Redo (<c>Ctrl+Shift+Z</c>, <c>Cmd+Shift+Z</c>).</summary>
    /// <param name="mac">True on macOS.</param>
    /// <returns>The hint.</returns>
    public static string RedoHint(bool mac) => mac ? "Cmd+Shift+Z" : "Ctrl+Shift+Z";
}
