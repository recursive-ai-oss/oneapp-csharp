namespace OneApp;

/// <summary>One row of a <see cref="Menu"/>: a command with a label and a callback, or a separator line.</summary>
public sealed class MenuItem
{
    /// <summary>Creates a command.</summary>
    /// <param name="label">The text shown.</param>
    /// <param name="click">Runs on the UI thread after the menu has closed, when the user picks the item.</param>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is null.</exception>
    public MenuItem(string label, Action? click = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        Label = label;
        Click = click;
    }

    private MenuItem()
    {
        Label = "";
        IsSeparator = true;
        Enabled = false;
    }

    /// <summary>A thin line between groups of items.</summary>
    /// <returns>A new separator.</returns>
    public static MenuItem Separator() => new();

    /// <summary>The text shown.</summary>
    public string Label { get; }

    /// <summary>Runs on the UI thread, after the menu has closed, when the user picks the item.</summary>
    public Action? Click { get; }

    /// <summary>True for a separator line.</summary>
    public bool IsSeparator { get; }

    /// <summary>A hint drawn at the right edge, such as <c>Ctrl+O</c>. It only displays; binding the key is the app's job.</summary>
    public string? Shortcut { get; init; }

    /// <summary>False greys the item out and makes it unpickable. Default true.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>True draws a mark before the label (a toggle that is on); null (the default) leaves room for none.</summary>
    public bool? Checked { get; init; }
}

/// <summary>A list of items for <see cref="AppHost.ShowMenu"/>: a context menu, or an app menu opened from an in-window menu bar.</summary>
/// <remarks>
/// Where the desktop has no menu bar for the app (<see cref="AppShell.IsMenuBarShown"/> is false), an app's menu bar is part of its page and each
/// title opens a menu below itself with <see cref="AppHost.ShowMenu"/>. The same <see cref="Menu"/> also fills the system menu bar on macOS and
/// Windows and the global menu on a Linux desktop that has one (<see cref="AppShell.SetMenuBar"/>); the item type is the same, only the host differs.
/// </remarks>
public sealed class Menu
{
    /// <summary>Creates a menu.</summary>
    /// <param name="items">The rows, top to bottom.</param>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    public Menu(IEnumerable<MenuItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        Items = [.. items];
    }

    /// <summary>Creates a menu.</summary>
    /// <param name="items">The rows, top to bottom.</param>
    public Menu(params MenuItem[] items)
        : this((IEnumerable<MenuItem>)items)
    {
    }

    /// <summary>The rows, top to bottom.</summary>
    public IReadOnlyList<MenuItem> Items { get; }
}

/// <summary>An open menu.</summary>
public sealed class MenuHandle
{
    private readonly MenuPopup _popup;

    internal MenuHandle(MenuPopup popup) => _popup = popup;

    /// <summary>True until the menu is picked from, dismissed or closed.</summary>
    public bool IsOpen => _popup.IsOpen;

    /// <summary>The popup window showing the menu.</summary>
    public AppWindow Window => _popup.Window;

    /// <summary>Closes the menu without picking anything.</summary>
    public void Close() => _popup.Close();
}
