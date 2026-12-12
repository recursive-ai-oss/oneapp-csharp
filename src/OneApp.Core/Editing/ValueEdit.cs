namespace OneApp.Editing;

/// <summary>
/// An edit that changed one value from <see cref="Before"/> to <see cref="After"/> through a setter: a note's title, a field's text, a slider.
/// Consecutive edits with the same <c>mergeKey</c> become one step whose range runs from the first <see cref="Before"/> to the last <see cref="After"/>, which is how typing
/// into one field is one undo.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
public sealed class ValueEdit<T> : IUndoCommand
{
    private readonly Action<T> _apply;
    private readonly object? _mergeKey;

    /// <summary>Describes an edit that has already been made.</summary>
    /// <param name="label">What it did, for the menu.</param>
    /// <param name="before">The value before the edit.</param>
    /// <param name="after">The value after it.</param>
    /// <param name="apply">Sets the value; called with <see cref="Before"/> to undo and <see cref="After"/> to redo.</param>
    /// <param name="mergeKey">Edits with an equal key (by <see cref="object.Equals(object?)"/>) merge; null never merges. Use the object or id the value belongs to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="apply"/> is null.</exception>
    public ValueEdit(string label, T before, T after, Action<T> apply, object? mergeKey = null)
    {
        ArgumentNullException.ThrowIfNull(apply);
        Label = label ?? "";
        Before = before;
        After = after;
        _apply = apply;
        _mergeKey = mergeKey;
    }

    /// <inheritdoc/>
    public string Label { get; }

    /// <summary>The value an undo restores.</summary>
    public T Before { get; }

    /// <summary>The value a redo restores; grows to the newest value as edits merge in.</summary>
    public T After { get; private set; }

    /// <inheritdoc/>
    public void Undo() => _apply(Before);

    /// <inheritdoc/>
    public void Redo() => _apply(After);

    /// <inheritdoc/>
    public bool TryMerge(IUndoCommand following)
    {
        if (_mergeKey is null || following is not ValueEdit<T> edit || edit._mergeKey is null || !_mergeKey.Equals(edit._mergeKey))
        {
            return false;
        }

        After = edit.After;
        return true;
    }
}
