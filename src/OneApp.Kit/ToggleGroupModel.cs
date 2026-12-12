namespace OneApp.Kit;

/// <summary>
/// The shared state of one <see cref="ToggleGroup"/>: which items are on, how the items look and which items exist. The app creates one, passes it as
/// <c>Model</c> to the <see cref="ToggleGroup"/> and every <see cref="ToggleGroupItem"/>, and may read or change the pressed items at any time.
/// </summary>
/// <remarks>Set <see cref="Variant"/>, <see cref="Size"/>, <see cref="Spacing"/> and <see cref="Orientation"/> when creating it. Not thread-safe; use it on the UI thread like the components that share it.</remarks>
public sealed class ToggleGroupModel
{
    private readonly List<ToggleGroupItem> _items = [];
    private readonly List<string> _on = [];
    private string? _tabValue;

    /// <summary>Creates a model.</summary>
    /// <param name="multiple">Whether several items may be on at once. When false, turning an item on turns the others off.</param>
    /// <param name="on">The values of the items that start on (at most one when <paramref name="multiple"/> is false; the first is kept).</param>
    public ToggleGroupModel(bool multiple = false, params string[] on)
    {
        Multiple = multiple;
        foreach (string v in on ?? [])
        {
            if (!_on.Contains(v) && (multiple || _on.Count == 0))
            {
                _on.Add(v);
            }
        }
    }

    /// <summary>Whether several items may be on at once.</summary>
    public bool Multiple { get; }

    /// <summary>The look of the items.</summary>
    public ToggleVariant Variant { get; set; }

    /// <summary>The size of the items.</summary>
    public ToggleSize Size { get; set; }

    /// <summary>The gap between items in units of 4 px. At 0 (the default) the items are joined into one bar.</summary>
    public int Spacing { get; set; }

    /// <summary>The direction the items are laid out; decides which arrow keys move focus.</summary>
    public Orientation Orientation { get; set; }

    /// <summary>The values of the items that are on, in the order they were turned on.</summary>
    public IReadOnlyList<string> Values => _on;

    /// <summary>The value of the first item that is on, or the empty string when none is; the natural read for a group that is not <see cref="Multiple"/>.</summary>
    public string Value => _on.Count > 0 ? _on[0] : "";

    /// <summary>Raised after the items that are on change, or the focus stop moves, for the components that show them.</summary>
    public event Action? Changed;

    /// <summary>Raised with the items that are on after they change, for the app.</summary>
    public event Action<IReadOnlyList<string>>? ValuesChanged;

    /// <summary>Whether the item with this value is on.</summary>
    /// <param name="value">The item's <see cref="ToggleGroupItem.Value"/>.</param>
    /// <returns>True when it is on.</returns>
    public bool IsOn(string value) => _on.Contains(value);

    /// <summary>Flips an item (turning the others off unless <see cref="Multiple"/>).</summary>
    /// <param name="value">The item's <see cref="ToggleGroupItem.Value"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    public void Toggle(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!_on.Remove(value))
        {
            if (!Multiple)
            {
                _on.Clear();
            }

            _on.Add(value);
        }

        Changed?.Invoke();
        ValuesChanged?.Invoke(_on);
    }

    // Registering and unregistering change which radio is the tab stop, so the radios already built look again.
    internal void Register(ToggleGroupItem item)
    {
        _items.Add(item);
        Changed?.Invoke();
    }

    internal void Unregister(ToggleGroupItem item)
    {
        _items.Remove(item);
        Changed?.Invoke();
    }

    /// <summary>The one item in the Tab order: the one last focused, else the first that is on, else the first enabled item (a roving tabindex).</summary>
    internal bool IsTabStop(ToggleGroupItem item)
    {
        if (item.Disabled)
        {
            return false;
        }

        if (_tabValue is not null)
        {
            foreach (ToggleGroupItem other in _items)
            {
                if (other.Value == _tabValue && !other.Disabled)
                {
                    return other == item;
                }
            }
        }

        foreach (ToggleGroupItem other in _items)
        {
            if (!other.Disabled && _on.Contains(other.Value))
            {
                return other == item;
            }
        }

        foreach (ToggleGroupItem other in _items)
        {
            if (!other.Disabled)
            {
                return other == item;
            }
        }

        return false;
    }

    internal void SetTabStop(ToggleGroupItem item)
    {
        if (_tabValue != item.Value)
        {
            _tabValue = item.Value;
            Changed?.Invoke();
        }
    }

    /// <summary>Moves focus on an arrow key along the orientation, on Home and End, as the WAI-ARIA toolbar pattern describes; the keys do not change what is on.</summary>
    /// <returns>True when the key was a navigation key for this orientation.</returns>
    internal bool Navigate(ToggleGroupItem from, string key)
    {
        bool horizontal = Orientation == Orientation.Horizontal;
        int step = key == (horizontal ? "ArrowRight" : "ArrowDown") ? 1 : key == (horizontal ? "ArrowLeft" : "ArrowUp") ? -1 : 0;
        bool home = key == "Home";
        bool end = key == "End";
        if (step == 0 && !home && !end)
        {
            return false;
        }

        int n = _items.Count;
        int at = _items.IndexOf(from);
        ToggleGroupItem? target = null;
        if (home || end)
        {
            for (int i = 0; i < n && target is null; i++)
            {
                ToggleGroupItem c = _items[home ? i : n - 1 - i];
                target = c.Disabled ? null : c;
            }
        }
        else if (at >= 0)
        {
            for (int i = 1; i < n && target is null; i++)
            {
                ToggleGroupItem c = _items[(((at + (step * i)) % n) + n) % n];
                target = c.Disabled ? null : c;
            }
        }

        if (target is not null)
        {
            SetTabStop(target);
            target.FocusButton();
        }

        return true;
    }
}
