namespace OneApp.Kit;

/// <summary>
/// The shared state of one <see cref="Accordion"/>: which items are open and which items exist. The app creates one, passes it as <c>Model</c> to the
/// <see cref="Accordion"/> and every <see cref="AccordionItem"/>, and may read or change the open items at any time.
/// </summary>
/// <remarks>Not thread-safe; use it on the UI thread like the components that share it.</remarks>
public sealed class AccordionModel
{
    private readonly List<AccordionItem> _items = [];
    private readonly List<string> _open = [];

    /// <summary>Creates a model.</summary>
    /// <param name="multiple">Whether several items may be open at once. When false, opening an item closes the others.</param>
    /// <param name="open">The values of the items that start open (at most one when <paramref name="multiple"/> is false; the first is kept).</param>
    public AccordionModel(bool multiple = false, params string[] open)
    {
        Multiple = multiple;
        Collapsible = true;
        foreach (string v in open ?? [])
        {
            if (!_open.Contains(v) && (multiple || _open.Count == 0))
            {
                _open.Add(v);
            }
        }
    }

    /// <summary>Whether several items may be open at once.</summary>
    public bool Multiple { get; }

    /// <summary>For a model that is not <see cref="Multiple"/>: whether the open item may be closed again by choosing it. Default true.</summary>
    public bool Collapsible { get; set; }

    /// <summary>The values of the open items, in the order they were opened.</summary>
    public IReadOnlyList<string> Values => _open;

    /// <summary>The value of the first open item, or the empty string when none is open; the natural read for a single-open accordion.</summary>
    public string Value => _open.Count > 0 ? _open[0] : "";

    /// <summary>Raised after the open items change, for the components that show them.</summary>
    public event Action? Changed;

    /// <summary>Raised with the open items after they change, for the app.</summary>
    public event Action<IReadOnlyList<string>>? ValuesChanged;

    /// <summary>Whether the item with this value is open.</summary>
    /// <param name="value">The item's <see cref="AccordionItem.Value"/>.</param>
    /// <returns>True when it is open.</returns>
    public bool IsOpen(string value) => _open.Contains(value);

    /// <summary>Opens an item (closing the others unless <see cref="Multiple"/>).</summary>
    /// <param name="value">The item's <see cref="AccordionItem.Value"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    public void Open(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (_open.Contains(value))
        {
            return;
        }

        if (!Multiple)
        {
            _open.Clear();
        }

        _open.Add(value);
        Raise();
    }

    /// <summary>Closes an item.</summary>
    /// <param name="value">The item's <see cref="AccordionItem.Value"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    public void Close(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (_open.Remove(value))
        {
            Raise();
        }
    }

    /// <summary>
    /// What choosing an item's header does: opens it when closed, and closes it when open (unless this is a single-open accordion that is not <see cref="Collapsible"/>).
    /// </summary>
    /// <param name="value">The item's <see cref="AccordionItem.Value"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    public void Toggle(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!IsOpen(value))
        {
            Open(value);
        }
        else if (Multiple || Collapsible)
        {
            Close(value);
        }
    }

    internal void Register(AccordionItem item) => _items.Add(item);

    internal void Unregister(AccordionItem item) => _items.Remove(item);

    private void Raise()
    {
        Changed?.Invoke();
        ValuesChanged?.Invoke(_open);
    }

    /// <summary>
    /// Handles a navigation key on an item's header as the WAI-ARIA accordion pattern describes: Down and Up move focus to the next and previous enabled
    /// header (wrapping), Home and End to the first and last.
    /// </summary>
    /// <returns>True when the key was a navigation key (the caller should prevent its default action).</returns>
    internal bool Navigate(AccordionItem from, string key)
    {
        bool home = key == "Home";
        bool end = key == "End";
        int step = key == "ArrowDown" ? 1 : key == "ArrowUp" ? -1 : 0;
        if (step == 0 && !home && !end)
        {
            return false;
        }

        int n = _items.Count;
        int at = _items.IndexOf(from);
        AccordionItem? target = null;
        if (home || end)
        {
            for (int i = 0; i < n && target is null; i++)
            {
                AccordionItem c = _items[home ? i : n - 1 - i];
                target = c.Disabled ? null : c;
            }
        }
        else if (at >= 0)
        {
            for (int i = 1; i < n && target is null; i++)
            {
                AccordionItem c = _items[(((at + (step * i)) % n) + n) % n];
                target = c.Disabled ? null : c;
            }
        }

        target?.FocusHeader();
        return true;
    }
}
