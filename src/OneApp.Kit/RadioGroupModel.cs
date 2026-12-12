namespace OneApp.Kit;

/// <summary>
/// The shared state of one radio group: which option is chosen and which radios exist. The app creates one, passes it as <c>Model</c> to
/// <see cref="RadioGroup"/> and every <see cref="RadioGroupItem"/>, and may read or set <see cref="Value"/> at any time.
/// </summary>
/// <remarks>Not thread-safe; use it on the UI thread like the components that share it.</remarks>
public sealed class RadioGroupModel
{
    private readonly List<RadioGroupItem> _items = [];
    private string _value;
    private bool _disabled;

    /// <summary>Creates a model with the given option chosen.</summary>
    /// <param name="value">The <see cref="RadioGroupItem.Value"/> that starts chosen, or the empty string for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    public RadioGroupModel(string value = "")
    {
        ArgumentNullException.ThrowIfNull(value);
        _value = value;
    }

    /// <summary>The chosen option's value, or the empty string when none is chosen. Setting it chooses that option and raises <see cref="Changed"/> if it differs.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public string Value
    {
        get => _value;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (_value != value)
            {
                _value = value;
                Changed?.Invoke();
                ValueChanged?.Invoke(value);
            }
        }
    }

    /// <summary>Whether every radio of the group is dimmed and takes no input. Raises <see cref="Changed"/> when it changes.</summary>
    public bool Disabled
    {
        get => _disabled;
        set
        {
            if (_disabled != value)
            {
                _disabled = value;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>Raised after <see cref="Value"/> or <see cref="Disabled"/> changes, for the components that show them.</summary>
    public event Action? Changed;

    /// <summary>Raised with the new value after <see cref="Value"/> changes, for the app.</summary>
    public event Action<string>? ValueChanged;

    // Registering and unregistering change which radio is the tab stop, so the radios already built look again.
    internal void Register(RadioGroupItem item)
    {
        _items.Add(item);
        Changed?.Invoke();
    }

    internal void Unregister(RadioGroupItem item)
    {
        _items.Remove(item);
        Changed?.Invoke();
    }

    /// <summary>
    /// Whether this radio is the one in the Tab order: the chosen one, or the first enabled one while none is chosen (the roving tabindex of the
    /// WAI-ARIA radio group pattern).
    /// </summary>
    internal bool IsTabStop(RadioGroupItem item)
    {
        if (_disabled || item.Disabled)
        {
            return false;
        }

        foreach (RadioGroupItem other in _items)
        {
            if (other.Value == _value && !other.Disabled)
            {
                return other == item;
            }
        }

        foreach (RadioGroupItem other in _items)
        {
            if (!other.Disabled)
            {
                return other == item;
            }
        }

        return false;
    }

    /// <summary>
    /// Handles an arrow key on the radio <paramref name="from"/> as the WAI-ARIA radio group pattern describes: Down and Right choose the next
    /// enabled radio, Up and Left the previous one, wrapping; focus goes with the choice.
    /// </summary>
    /// <returns>True when the key was an arrow key (the caller should prevent its default action, which would scroll).</returns>
    internal bool Navigate(RadioGroupItem from, string key)
    {
        int step = key is "ArrowDown" or "ArrowRight" ? 1 : key is "ArrowUp" or "ArrowLeft" ? -1 : 0;
        if (step == 0)
        {
            return false;
        }

        int n = _items.Count;
        int at = _items.IndexOf(from);
        if (_disabled || at < 0)
        {
            return true;
        }

        for (int i = 1; i < n; i++)
        {
            RadioGroupItem next = _items[(((at + (step * i)) % n) + n) % n];
            if (!next.Disabled)
            {
                Value = next.Value;
                next.FocusButton();
                break;
            }
        }

        return true;
    }
}
