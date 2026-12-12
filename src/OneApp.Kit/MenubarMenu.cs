using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// One menu of a <see cref="Menubar"/>: a trigger showing <see cref="Label"/> and, when open, a menu of the items in the default slot (<see cref="DropdownMenuItem"/>,
/// <see cref="DropdownMenuCheckboxItem"/>, <see cref="DropdownMenuRadioItem"/>, <see cref="DropdownMenuLabel"/>, <see cref="DropdownMenuSeparator"/>,
/// <see cref="DropdownMenuShortcut"/>), which share this menu's <see cref="Model"/>.
/// </summary>
/// <remarks>Menus must sit in a <see cref="Menubar"/> that shares their <see cref="Bar"/>, in display order. See <see cref="Menubar"/> for the keyboard. There are no submenus. All members are for the UI thread.</remarks>
public partial class MenubarMenu
{
    private Action? _changed;
    private MenuModel? _subscribed;
    private MenubarModel? _registered;
    private Action? _tabChanged;

    /// <summary>The bar this menu belongs to. Required.</summary>
    [Param(Required = true)]
    public partial MenubarModel Bar { get; set; }

    /// <summary>This menu's open state and current item; the items take the same model. Required.</summary>
    [Param(Required = true)]
    public partial MenuModel Model { get; set; }

    /// <summary>The trigger's text.</summary>
    [Param]
    public partial string Label { get; set; }

    /// <summary>Whether the trigger is dimmed and skipped by the keys.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>The menu's element id, for the trigger's <c>aria-controls</c>; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The menu's width as a CSS length; null sizes it to its widest item, at least <c>9rem</c>.</summary>
    [Param]
    public partial string? Width { get; set; }

    [State]
    private partial int Revision { get; set; }

    private ElementRef Trigger { get; } = new();

    private ElementRef Menu { get; } = new();

    private ElementRef AlignBox { get; } = new();

    private bool Open => Model.Open;

    private bool BarOpen => Revision >= 0 && Bar.AnyOpen;

    private int Index => Bar.IndexOf(this);

    private string TabIndexValue => Revision >= 0 && Bar.TabStop == Index ? "0" : "-1";

    /// <summary>Creates a menu with placeholder models; the parent's arguments replace them before the first build.</summary>
    public MenubarMenu()
    {
        Bar = new MenubarModel();
        Model = new MenuModel();
        Label = "";
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _registered = Bar;
        _registered.Register(this);
        Revision++;
        _subscribed = Model;
        _changed = () =>
        {
            if (Model.Open)
            {
                Bar.CloseOthers(this);
                Bar.TabStop = Index;
            }

            Revision++;
            Bar.Notify();
        };
        _subscribed.Changed += _changed;
        _tabChanged = () => Revision++;
        Bar.Changed += _tabChanged;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        _registered?.Unregister(this);
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _changed;
        }

        if (_registered is not null)
        {
            _registered.Changed -= _tabChanged;
        }
    }

    private void TriggerFocused() => Bar.TabStop = Index;

    private void TriggerClicked() => Model.Open = !Model.Open;

    private void Entered()
    {
        // Once one menu is open, the pointer moving over another trigger switches to it.
        if (!Disabled && !Model.Open && Bar.AnyOpen)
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
            case "ArrowDown" or "Enter" or " ":
                e.PreventDefault();
                e.StopPropagation();
                Model.OpenWithFirstItem();
                break;
            case "ArrowUp":
                e.PreventDefault();
                Model.OpenWithLastItem();
                break;
            case "ArrowRight":
                e.PreventDefault();
                FocusTrigger(Bar.Neighbour(Index, 1));
                break;
            case "ArrowLeft":
                e.PreventDefault();
                FocusTrigger(Bar.Neighbour(Index, -1));
                break;
            case "Home":
                e.PreventDefault();
                FocusTrigger(Bar.First());
                break;
            case "End":
                e.PreventDefault();
                FocusTrigger(Bar.Last());
                break;
        }
    }

    private static void FocusTrigger(MenubarMenu? menu) => menu?.FocusOwnTrigger();

    private void FocusOwnTrigger()
    {
        Bar.TabStop = Index;
        if (Trigger.IsBound)
        {
            Trigger.Focus();
        }
    }

    private void Dismiss() => Model.Open = false;

    private void Keys(KeyboardEvent e)
    {
        e.StopPropagation();
        if (e.Key is "Escape" or "Tab")
        {
            e.PreventDefault();
            Model.Open = false;
        }
        else if (e.Key is "ArrowRight" or "ArrowLeft")
        {
            e.PreventDefault();
            MenubarMenu? next = Bar.Neighbour(Index, e.Key == "ArrowRight" ? 1 : -1);
            if (next is not null && !ReferenceEquals(next, this))
            {
                next.Model.OpenWithFirstItem();
            }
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
        // Returns focus to the trigger unless another menu of the bar took over and is taking focus itself.
        if (!Bar.AnyOpen && Trigger.IsBound)
        {
            Trigger.Focus();
        }
    }
}
