using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A menu of actions that opens where the pointer is when the person right-clicks an area, or at the focused element when they press the Menu key or
/// Shift+F10. The <c>trigger</c> slot holds the area; the default slot holds the items (<see cref="DropdownMenuItem"/>, <see cref="DropdownMenuCheckboxItem"/>,
/// <see cref="DropdownMenuRadioItem"/>, <see cref="DropdownMenuLabel"/>, <see cref="DropdownMenuSeparator"/>, <see cref="DropdownMenuShortcut"/>), which look and
/// behave as they do in a <see cref="DropdownMenu"/>.
/// </summary>
/// <remarks>
/// Follows the WAI-ARIA menu pattern: the menu is <c>role="menu"</c>; Up and Down Arrow move between items and wrap, Home and End go to the first and last, a letter
/// jumps to the next item whose <see cref="DropdownMenuItem.TextValue"/> starts with it, Enter or Space runs the item, Escape or Tab closes, and focus returns to
/// the element that had it. A right-click opens the menu with focus on the menu itself; the Menu key opens it on the first item. A click outside closes it. The area is
/// not focusable by itself: put focusable content (or <c>tabindex="0"</c>) in it so the keyboard can reach it. To show the operating system's own context menu where the
/// window offers one, set <see cref="Native"/>. There are no submenus. All members are for the UI thread.
/// </remarks>
public partial class ContextMenu
{
    private int _opener;
    private Action? _changed;
    private MenuModel? _subscribed;

    /// <summary>The shared open state and current item. Required.</summary>
    [Param(Required = true)]
    public partial MenuModel Model { get; set; }

    /// <summary>The menu's element id; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The menu's accessible name; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>The menu's width as a CSS length; null sizes it to its widest item, at least <c>8rem</c>.</summary>
    [Param]
    public partial string? Width { get; set; }

    /// <summary>
    /// Called with the pointer's position in CSS pixels (or the focused element's top-left corner) before the menu opens; return true after showing the operating
    /// system's context menu (for example through <c>Window.ShowContextMenuAsync</c>) to skip the kit's menu. Null always shows the kit's menu.
    /// </summary>
    [Param]
    public partial Func<double, double, bool>? Native { get; set; }

    /// <summary>Counts model changes, so the component re-reads <see cref="MenuModel.Open"/>.</summary>
    [State]
    private partial int Revision { get; set; }

    private string PointX => Px(Revision >= 0 ? Model.PointX : 0);

    private string PointY => Px(Revision >= 0 ? Model.PointY : 0);

    private static string Px(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "px";

    private ElementRef Menu { get; } = new();

    private ElementRef Point { get; } = new();

    private ElementRef Area { get; } = new();

    private bool Open => Model.Open;

    /// <summary>Creates a context menu with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public ContextMenu()
    {
        Model = new MenuModel();
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _changed = () => Revision++;
        _subscribed.Changed += _changed;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _changed;
        }
    }

    private void AreaFocused(FocusEvent e)
    {
        if (!Open)
        {
            _opener = e.Target;
        }
    }

    private void Requested(MouseEvent e)
    {
        e.PreventDefault();
        e.StopPropagation();
        OpenAt(e.ClientX, e.ClientY, MenuFocus.Menu);
    }

    private void AreaKeys(KeyboardEvent e)
    {
        bool menuKey = e.Key == "ContextMenu" || (e.Key == "F10" && (e.Modifiers & EventModifiers.Shift) != 0);
        if (!menuKey || Open)
        {
            return;
        }

        e.PreventDefault();
        double x = 0;
        double y = 0;
        if (Context.HasQueries)
        {
            int active = Context.GetActiveElement();
            DomRect? at = active != 0 ? Context.GetBoundingClientRect(active) : null;
            at ??= Area.IsBound ? Area.GetBoundingClientRect() : null;
            if (at is { } r)
            {
                x = r.X;
                y = r.Y + r.Height;
            }
        }

        OpenAt(x, y, MenuFocus.First);
    }

    private void OpenAt(double x, double y, MenuFocus focus)
    {
        if (Native?.Invoke(x, y) == true)
        {
            return;
        }

        Model.OpenAt(x, y, focus);
    }

    private void Dismiss() => Model.Open = false;

    private void CatcherRequested(MouseEvent e)
    {
        // A right-click elsewhere closes the menu and, as in a browser, the click is not passed on to open another one.
        e.PreventDefault();
        Model.Open = false;
    }

    private void Keys(KeyboardEvent e)
    {
        e.StopPropagation();
        if (e.Key is "Escape" or "Tab")
        {
            e.PreventDefault();
            Model.Open = false;
        }
        else if (Model.Navigate(e.Key))
        {
            e.PreventDefault();
        }
        else if ((e.Modifiers & (EventModifiers.Control | EventModifiers.Alt | EventModifiers.Meta)) == 0 && Model.Typeahead(e.Key))
        {
            e.PreventDefault();
        }
    }

    private void FocusIn()
    {
        if (Model.PendingFocus != MenuFocus.Menu)
        {
            Model.FocusFirstOrLast();
        }
        else if (Menu.IsBound)
        {
            Menu.Focus();
        }
    }

    private void FocusOut()
    {
        if (_opener != 0)
        {
            Context.Focus(_opener);
        }
    }
}
