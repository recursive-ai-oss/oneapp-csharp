using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// The shared state of one <see cref="Command"/> palette: the search text, which item is selected and how items are matched. The app creates one and passes it as
/// <c>Model</c> to the command and every part, and may read or set the search and the selection from code.
/// </summary>
/// <remarks>Not thread-safe; use it on the UI thread like the components that share it.</remarks>
public sealed class CommandModel
{
    private readonly List<CommandItem> _items = [];
    private string _search = "";
    private CommandItem? _selected;
    private bool _scrollPending;

    /// <summary>Creates a model with the default matching: an item matches when the search text, ignoring case, is contained in its value or keywords, or is a subsequence of them.</summary>
    public CommandModel()
    {
        ListId = OverlayIds.Next("kit-command-list");
    }

    /// <summary>The text typed in the <see cref="CommandInput"/>. Setting it filters the items and raises <see cref="Changed"/>.</summary>
    public string Search
    {
        get => _search;
        set
        {
            value ??= "";
            if (_search != value)
            {
                _search = value;
                Changed?.Invoke();
                SearchChanged?.Invoke(value);
            }
        }
    }

    /// <summary>The <see cref="CommandItem.Value"/> of the selected item, or null when nothing is visible. Setting it selects the first matching item.</summary>
    public string? Value
    {
        get => Selected?.Value;
        set
        {
            CommandItem? item = value is null ? null : _items.Find(i => i.Value == value && !i.Disabled);
            Select(item, scroll: false);
        }
    }

    /// <summary>Whether Up Arrow on the first item goes to the last and Down Arrow on the last to the first. Default false.</summary>
    public bool Loop { get; set; }

    /// <summary>Replaces the matching: given an item's value, its keywords and the search text, return whether the item shows. Null restores the default.</summary>
    public Func<string, string?, string, bool>? Filter { get; set; }

    /// <summary>Raised after the search or the selection changes, for the components that show them.</summary>
    public event Action? Changed;

    /// <summary>Raised with the new text after <see cref="Search"/> changes, for the app.</summary>
    public event Action<string>? SearchChanged;

    /// <summary>Raised with the item's value after the selection moves to a different item, for the app.</summary>
    public event Action<string?>? ValueChanged;

    internal string ListId { get; }

    internal bool ScrollPending => _scrollPending;

    internal void Register(CommandItem item)
    {
        _items.Add(item);
        Changed?.Invoke();
    }

    internal void Unregister(CommandItem item)
    {
        _items.Remove(item);
        if (ReferenceEquals(_selected, item))
        {
            _selected = null;
        }

        Changed?.Invoke();
    }

    internal bool IsVisible(CommandItem item)
    {
        if (_search.Length == 0)
        {
            return true;
        }

        return Filter is { } f ? f(item.Value, item.Keywords, _search) : Matches(item.Value, item.Keywords, _search);
    }

    private static bool Matches(string value, string? keywords, string search)
    {
        return Has(value, search) || (keywords is not null && Has(keywords, search));

        static bool Has(string text, string find)
        {
            if (text.Contains(find, StringComparison.CurrentCultureIgnoreCase))
            {
                return true;
            }

            // A subsequence also matches ("cal" finds "Calculator", "cdr" finds "Code review"), the way a command palette is typed.
            int at = 0;
            foreach (char c in text)
            {
                if (at < find.Length && char.ToUpperInvariant(c) == char.ToUpperInvariant(find[at]))
                {
                    at++;
                }
            }

            return at == find.Length;
        }
    }

    internal bool GroupVisible(string? group) => _items.Exists(i => IsVisible(i) && i.Group == group);

    internal bool HasVisible => _items.Exists(IsVisible);

    internal bool Searching => _search.Length > 0;

    /// <summary>The selected item, or the first visible enabled item when the selection is unset or filtered out.</summary>
    internal CommandItem? Selected
    {
        get
        {
            if (_selected is not null && _items.Contains(_selected) && IsVisible(_selected) && !_selected.Disabled)
            {
                return _selected;
            }

            return _items.Find(i => IsVisible(i) && !i.Disabled);
        }
    }

    internal bool IsSelected(CommandItem item) => ReferenceEquals(Selected, item);

    internal void Select(CommandItem? item, bool scroll)
    {
        CommandItem? before = Selected;
        _selected = item;
        if (!ReferenceEquals(before, Selected))
        {
            _scrollPending = scroll;
            Changed?.Invoke();
            _scrollPending = false;
            ValueChanged?.Invoke(Selected?.Value);
        }
    }

    internal void Move(int step)
    {
        List<CommandItem> shown = _items.FindAll(i => IsVisible(i) && !i.Disabled);
        if (shown.Count == 0)
        {
            return;
        }

        int at = shown.IndexOf(Selected!);
        int next = at + step;
        if (next < 0 || next >= shown.Count)
        {
            if (!Loop)
            {
                return;
            }

            next = ((next % shown.Count) + shown.Count) % shown.Count;
        }

        Select(shown[next], scroll: true);
    }

    internal void MoveTo(bool first)
    {
        List<CommandItem> shown = _items.FindAll(i => IsVisible(i) && !i.Disabled);
        if (shown.Count > 0)
        {
            Select(first ? shown[0] : shown[^1], scroll: true);
        }
    }

    internal void Activate() => Selected?.Choose();
}
