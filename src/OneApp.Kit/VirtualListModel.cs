using System.Collections.Specialized;
using OneUI.Components;

namespace OneApp.Kit;

/// <summary>How a <see cref="VirtualList"/> selects rows.</summary>
public enum ListSelection
{
    /// <summary>Rows are not selectable. The list is a <c>list</c> of <c>listitem</c>s and the platform scrolls it with the arrow, Page and Home/End keys.</summary>
    None,

    /// <summary>At most one row is selected. The list is a <c>listbox</c> of <c>option</c>s and handles the arrow keys itself.</summary>
    One,

    /// <summary>Any number of rows are selected: Ctrl or Cmd with a click toggles, Shift with a click or an arrow key extends from the anchor row.</summary>
    Many,
}

/// <summary>
/// What a <see cref="VirtualList"/> shows: how many rows there are, which row has the keys, which rows are selected, and what changed in the data. The list
/// reads it; the app changes it.
/// </summary>
/// <remarks>
/// <para>The model keeps no items, so one list can sit over an array, a database cursor or an unbounded sequence. <see cref="VirtualListModel{T}"/> adds an
/// <see cref="IReadOnlyList{T}"/> and follows an <see cref="INotifyCollectionChanged"/> collection by itself.</para>
/// <para>Rows are identified by <see cref="Key"/>. With no key function a row is its position, so inserting or removing rows rebuilds every row after the
/// change; with one, a row keeps its content, its selection and its place on screen when rows come or go above it. All members are for the UI thread.</para>
/// </remarks>
public class VirtualListModel
{
    private int _count;
    private int _active = -1;
    private int _anchor = -1;
    private HashSet<object> _selected = [];
    private Func<int, object>? _key;
    private ListSelection _mode;

    /// <summary>Creates a model of <paramref name="count"/> rows.</summary>
    /// <param name="count">The number of rows; not negative.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    public VirtualListModel(int count = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        _count = count;
    }

    /// <summary>Raised after the data changed: the list reads the new count and rebuilds the rows the change reaches.</summary>
    public event Action<VirtualListChange>? Changed;

    /// <summary>Raised after the selection or the active row changed, whoever changed it.</summary>
    public event Action? SelectionChanged;

    /// <summary>Raised when the person activates a row with Enter or a double click, with the row's index.</summary>
    public event Action<int>? Activated;

    internal event Action<int, ScrollAlignment>? ScrollRequested;

    /// <summary>The number of rows.</summary>
    public int Count => _count;

    /// <summary>
    /// Gives a row's identity, so a row that moves (rows inserted above it) keeps its content and selection. Keys must be unique and comparable with
    /// <see cref="object.Equals(object?)"/>. Null (the default) makes a row's index its identity. Set it before the list is shown.
    /// </summary>
    public Func<int, object>? Key
    {
        get => _key;
        set
        {
            _key = value;
            _selected.Clear();
        }
    }

    /// <summary>How rows are selected. Changing it clears the selection.</summary>
    public ListSelection Selection
    {
        get => _mode;
        set
        {
            if (_mode != value)
            {
                _mode = value;
                _selected.Clear();
                _anchor = -1;
                SelectionChanged?.Invoke();
            }
        }
    }

    /// <summary>The row the keys are on (the one drawn with the focus ring and named by <c>aria-activedescendant</c>), or -1 for none.</summary>
    public int ActiveIndex => _active;

    /// <summary>The number of selected rows.</summary>
    public int SelectedCount => _selected.Count;

    /// <summary>The keys of the selected rows (a row's index when <see cref="Key"/> is null), in no particular order.</summary>
    public IReadOnlyCollection<object> SelectedKeys => _selected;

    /// <summary>The first row that is at least partly on screen, or -1 before the list was laid out. Set by the list.</summary>
    public int FirstVisible { get; internal set; } = -1;

    /// <summary>The last row that is at least partly on screen, or -1 before the list was laid out. Set by the list.</summary>
    public int LastVisible { get; internal set; } = -1;

    /// <summary>The number of row elements the list holds right now: the visible rows, the overscan and a row that has focus inside it. Set by the list.</summary>
    public int RenderedCount { get; internal set; }

    /// <summary>Gives the identity of row <paramref name="index"/>.</summary>
    /// <param name="index">A row index.</param>
    /// <returns>The key, or the index itself when there is no <see cref="Key"/> function.</returns>
    public object KeyOf(int index) => _key is null ? index : _key(index);

    /// <summary>Whether row <paramref name="index"/> is selected.</summary>
    /// <param name="index">A row index.</param>
    /// <returns>True when its key is in the selection.</returns>
    public bool IsSelected(int index) => _selected.Count != 0 && index >= 0 && index < _count && _selected.Contains(KeyOf(index));

    /// <summary>Starts again with <paramref name="count"/> rows: every row is built anew, and the selection and the active row are cleared when rows have no <see cref="Key"/>.</summary>
    /// <param name="count">The new number of rows.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    public void Reset(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        _count = count;
        if (_key is null)
        {
            _selected.Clear();
            _anchor = -1;
        }

        if (_active >= count)
        {
            _active = count - 1;
        }

        Changed?.Invoke(new VirtualListChange(VirtualListChangeKind.Reset, 0, count));
        SelectionChanged?.Invoke();
    }

    /// <summary>Says that rows were inserted: <paramref name="count"/> rows now start at <paramref name="index"/> and the rows from there on moved down.</summary>
    /// <param name="index">The index of the first new row, from 0 to <see cref="Count"/>.</param>
    /// <param name="count">How many rows came in; not negative.</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is out of range.</exception>
    public void Inserted(int index, int count = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _count);
        if (count == 0)
        {
            return;
        }

        _count = checked(_count + count);
        if (_active >= index)
        {
            _active += count;
        }

        if (_anchor >= index)
        {
            _anchor += count;
        }

        if (_key is null)
        {
            ShiftSelection(index, 0, count);
        }

        Changed?.Invoke(new VirtualListChange(VirtualListChangeKind.Inserted, index, count));
    }

    /// <summary>Says that rows were removed: the <paramref name="count"/> rows that started at <paramref name="index"/> are gone and the rows after them moved up.</summary>
    /// <param name="index">The index of the first removed row.</param>
    /// <param name="count">How many rows went; not negative.</param>
    /// <param name="keys">
    /// With a <see cref="Key"/> function, the keys the removed rows had, so they leave the selection. Read them before the data changes; the function itself no longer
    /// finds them. Null leaves any selected key of a removed row in the selection, where it matches nothing.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">The range is not inside the rows.</exception>
    public void Removed(int index, int count = 1, IEnumerable<object>? keys = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        if ((long)index + count > _count)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "The removed rows are not inside the list.");
        }

        if (count == 0)
        {
            return;
        }

        if (_key is not null && keys is not null)
        {
            foreach (object k in keys)
            {
                _selected.Remove(k);
            }
        }

        _count -= count;
        if (_active >= index + count)
        {
            _active -= count;
        }
        else if (_active >= index)
        {
            _active = Math.Min(index, _count - 1);
        }

        if (_anchor >= index + count)
        {
            _anchor -= count;
        }
        else if (_anchor >= index)
        {
            _anchor = -1;
        }

        if (_key is null)
        {
            ShiftSelection(index, count, 0);
        }

        Changed?.Invoke(new VirtualListChange(VirtualListChangeKind.Removed, index, count));
        SelectionChanged?.Invoke();
    }

    /// <summary>Says that the data of rows changed in place: the rows on screen among them are built again.</summary>
    /// <param name="index">The first changed row.</param>
    /// <param name="count">How many rows changed; not negative.</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is out of range.</exception>
    public void Replaced(int index, int count = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        Changed?.Invoke(new VirtualListChange(VirtualListChangeKind.Replaced, index, count));
    }

    /// <summary>Builds every row on screen again without changing the rows, the selection or the position, for a change that affects how all rows look.</summary>
    public void Invalidate() => Changed?.Invoke(new VirtualListChange(VirtualListChangeKind.Invalidated, 0, _count));

    /// <summary>
    /// Scrolls so that row <paramref name="index"/> is in view. Rows are placed by arithmetic, so the row need not exist yet. A request made before the list is
    /// shown is carried out when it first is.
    /// </summary>
    /// <param name="index">A row index from 0 to <see cref="Count"/> - 1.</param>
    /// <param name="alignment">Where the row lands: <see cref="ScrollAlignment.Start"/>, <see cref="ScrollAlignment.Center"/>, <see cref="ScrollAlignment.End"/>, or the smallest scroll that shows it (the default).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a row.</exception>
    public void ScrollToIndex(int index, ScrollAlignment alignment = ScrollAlignment.Nearest)
    {
        if ((uint)index >= (uint)_count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        ScrollRequested?.Invoke(index, alignment);
    }

    /// <summary>Moves the keys to row <paramref name="index"/> (or -1 for none) and scrolls it into view, without changing the selection.</summary>
    /// <param name="index">A row index or -1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a row or -1.</exception>
    public void SetActive(int index)
    {
        if (index < -1 || index >= _count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        if (index != _active)
        {
            _active = index;
            SelectionChanged?.Invoke();
        }

        if (index >= 0)
        {
            ScrollRequested?.Invoke(index, ScrollAlignment.Nearest);
        }
    }

    /// <summary>Selects row <paramref name="index"/> and makes it the active row; the other rows are deselected unless <paramref name="add"/> is true and the mode is <see cref="ListSelection.Many"/>.</summary>
    /// <param name="index">A row index.</param>
    /// <param name="add">Keep the rows already selected.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a row.</exception>
    /// <exception cref="InvalidOperationException"><see cref="Selection"/> is <see cref="ListSelection.None"/>.</exception>
    public void Select(int index, bool add = false)
    {
        RequireSelectable(index);
        if (!(add && _mode == ListSelection.Many))
        {
            _selected.Clear();
        }

        _selected.Add(KeyOf(index));
        _active = index;
        _anchor = index;
        SelectionChanged?.Invoke();
    }

    /// <summary>Flips the selection of row <paramref name="index"/> and makes it the active row. In <see cref="ListSelection.One"/> mode that selects it or clears it.</summary>
    /// <param name="index">A row index.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a row.</exception>
    /// <exception cref="InvalidOperationException"><see cref="Selection"/> is <see cref="ListSelection.None"/>.</exception>
    public void Toggle(int index)
    {
        RequireSelectable(index);
        object key = KeyOf(index);
        if (!_selected.Remove(key))
        {
            if (_mode == ListSelection.One)
            {
                _selected.Clear();
            }

            _selected.Add(key);
        }

        _active = index;
        _anchor = index;
        SelectionChanged?.Invoke();
    }

    /// <summary>Selects the rows from the anchor row (the one last selected or toggled) to <paramref name="index"/>, and makes <paramref name="index"/> the active row.</summary>
    /// <param name="index">A row index.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a row.</exception>
    /// <exception cref="InvalidOperationException"><see cref="Selection"/> is <see cref="ListSelection.None"/>.</exception>
    public void SelectRange(int index)
    {
        RequireSelectable(index);
        if (_mode != ListSelection.Many || _anchor < 0)
        {
            Select(index);
            return;
        }

        _selected.Clear();
        int from = Math.Min(_anchor, index);
        int to = Math.Max(_anchor, index);
        for (int i = from; i <= to; i++)
        {
            _selected.Add(KeyOf(i));
        }

        _active = index;
        SelectionChanged?.Invoke();
    }

    /// <summary>Selects every row. Only in <see cref="ListSelection.Many"/> mode, and it costs one key per row.</summary>
    /// <exception cref="InvalidOperationException">The mode is not <see cref="ListSelection.Many"/>.</exception>
    public void SelectAll()
    {
        if (_mode != ListSelection.Many)
        {
            throw new InvalidOperationException("Select all needs ListSelection.Many.");
        }

        _selected.Clear();
        for (int i = 0; i < _count; i++)
        {
            _selected.Add(KeyOf(i));
        }

        SelectionChanged?.Invoke();
    }

    /// <summary>Deselects every row. The active row stays.</summary>
    public void ClearSelection()
    {
        if (_selected.Count != 0)
        {
            _selected.Clear();
            SelectionChanged?.Invoke();
        }

        _anchor = -1;
    }

    internal void Activate(int index) => Activated?.Invoke(index);

    internal void SetActiveQuiet(int index) => _active = index;

    private void RequireSelectable(int index)
    {
        if (_mode == ListSelection.None)
        {
            throw new InvalidOperationException("The list is not selectable: set Selection to One or Many first.");
        }

        if ((uint)index >= (uint)_count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }
    }

    // With rows identified by position, a selected row's key is its index, so rows that moved carry their selection to their new index.
    private void ShiftSelection(int index, int removed, int inserted)
    {
        if (_selected.Count == 0)
        {
            return;
        }

        var next = new HashSet<object>(_selected.Count);
        foreach (object o in _selected)
        {
            int i = (int)o;
            if (i < index)
            {
                next.Add(i);
            }
            else if (i >= index + removed)
            {
                next.Add(i - removed + inserted);
            }
        }

        _selected = next;
    }
}

/// <summary>A <see cref="VirtualListModel"/> over a list of items. It follows the list when that list is an <see cref="INotifyCollectionChanged"/> (an <c>ObservableCollection&lt;T&gt;</c>).</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <remarks>Call <see cref="Dispose"/> when the list outlives the model, so the model stops listening. All members are for the UI thread.</remarks>
public sealed class VirtualListModel<T> : VirtualListModel, IDisposable
{
    private readonly INotifyCollectionChanged? _observable;
    private Func<T, object>? _itemKey;
    private bool _following = true;

    /// <summary>Creates a model over <paramref name="items"/>, which is read by index and never copied.</summary>
    /// <param name="items">The items. When it also implements <see cref="INotifyCollectionChanged"/>, the model follows it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    public VirtualListModel(IReadOnlyList<T> items)
        : base((items ?? throw new ArgumentNullException(nameof(items))).Count)
    {
        Items = items;
        _observable = items as INotifyCollectionChanged;
        if (_observable is not null)
        {
            _observable.CollectionChanged += OnCollectionChanged;
        }
    }

    /// <summary>The items.</summary>
    public IReadOnlyList<T> Items { get; }

    /// <summary>Gets item <paramref name="index"/>.</summary>
    /// <param name="index">A row index.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an item.</exception>
    public T this[int index] => Items[index];

    /// <summary>Identifies rows by a value of their item, so they keep content, selection and place when rows come or go above them.</summary>
    /// <param name="key">Gives an item's unique key.</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    public void KeyBy(Func<T, object> key)
    {
        ArgumentNullException.ThrowIfNull(key);
        _itemKey = key;
        Key = i => key(Items[i]);
    }

    /// <summary>Turns a function of an item into the index-based template a <see cref="VirtualList"/> takes.</summary>
    /// <param name="build">Creates the row's component for an item; it is called when the row comes into view, on the UI thread.</param>
    /// <returns>A template for <see cref="VirtualList.ItemTemplate"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="build"/> is null.</exception>
    public Func<int, Component> Template(Func<T, Component> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        return i => build(Items[i]);
    }

    /// <summary>Stops following the collection.</summary>
    public void Dispose()
    {
        if (_following && _observable is not null)
        {
            _observable.CollectionChanged -= OnCollectionChanged;
            _following = false;
        }
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        int count = Items.Count;
        try
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add when e.NewStartingIndex >= 0 && e.NewItems is { Count: > 0 } added && count == Count + added.Count:
                    Inserted(e.NewStartingIndex, added.Count);
                    return;
                case NotifyCollectionChangedAction.Remove when e.OldStartingIndex >= 0 && e.OldItems is { Count: > 0 } removed && count == Count - removed.Count:
                    Removed(e.OldStartingIndex, removed.Count, _itemKey is null ? null : removed.Cast<T>().Select(_itemKey));
                    return;
                case NotifyCollectionChangedAction.Replace when e.NewStartingIndex >= 0 && e.NewItems is { Count: > 0 } replaced && count == Count:
                    Replaced(e.NewStartingIndex, replaced.Count);
                    return;
                default:
                    Reset(count);
                    return;
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            // A collection that reports an index it does not have is treated as a reset.
            Reset(count);
        }
    }
}

/// <summary>What happened to a <see cref="VirtualListModel"/>'s data.</summary>
public enum VirtualListChangeKind
{
    /// <summary>The rows were replaced wholesale.</summary>
    Reset,

    /// <summary>Rows were inserted.</summary>
    Inserted,

    /// <summary>Rows were removed.</summary>
    Removed,

    /// <summary>Rows changed in place.</summary>
    Replaced,

    /// <summary>The rows are the same but must be built again.</summary>
    Invalidated,
}

/// <summary>A change to a <see cref="VirtualListModel"/>: what, where and how many rows.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Index">The first row it reaches.</param>
/// <param name="Count">The number of rows it reaches (for a reset, the new count).</param>
public readonly record struct VirtualListChange(VirtualListChangeKind Kind, int Index, int Count);
