using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// The shared state of one <see cref="DropdownMenu"/>: whether it is open and which item is current. The app creates one, passes it as
/// <c>Model</c> to the menu and every item, and may open or close the menu from code.
/// </summary>
/// <remarks>Not thread-safe; use it on the UI thread like the components that share it.</remarks>
public sealed class MenuModel
{
    private readonly List<IMenuEntry> _items = [];
    private readonly System.Text.StringBuilder _typed = new();
    private long _typedAt;
    private bool _open;

    /// <summary>Whether the menu is showing. Setting it raises <see cref="Changed"/> and <see cref="OpenChanged"/> when it differs.</summary>
    public bool Open
    {
        get => _open;
        set
        {
            if (_open != value)
            {
                _open = value;
                if (!value)
                {
                    Current = null;
                    PendingFocus = MenuFocus.Menu;
                }

                Changed?.Invoke();
                OpenChanged?.Invoke(value);
            }
        }
    }

    /// <summary>Raised after <see cref="Open"/> changes, for the components that show it.</summary>
    public event Action? Changed;

    /// <summary>Raised with the new value after <see cref="Open"/> changes, for the app.</summary>
    public event Action<bool>? OpenChanged;

    /// <summary>Opens the menu with the first item focused, as a key press on the trigger does.</summary>
    public void OpenWithFirstItem()
    {
        PendingFocus = MenuFocus.First;
        Open = true;
    }

    /// <summary>Opens the menu with the last item focused, as Up Arrow on the trigger does.</summary>
    public void OpenWithLastItem()
    {
        PendingFocus = MenuFocus.Last;
        Open = true;
    }

    /// <summary>
    /// Opens the menu at a point in the window, as a context menu does: <paramref name="x"/> and <paramref name="y"/> are in CSS pixels from the window's top-left
    /// corner, and the menu's top-left corner goes there (flipped or shifted to stay on screen). Use it with a <see cref="ContextMenu"/> sharing this model.
    /// </summary>
    public void OpenAt(double x, double y) => OpenAt(x, y, MenuFocus.Menu);

    internal void OpenAt(double x, double y, MenuFocus focus)
    {
        PointX = x;
        PointY = y;
        if (_open)
        {
            Open = false;
        }

        PendingFocus = focus;
        Open = true;
    }

    internal double PointX { get; set; }

    internal double PointY { get; set; }

    internal MenuFocus PendingFocus { get; set; }

    internal IMenuEntry? Current { get; set; }

    internal void Register(IMenuEntry item) => _items.Add(item);

    internal void Unregister(IMenuEntry item)
    {
        _items.Remove(item);
        if (ReferenceEquals(Current, item))
        {
            Current = null;
        }
    }

    internal int Count => _items.Count;

    /// <summary>Moves to the item a navigation key asks for and focuses it.</summary>
    /// <returns>True when the key was a menu key (the caller prevents its default action).</returns>
    internal bool Navigate(string key)
    {
        int n = _items.Count;
        switch (key)
        {
            case "ArrowDown":
                return Step(1);
            case "ArrowUp":
                return Step(-1);
            case "Home":
                return Go(FindFrom(-1, 1, wrap: false));
            case "End":
                return Go(FindFrom(n, -1, wrap: false));
            default:
                return false;
        }
    }

    private bool Step(int dir)
    {
        int at = Current is null ? -1 : _items.IndexOf(Current);
        Go(at < 0 ? FindFrom(dir > 0 ? -1 : _items.Count, dir, wrap: false) : FindFrom(at, dir, wrap: true));
        return true;
    }

    private bool Go(int index)
    {
        if (index >= 0)
        {
            _items[index].FocusItem();
        }

        return true;
    }

    // The next enabled item from `from` in direction `dir`; with wrap it passes the end, without it stops there.
    private int FindFrom(int from, int dir, bool wrap)
    {
        int n = _items.Count;
        for (int i = 1; i <= n; i++)
        {
            int k = from + (dir * i);
            if (wrap)
            {
                k = ((k % n) + n) % n;
            }
            else if (k < 0 || k >= n)
            {
                return -1;
            }

            if (!_items[k].Disabled)
            {
                return k;
            }
        }

        return -1;
    }

    /// <summary>Handles a printable key: moves to the next enabled item whose text starts with the characters typed in the last second.</summary>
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
        int at = Current is null ? -1 : _items.IndexOf(Current);
        int n = _items.Count;
        // A new search starts after the current item, so typing one letter repeatedly cycles through the items that begin with it;
        // a growing prefix may stay on the current item.
        int start = repeated || prefix.Length == 1 ? at + 1 : Math.Max(at, 0);
        for (int i = 0; i < n; i++)
        {
            IMenuEntry it = _items[(((start + i) % n) + n) % n];
            if (!it.Disabled && it.TextValue is { } text && text.StartsWith(search, StringComparison.CurrentCultureIgnoreCase))
            {
                it.FocusItem();
                return true;
            }
        }

        return true;
    }

    internal void FocusFirstOrLast()
    {
        MenuFocus f = PendingFocus;
        PendingFocus = MenuFocus.Menu;
        if (f == MenuFocus.First)
        {
            Go(FindFrom(-1, 1, wrap: false));
        }
        else if (f == MenuFocus.Last)
        {
            Go(FindFrom(_items.Count, -1, wrap: false));
        }
    }
}

/// <summary>What gets focus when a menu opens.</summary>
internal enum MenuFocus
{
    Menu,
    First,
    Last,
}

/// <summary>An item a <see cref="MenuModel"/> can move focus to.</summary>
internal interface IMenuEntry
{
    bool Disabled { get; }

    string? TextValue { get; }

    void FocusItem();
}
