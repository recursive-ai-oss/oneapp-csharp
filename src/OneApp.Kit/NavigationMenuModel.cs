namespace OneApp.Kit;

/// <summary>
/// The shared state of one <see cref="NavigationMenu"/>: which item's panel is open. The app creates one and passes it as <c>Model</c> to the menu and every
/// <see cref="NavigationMenuItem"/>, and may open or close a panel from code.
/// </summary>
/// <remarks>Not thread-safe; use it on the UI thread like the components that share it.</remarks>
public sealed class NavigationMenuModel
{
    private readonly List<NavigationMenuItem> _items = [];
    private string? _value;

    /// <summary>The <see cref="NavigationMenuItem.Value"/> of the item whose panel is open, or null when none is. Setting it raises <see cref="Changed"/> when it differs.</summary>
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

    /// <summary>Raised after <see cref="Value"/> changes, for the components that show it.</summary>
    public event Action? Changed;

    /// <summary>Raised with the new value after <see cref="Value"/> changes, for the app.</summary>
    public event Action<string?>? ValueChanged;

    internal void Register(NavigationMenuItem item) => _items.Add(item);

    internal void Unregister(NavigationMenuItem item) => _items.Remove(item);

    internal int IndexOf(NavigationMenuItem item) => _items.IndexOf(item);

    internal NavigationMenuItem? Neighbour(int from, int step)
    {
        int n = _items.Count;
        for (int i = 1; i <= n; i++)
        {
            NavigationMenuItem m = _items[((((from + (step * i)) % n) + n) % n)];
            if (!m.Disabled)
            {
                return m;
            }
        }

        return null;
    }

    internal NavigationMenuItem? First() => _items.Find(m => !m.Disabled);

    internal NavigationMenuItem? Last() => _items.FindLast(m => !m.Disabled);
}
