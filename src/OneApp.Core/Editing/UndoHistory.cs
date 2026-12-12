namespace OneApp.Editing;

/// <summary>
/// The undo and redo history of one document: a stack of <see cref="IUndoCommand"/>s the app pushes as the user edits. Consecutive small edits
/// merge into one step, edits can be grouped into a transaction, the history has a limit, and a clean mark says whether the document has changed
/// since it was last saved. It knows nothing about windows or keys; <c>AppWindow.UndoHistory</c> in <c>RecursiveAI.OneApp</c> connects one to the Edit menu and
/// Ctrl+Z, and in the browser <see cref="UndoShortcuts"/> reads the same keys.
/// </summary>
/// <remarks>
/// Use a stack from one thread, normally the UI thread; nothing here locks. <see cref="Changed"/> runs on the thread that changed the stack. An edit recorded
/// while an undo or redo is running (a handler of the data's own change event) is ignored, so replaying a command never adds to the history.
/// </remarks>
public sealed class UndoHistory
{
    /// <summary>The default for <see cref="Limit"/>.</summary>
    public const int DefaultLimit = 100;

    private readonly List<IUndoCommand> _undo = [];
    private readonly List<IUndoCommand> _redo = [];
    private readonly List<GroupBuilder> _open = [];
    private int _limit = DefaultLimit;

    // The number of commands on the undo list when the document was clean, or -1 when that state can no longer be reached (it fell off the
    // limit, or a new edit discarded the redo list that led to it). Zero is a real state: the document as it was before any edit.
    private int _cleanAt;
    private bool _sealed;
    private bool _replaying;

    /// <summary>Raised after the history or the clean mark changed: an edit was recorded, undone or redone, or the stack was cleared or marked clean. Not raised inside a transaction until it ends.</summary>
    public event Action? Changed;

    /// <summary>The most steps kept; recording beyond it drops the oldest. At least 1; the default is <see cref="DefaultLimit"/>. Lowering it drops the oldest steps at once.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 1.</exception>
    public int Limit
    {
        get => _limit;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _limit = value;
            if (Trim())
            {
                RaiseChanged();
            }
        }
    }

    /// <summary>True when there is a step to take back.</summary>
    public bool CanUndo => _undo.Count > 0 && _open.Count == 0;

    /// <summary>True when there is a step to apply again.</summary>
    public bool CanRedo => _redo.Count > 0 && _open.Count == 0;

    /// <summary>The label of the step <see cref="Undo"/> would take back; empty when there is none or it has no label.</summary>
    public string UndoLabel => CanUndo ? _undo[^1].Label : "";

    /// <summary>The label of the step <see cref="Redo"/> would apply; empty when there is none or it has no label.</summary>
    public string RedoLabel => CanRedo ? _redo[^1].Label : "";

    /// <summary>How many steps <see cref="Undo"/> can take back in a row.</summary>
    public int UndoCount => _undo.Count;

    /// <summary>How many steps <see cref="Redo"/> can apply in a row.</summary>
    public int RedoCount => _redo.Count;

    /// <summary>True when the document is as it was at the last <see cref="MarkClean"/> (or as it started, if never marked): no unsaved changes. An undo back to the saved state makes it clean again.</summary>
    public bool IsClean => _cleanAt == _undo.Count;

    /// <summary>True while <see cref="Undo"/> or <see cref="Redo"/> is running a command.</summary>
    public bool IsReplaying => _replaying;

    /// <summary>
    /// Records an edit that has already been applied (typing into a field, a drag that ended). It becomes the newest step and the redo list is
    /// discarded. If the newest step accepts it through <see cref="IUndoCommand.TryMerge"/>, the two become one step. Inside a transaction it joins the transaction.
    /// </summary>
    /// <param name="command">The edit.</param>
    /// <exception cref="ArgumentNullException"><paramref name="command"/> is null.</exception>
    public void Record(IUndoCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (_replaying)
        {
            return;
        }

        if (_open.Count > 0)
        {
            _open[^1].Add(command);
            return;
        }

        Push(command);
        RaiseChanged();
    }

    /// <summary>Records an edit that has already been applied, from two delegates.</summary>
    /// <param name="label">What the edit did, for the menu (may be empty).</param>
    /// <param name="undo">Takes the edit back.</param>
    /// <param name="redo">Applies it again.</param>
    /// <exception cref="ArgumentNullException">A delegate is null.</exception>
    public void Record(string label, Action undo, Action redo) => Record(new DelegateCommand(label, undo, redo));

    /// <summary>Applies an edit by running its <see cref="IUndoCommand.Redo"/> and records it, so the code that makes the change and the code that reverses it sit together.</summary>
    /// <param name="command">The edit, not yet applied.</param>
    /// <exception cref="ArgumentNullException"><paramref name="command"/> is null.</exception>
    public void Do(IUndoCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (_replaying)
        {
            return;
        }

        command.Redo();
        Record(command);
    }

    /// <summary>Applies an edit from two delegates and records it.</summary>
    /// <param name="label">What the edit does, for the menu (may be empty).</param>
    /// <param name="redo">Applies the edit; runs now, and again after an undo.</param>
    /// <param name="undo">Takes it back.</param>
    /// <exception cref="ArgumentNullException">A delegate is null.</exception>
    public void Do(string label, Action redo, Action undo) => Do(new DelegateCommand(label, undo, redo));

    /// <summary>
    /// Starts a transaction: every edit recorded until the returned scope is disposed becomes one step, undone and redone together. Transactions nest;
    /// the inner one joins the outer one. A transaction with no edits records nothing. Undo and redo are unavailable while one is open.
    /// </summary>
    /// <param name="label">The label of the whole step.</param>
    /// <returns>The scope; dispose it to end the transaction (<c>using var group = stack.BeginGroup("Paste");</c>).</returns>
    public IDisposable BeginGroup(string label = "")
    {
        var group = new GroupBuilder(this, label ?? "");
        _open.Add(group);
        return group;
    }

    /// <summary>Takes back the newest step, which moves to the redo list.</summary>
    /// <returns>False when there was nothing to undo (or a transaction is open).</returns>
    /// <exception cref="Exception">Whatever the command's <see cref="IUndoCommand.Undo"/> throws. The step stays where it was.</exception>
    public bool Undo()
    {
        if (!CanUndo || _replaying)
        {
            return false;
        }

        var command = _undo[^1];
        Replay(() => command.Undo());
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(command);
        _sealed = true;
        RaiseChanged();
        return true;
    }

    /// <summary>Applies the newest undone step again, which moves back to the undo list.</summary>
    /// <returns>False when there was nothing to redo (or a transaction is open).</returns>
    /// <exception cref="Exception">Whatever the command's <see cref="IUndoCommand.Redo"/> throws. The step stays where it was.</exception>
    public bool Redo()
    {
        if (!CanRedo || _replaying)
        {
            return false;
        }

        var command = _redo[^1];
        Replay(() => command.Redo());
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(command);
        _sealed = true;
        RaiseChanged();
        return true;
    }

    /// <summary>Says the document was just saved: the current state is the clean one, and the next edit does not merge into the step that was saved.</summary>
    public void MarkClean()
    {
        _cleanAt = _undo.Count;
        _sealed = true;
        RaiseChanged();
    }

    /// <summary>Ends merging: the next edit starts a new step even if the newest one would take it (the caret moved, another field got focus).</summary>
    public void Seal() => _sealed = true;

    /// <summary>Forgets all history, as when a document is opened or closed. The document counts as clean.</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _cleanAt = 0;
        _sealed = true;
        RaiseChanged();
    }

    private void Replay(Action run)
    {
        _replaying = true;
        try
        {
            run();
        }
        finally
        {
            _replaying = false;
        }
    }

    private void Push(IUndoCommand command)
    {
        // A new edit ends the redo branch; if the clean state was on it, the document can never be that state again.
        if (_redo.Count > 0)
        {
            if (_cleanAt > _undo.Count)
            {
                _cleanAt = -1;
            }

            _redo.Clear();
        }

        // Merging into the step that was saved would make the saved state unreachable by undo, so a saved step is never merged into.
        var mergeable = !_sealed && _undo.Count > 0 && _cleanAt != _undo.Count;
        if (mergeable && _undo[^1].TryMerge(command))
        {
            return;
        }

        _undo.Add(command);
        _sealed = false;
        Trim();
    }

    private bool Trim()
    {
        var over = _undo.Count - _limit;
        if (over <= 0)
        {
            return false;
        }

        _undo.RemoveRange(0, over);
        _cleanAt = _cleanAt >= over ? _cleanAt - over : -1;
        return true;
    }

    private void RaiseChanged()
    {
        if (_open.Count == 0)
        {
            Changed?.Invoke();
        }
    }

    private void End(GroupBuilder group)
    {
        // Scopes end in reverse order of opening; anything else is a bug in the caller, so say so rather than lose edits.
        if (_open.Count == 0 || !ReferenceEquals(_open[^1], group))
        {
            throw new InvalidOperationException("undo groups must end in the reverse order they began");
        }

        _open.RemoveAt(_open.Count - 1);
        if (group.Commands.Count == 0)
        {
            return;
        }

        IUndoCommand command = group.Commands.Count == 1 && group.Label.Length == 0 ? group.Commands[0] : new CompositeCommand(group.Label, [.. group.Commands]);
        if (_open.Count > 0)
        {
            _open[^1].Add(command);
            return;
        }

        Push(command);
        RaiseChanged();
    }

    private sealed class GroupBuilder(UndoHistory owner, string label) : IDisposable
    {
        private bool _ended;

        public string Label { get; } = label;

        public List<IUndoCommand> Commands { get; } = [];

        public void Add(IUndoCommand command)
        {
            // Inside a transaction the same merging applies between neighbours, so typing in a paste is still one piece.
            if (Commands.Count > 0 && Commands[^1].TryMerge(command))
            {
                return;
            }

            Commands.Add(command);
        }

        public void Dispose()
        {
            if (_ended)
            {
                return;
            }

            _ended = true;
            owner.End(this);
        }
    }

    private sealed class CompositeCommand(string label, IUndoCommand[] parts) : IUndoCommand
    {
        public string Label { get; } = label;

        // Reverse order going back, so each part sees the data as it was when it was recorded.
        public void Undo()
        {
            for (var i = parts.Length - 1; i >= 0; i--)
            {
                parts[i].Undo();
            }
        }

        public void Redo()
        {
            foreach (var part in parts)
            {
                part.Redo();
            }
        }
    }

    private sealed class DelegateCommand : IUndoCommand
    {
        private readonly Action _undo;
        private readonly Action _redo;

        public DelegateCommand(string label, Action undo, Action redo)
        {
            ArgumentNullException.ThrowIfNull(undo);
            ArgumentNullException.ThrowIfNull(redo);
            Label = label ?? "";
            _undo = undo;
            _redo = redo;
        }

        public string Label { get; }

        public void Undo() => _undo();

        public void Redo() => _redo();
    }
}
