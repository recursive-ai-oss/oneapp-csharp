namespace OneApp.Editing;

/// <summary>
/// One reversible edit of an app's own data (a list item added, a note renamed, a paragraph typed). An <see cref="UndoHistory"/> keeps them and
/// runs <see cref="Undo"/> and <see cref="Redo"/> from the user's Edit commands. A command holds what it needs to go both ways; it does not look at the stack.
/// </summary>
public interface IUndoCommand
{
    /// <summary>What the edit did, in the words a menu shows after "Undo" and "Redo": <c>Rename note</c>, <c>Delete 3 items</c>. Empty for no label.</summary>
    string Label { get; }

    /// <summary>Takes the edit back, leaving the data as it was before the edit. Runs on the thread that called <see cref="UndoHistory.Undo"/>.</summary>
    void Undo();

    /// <summary>Applies the edit again after an <see cref="Undo"/>, leaving the data as it was when the edit was first made.</summary>
    void Redo();

    /// <summary>
    /// Offered the edit that follows this one: true when this command has absorbed it, so the two are one step for the person (typing a word is
    /// one undo, not one per letter). After true, <see cref="Undo"/> takes back both and <see cref="Redo"/> applies both; <paramref name="following"/> is dropped.
    /// The default does not merge.
    /// </summary>
    /// <param name="following">The edit just recorded. It has already been applied to the data.</param>
    /// <returns>True when <paramref name="following"/> became part of this command.</returns>
    bool TryMerge(IUndoCommand following) => false;
}
