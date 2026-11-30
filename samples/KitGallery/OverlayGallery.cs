using OneUI.Components;

namespace OneApp.Kit.Gallery;

/// <summary>The kit's overlays, each with a trigger; when <see cref="Show"/> names one it starts open.</summary>
public partial class OverlayGallery
{
    /// <summary>The demo to show, already open: <c>dialog</c>, <c>alert-dialog</c>, <c>popover</c>, <c>dropdown-menu</c>, <c>dropdown-menu-checkbox</c>, <c>dropdown-menu-radio</c>, <c>tooltip</c>, <c>toast</c> or <c>select</c>. Null shows every demo closed.</summary>
    [Param]
    public partial string? Show { get; set; }

    [State]
    private partial bool DialogOpen { get; set; }

    [State]
    private partial bool AlertOpen { get; set; }

    [State]
    private partial bool PopoverOpen { get; set; }

    [State]
    private partial bool TipOpen { get; set; }

    [State]
    private partial bool Email { get; set; }

    [State]
    private partial bool Sms { get; set; }

    [State]
    private partial bool Push { get; set; }

    [State]
    private partial string Payment { get; set; }

    [State]
    private partial string LastAction { get; set; }

    /// <summary>The open state of the account menu.</summary>
    public MenuModel Account { get; } = new();

    /// <summary>The open state of the notifications menu.</summary>
    public MenuModel Notifications { get; } = new();

    /// <summary>The open state of the payment menu.</summary>
    public MenuModel PaymentMenu { get; } = new();

    /// <summary>The fruit select.</summary>
    public SelectModel Fruit { get; } = new("");

    /// <summary>The messages of the page's toaster.</summary>
    public ToastModel Messages { get; } = new();

    // The triggers show the menus' open state (aria-expanded), which lives in the models: a change in one bumps this so the bindings re-read it.
    [State]
    private partial int ModelRevision { get; set; }

    /// <summary>Creates the gallery.</summary>
    public OverlayGallery()
    {
        Payment = "card";
        LastAction = "";
        Account.Changed += () => ModelRevision++;
        Notifications.Changed += () => ModelRevision++;
        PaymentMenu.Changed += () => ModelRevision++;
    }

    private bool Shows(string demo) => Show is null || Show == demo;

    /// <inheritdoc />
    protected override void OnMounted()
    {
        DialogOpen = Show == "dialog";
        AlertOpen = Show == "alert-dialog";
        PopoverOpen = Show == "popover";
        TipOpen = Show == "tooltip";
        Account.Open = Show == "dropdown-menu";
        Notifications.Open = Show == "dropdown-menu-checkbox";
        PaymentMenu.Open = Show == "dropdown-menu-radio";
        Fruit.Open = Show == "select";
        Email = true;
        Push = true;
        if (Show == "toast")
        {
            Messages.Show("Event created", "Sunday, December 3 at 9:00 AM", actionLabel: "Undo", duration: Timeout.InfiniteTimeSpan);
        }
    }

    private void ShowToast() => Messages.Show("Event created", "Sunday, December 3 at 9:00 AM", actionLabel: "Undo");
}
