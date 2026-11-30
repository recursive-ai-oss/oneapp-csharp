using OneUI.Components;

namespace OneApp.Kit;

/// <summary>An item in a <see cref="DropdownMenu"/> that is one of a set, with a dot at its right when it is the chosen one. Its role is <c>menuitemradio</c> with <c>aria-checked</c>; the app keeps which item is chosen and passes <see cref="Checked"/> to each.</summary>
/// <remarks>Must sit inside a <see cref="DropdownMenu"/> that shares its <see cref="Model"/>. Items are in the menu from the start and in display order. All members are for the UI thread.</remarks>
public partial class DropdownMenuRadioItem : IMenuEntry
{
    private MenuModel? _registered;

    /// <summary>The shared menu state. Required.</summary>
    [Param(Required = true)]
    public partial MenuModel Model { get; set; }

    /// <summary>Whether the item is dimmed, skipped by the keys and cannot be chosen.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>The text the item shows, for jumping to it by typing; null leaves the item out of type-ahead.</summary>
    [Param]
    public partial string? TextValue { get; set; }

    /// <summary>Whether choosing the item closes the menu. Default true.</summary>
    [Param]
    public partial bool CloseOnSelect { get; set; }

    private ElementRef Element { get; } = new();

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _registered = Model;
        _registered.Register(this);
    }

    /// <inheritdoc />
    protected override void OnDisposed() => _registered?.Unregister(this);

    void IMenuEntry.FocusItem() => FocusItem();

    private void FocusItem()
    {
        if (!Disabled && Element.IsBound)
        {
            Element.Focus();
        }
    }

    private void Hovered() => FocusItem();

    private void Focused() => Model.Current = this;

    private void Clicked()
    {
        if (!Disabled)
        {
            Choose();
            if (CloseOnSelect)
            {
                Model.Open = false;
            }
        }
    }

    private void Keys(KeyboardEvent e)
    {
        if (e.Key is "Enter" or " ")
        {
            e.PreventDefault();
            e.StopPropagation();
            Clicked();
        }
    }

    /// <summary>Whether this is the chosen item of its set.</summary>
    [Param]
    public partial bool Checked { get; set; }

    /// <summary>Called when the item is chosen. Not called while <see cref="Disabled"/>.</summary>
    [Param]
    public partial Action? OnSelect { get; set; }

    /// <summary>Creates an item that closes the menu when chosen.</summary>
    public DropdownMenuRadioItem() => CloseOnSelect = true;

    private void Choose() => OnSelect?.Invoke();
}
