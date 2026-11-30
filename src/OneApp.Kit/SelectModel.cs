namespace OneApp.Kit;

/// <summary>
/// The shared state of one <see cref="SelectBox"/>: the chosen value, whether the list is open and which option is current. The app creates one, passes it
/// as <c>Model</c> to the select and every <see cref="SelectItem"/>, and may read or set <see cref="Value"/> and <see cref="Open"/> at any time.
/// </summary>
/// <remarks>Not thread-safe; use it on the UI thread like the components that share it.</remarks>
public sealed class SelectModel
{
    internal const int ItemHeight = 28;
    internal const int LabelHeight = 24;
    internal const int SeparatorHeight = 9;
    internal const int ListPadding = 4;

    private readonly List<Entry> _entries = [];
    private readonly System.Text.StringBuilder _typed = new();
    private long _typedAt;
    private string? _value;
    private bool _open;

    /// <summary>Creates a model with nothing chosen.</summary>
    public SelectModel()
    {
    }

    /// <summary>Creates a model with a value chosen.</summary>
    /// <param name="value">The <see cref="SelectItem.Value"/> chosen at the start, or null for none.</param>
    public SelectModel(string? value) => _value = value;

    /// <summary>The chosen option's value, or null when nothing is chosen. Setting it raises <see cref="Changed"/> and <see cref="ValueChanged"/> when it differs.</summary>
    public string? Value
    {
        get => _value;
        set
        {
            if (_value != value)
            {
                _value = value;
                Changed?.Invoke();
                ValueChanged?.Invoke(value);
            }
        }
    }

    /// <summary>Whether the list is showing. Setting it raises <see cref="Changed"/> and <see cref="OpenChanged"/> when it differs.</summary>
    public bool Open
    {
        get => _open;
        set
        {
            if (_open != value)
            {
                _open = value;
                Active = value ? ItemFor(_value) ?? FirstEnabled() : null;
                Changed?.Invoke();
                OpenChanged?.Invoke(value);
            }
        }
    }

    /// <summary>Raised after the value, the open state or the current option changes, for the components that show them.</summary>
    public event Action? Changed;

    /// <summary>Raised with the new value after <see cref="Value"/> changes, for the app.</summary>
    public event Action<string?>? ValueChanged;

    /// <summary>Raised with the new value after <see cref="Open"/> changes, for the app.</summary>
    public event Action<bool>? OpenChanged;

    /// <summary>The option the keys are on while the list is open; null when closed.</summary>
    internal SelectItem? Active { get; private set; }

    /// <summary>The text of the chosen option, or null when nothing is chosen or the option is not in the list.</summary>
    internal string? SelectedText => ItemFor(_value)?.Text;

    internal void RaiseChanged() => Changed?.Invoke();

    internal void Add(SelectItem item) => _entries.Add(new Entry(ItemHeight, item));

    internal void AddFiller(object owner, int height) => _entries.Add(new Entry(height, null, owner));

    internal void Remove(object owner)
    {
        _entries.RemoveAll(e => ReferenceEquals(e.Item, owner) || ReferenceEquals(e.Owner, owner));
        if (ReferenceEquals(Active, owner))
        {
            Active = null;
        }
    }

    /// <summary>The distance from the top of the list to the top of the chosen option (or the first one), and the list's total height; for aligning the chosen option with the trigger.</summary>
    internal (int Offset, int Total) Metrics()
    {
        int y = ListPadding;
        int offset = -1;
        SelectItem? target = ItemFor(_value) ?? FirstEnabled();
        foreach (Entry e in _entries)
        {
            if (offset < 0 && e.Item is not null && ReferenceEquals(e.Item, target))
            {
                offset = y;
            }

            y += e.Height;
        }

        return (Math.Max(offset, ListPadding), y + ListPadding);
    }

    internal void SetActive(SelectItem? item)
    {
        if (!ReferenceEquals(Active, item))
        {
            Active = item;
            Changed?.Invoke();
        }
    }

    internal void Choose(SelectItem item)
    {
        if (!item.Disabled)
        {
            _open = false;
            Active = null;
            _value = item.Value;
            Changed?.Invoke();
            ValueChanged?.Invoke(item.Value);
            OpenChanged?.Invoke(false);
        }
    }

    private SelectItem? ItemFor(string? value) => value is null ? null : _entries.Select(e => e.Item).FirstOrDefault(i => i is not null && i.Value == value);

    private SelectItem? FirstEnabled() => _entries.Select(e => e.Item).FirstOrDefault(i => i is { Disabled: false });

    private List<SelectItem> Enabled() => _entries.Select(e => e.Item).OfType<SelectItem>().Where(i => !i.Disabled).ToList();

    /// <summary>Moves the current option for Up, Down, Home or End; the ends stop rather than wrap.</summary>
    /// <returns>True when the key was one of those.</returns>
    internal bool Navigate(string key)
    {
        List<SelectItem> items = Enabled();
        if (key is not ("ArrowDown" or "ArrowUp" or "Home" or "End"))
        {
            return false;
        }

        if (items.Count == 0)
        {
            return true;
        }

        int at = Active is null ? -1 : items.IndexOf(Active);
        int to = key switch
        {
            "Home" => 0,
            "End" => items.Count - 1,
            "ArrowDown" => Math.Min(at + 1, items.Count - 1),
            _ => at < 0 ? items.Count - 1 : Math.Max(at - 1, 0),
        };
        SetActive(items[to]);
        return true;
    }

    /// <summary>Moves the current option to the next one whose text starts with the characters typed in the last second.</summary>
    /// <returns>True when the key was a printable character.</returns>
    internal bool Typeahead(string key)
    {
        if (key.Length != 1 || char.IsControl(key[0]) || (key[0] == ' ' && _typed.Length == 0))
        {
            return false;
        }

        long now = Environment.TickCount64;
        if (now - _typedAt > 1000)
        {
            _typed.Clear();
        }

        _typedAt = now;
        _typed.Append(key);
        string prefix = _typed.ToString();
        bool repeated = prefix.Length > 1 && prefix.All(c => char.ToUpperInvariant(c) == char.ToUpperInvariant(prefix[0]));
        string search = repeated ? prefix[..1] : prefix;
        List<SelectItem> items = Enabled();
        int at = Active is null ? -1 : items.IndexOf(Active);
        int start = repeated || prefix.Length == 1 ? at + 1 : Math.Max(at, 0);
        for (int i = 0; i < items.Count; i++)
        {
            SelectItem it = items[(start + i) % items.Count];
            if (it.Text.StartsWith(search, StringComparison.CurrentCultureIgnoreCase))
            {
                SetActive(it);
                break;
            }
        }

        return true;
    }

    private readonly record struct Entry(int Height, SelectItem? Item, object? Owner = null);
}
