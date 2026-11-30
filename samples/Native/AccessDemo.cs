using OneUI.Components;

namespace OneApp.Kit.Gallery;

/// <summary>A page that gives a screen reader something of everything: tabs, a menu, a table, a link in a paragraph, a labelled field, an image and a toast.</summary>
public partial class AccessDemo
{
    /// <summary>The tab strip's selection.</summary>
    public TabsModel Tab { get; } = new("overview");

    /// <summary>The menu's open state and items.</summary>
    public MenuModel Account { get; } = new();

    /// <summary>The toaster's messages.</summary>
    public ToastModel Messages { get; } = new();

    [State]
    private partial int Revision { get; set; }

    [State]
    private partial string Last { get; set; }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        Last = "nothing yet";
        Account.Changed += () => Revision++;
        Tab.Changed += () => Revision++;
    }

    private void ShowToast() => Messages.Show("Event created", "Sunday, December 3 at 9:00 AM");
}
