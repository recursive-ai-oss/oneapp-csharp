namespace OneApp.Kit;

/// <summary>
/// The shared state of one <see cref="Menubar"/>: which of its menus is open and which trigger the Tab key reaches. The app creates one and passes it as <c>Bar</c> to the
/// menubar and every <see cref="MenubarMenu"/>.
/// </summary>
/// <remarks>Not thread-safe; use it on the UI thread like the components that share it.</remarks>
public sealed class MenubarModel
{
    private readonly List<MenubarMenu> _menus = [];
    private int _tabStop;

    /// <summary>The index of the open menu in display order, or -1 when none is open.</summary>
    public int OpenIndex
    {
        get
        {
            for (int i = 0; i < _menus.Count; i++)
            {
                if (_menus[i].Model.Open)
                {
                    return i;
                }
            }

            return -1;
        }
    }

    internal int TabStop
    {
        get => _tabStop;
        set
        {
            if (_tabStop != value)
            {
                _tabStop = value;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>Raised when any menu of the bar opens or closes or the tab stop moves, so the triggers re-read what the bar looks like.</summary>
    internal event Action? Changed;

    internal void Notify() => Changed?.Invoke();

    internal bool AnyOpen => OpenIndex >= 0;

    internal int Count => _menus.Count;

    internal int IndexOf(MenubarMenu menu) => _menus.IndexOf(menu);

    internal void Register(MenubarMenu menu) => _menus.Add(menu);

    internal void Unregister(MenubarMenu menu) => _menus.Remove(menu);

    /// <summary>Closes every menu except <paramref name="keep"/>.</summary>
    internal void CloseOthers(MenubarMenu keep)
    {
        foreach (MenubarMenu m in _menus.ToArray())
        {
            if (!ReferenceEquals(m, keep) && m.Model.Open)
            {
                m.Model.Open = false;
            }
        }
    }

    /// <summary>Moves focus to the trigger <paramref name="step"/> places from <paramref name="from"/>, wrapping at the ends, skipping disabled menus.</summary>
    internal MenubarMenu? Neighbour(int from, int step)
    {
        int n = _menus.Count;
        for (int i = 1; i <= n; i++)
        {
            MenubarMenu m = _menus[((((from + (step * i)) % n) + n) % n)];
            if (!m.Disabled)
            {
                return m;
            }
        }

        return null;
    }

    internal MenubarMenu? First() => _menus.Find(m => !m.Disabled);

    internal MenubarMenu? Last() => _menus.FindLast(m => !m.Disabled);

    /// <summary>Closes the open menu, if any.</summary>
    public void Close()
    {
        foreach (MenubarMenu m in _menus.ToArray())
        {
            if (m.Model.Open)
            {
                m.Model.Open = false;
            }
        }
    }
}
