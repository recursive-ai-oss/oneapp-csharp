using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A menu of actions that opens from a trigger. The <c>trigger</c> slot holds the element that opens it (a <see cref="Button"/>); the default slot holds
/// the items (<see cref="DropdownMenuItem"/>, <see cref="DropdownMenuCheckboxItem"/>, <see cref="DropdownMenuRadioItem"/>) with
/// <see cref="DropdownMenuLabel"/>, <see cref="DropdownMenuSeparator"/> and <see cref="DropdownMenuShortcut"/>.
/// </summary>
/// <remarks>
/// Follows the WAI-ARIA menu button pattern. A click on the trigger, or Enter or Space, opens the menu; Down Arrow opens it on the first item and Up Arrow on the
/// last. Inside, Up and Down Arrow move between items and wrap, Home and End go to the first and last, a letter jumps to the next item whose
/// <see cref="DropdownMenuItem.TextValue"/> starts with it, Enter or Space runs the item, Escape closes and Tab closes. Focus moves with the keys (each item is
/// <c>tabindex="-1"</c> and receives focus) and returns to the trigger when the menu closes. A click outside closes it. Give the trigger button
/// <c>AriaHasPopup="menu"</c>, <c>AriaExpanded</c> bound to <see cref="MenuModel.Open"/> and <c>AriaControls</c> set to <see cref="Id"/>. There are no submenus.
/// All members are for the UI thread.
/// </remarks>
public partial class DropdownMenu
{
    private int _opener;
    private Action? _changed;
    private MenuModel? _subscribed;

    /// <summary>The shared open state and current item. Required.</summary>
    [Param(Required = true)]
    public partial MenuModel Model { get; set; }

    /// <summary>The menu's element id, for the trigger's <c>aria-controls</c>; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The menu's accessible name; null for none (the trigger names it by position).</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>The side of the trigger the menu opens on. Default <see cref="OverlaySide.Bottom"/>.</summary>
    [Param]
    public partial OverlaySide Side { get; set; }

    /// <summary>How the menu lines up with the trigger. Default <see cref="OverlayAlign.Start"/>.</summary>
    [Param]
    public partial OverlayAlign Align { get; set; }

    /// <summary>The gap between trigger and menu in CSS pixels. Default 4.</summary>
    [Param]
    public partial int SideOffset { get; set; }

    /// <summary>The menu's width as a CSS length; null sizes it to its widest item, at least <c>8rem</c>.</summary>
    [Param]
    public partial string? Width { get; set; }

    /// <summary>Counts model changes, so the component re-reads <see cref="MenuModel.Open"/>.</summary>
    [State]
    private partial int Revision { get; set; }

    private ElementRef Menu { get; } = new();

    private ElementRef Wrapper { get; } = new();

    private bool Open => Model.Open;

    /// <summary>Creates a menu with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public DropdownMenu()
    {
        Model = new MenuModel();
        SideOffset = 4;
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

    private void TriggerFocused(FocusEvent e)
    {
        // Only the trigger's own elements report here; the content is outside the trigger wrapper.
        _opener = e.Target;
    }

    private void TriggerClicked()
    {
        if (Model.Open)
        {
            Model.Open = false;
        }
        else
        {
            Model.Open = true;
        }
    }

    private void TriggerKeys(KeyboardEvent e)
    {
        if (Model.Open)
        {
            return;
        }

        switch (e.Key)
        {
            case "ArrowDown":
                e.PreventDefault();
                Model.OpenWithFirstItem();
                break;
            case "ArrowUp":
                e.PreventDefault();
                Model.OpenWithLastItem();
                break;
            case "Enter" or " ":
                // The click that follows opens the menu; this makes it open on the first item.
                Model.PendingFocus = MenuFocus.First;
                break;
        }
    }

    private void Dismiss() => Model.Open = false;

    private void Keys(KeyboardEvent e)
    {
        e.StopPropagation();
        if (e.Key == "Escape")
        {
            e.PreventDefault();
            Model.Open = false;
        }
        else if (e.Key == "Tab")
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
