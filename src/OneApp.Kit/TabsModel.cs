namespace OneApp.Kit;

/// <summary>
/// The shared state of one set of tabs: which tab is selected and which triggers exist. The app creates one, passes it as <c>Model</c> to
/// <see cref="Tabs"/>, <see cref="TabsList"/>, every <see cref="TabsTrigger"/> and every <see cref="TabsContent"/>, and may read or set
/// <see cref="Value"/> at any time.
/// </summary>
/// <remarks>Not thread-safe; use it on the UI thread like the components that share it.</remarks>
public sealed class TabsModel
{
    private readonly List<TabsTrigger> _triggers = [];
    private string _value;

    /// <summary>Creates a model with the given tab selected.</summary>
    /// <param name="value">The <see cref="TabsTrigger.Value"/> of the tab that starts selected.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    public TabsModel(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        _value = value;
    }

    /// <summary>The selected tab's value. Setting it selects that tab and raises <see cref="Changed"/> if it differs.</summary>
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

    /// <summary>The direction the tabs are laid out; decides which arrow keys move the selection.</summary>
    public Orientation Orientation { get; set; }

    /// <summary>Raised after <see cref="Value"/> changes, for the components that show the selection.</summary>
    public event Action? Changed;

    /// <summary>Raised with the new value after <see cref="Value"/> changes, for the app.</summary>
    public event Action<string>? ValueChanged;

    internal void Register(TabsTrigger trigger) => _triggers.Add(trigger);

    internal void Unregister(TabsTrigger trigger) => _triggers.Remove(trigger);

    internal bool AnyEnabledSelected()
    {
        foreach (TabsTrigger t in _triggers)
        {
            if (t.Value == _value)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Handles a navigation key as the WAI-ARIA tabs pattern describes: the arrow keys along the orientation move to the next or previous enabled tab and wrap, Home and End go to the first and last enabled tab. The new tab is selected at once.</summary>
    /// <param name="key">The <c>KeyboardEvent.Key</c> value.</param>
    /// <returns>True when the key was a navigation key for this orientation (the caller should prevent its default action, which would scroll).</returns>
    internal bool Navigate(string key)
    {
        bool horizontal = Orientation == Orientation.Horizontal;
        int step = key == (horizontal ? "ArrowRight" : "ArrowDown") ? 1 : key == (horizontal ? "ArrowLeft" : "ArrowUp") ? -1 : 0;
        bool home = key == "Home";
        bool end = key == "End";
        if (step == 0 && !home && !end)
        {
            return false;
        }

        int n = _triggers.Count;
        if (n == 0)
        {
            return true;
        }

        int current = _triggers.FindIndex(t => t.Value == _value);
        int next = -1;
        if (home || end)
        {
            for (int i = 0; i < n; i++)
            {
                int k = home ? i : n - 1 - i;
                if (!_triggers[k].Disabled)
                {
                    next = k;
                    break;
                }
            }
        }
        else
        {
            int from = current < 0 ? (step > 0 ? -1 : 0) : current;
            for (int i = 1; i <= n; i++)
            {
                int k = (((from + (step * i)) % n) + n) % n;
                if (!_triggers[k].Disabled)
                {
                    next = k;
                    break;
                }
            }
        }

        if (next >= 0)
        {
            // Automatic activation: the arrow selects the tab and keyboard focus goes with it (WAI-ARIA authoring practices, tabs pattern).
            Value = _triggers[next].Value;
            _triggers[next].FocusButton();
        }

        return true;
    }
}
