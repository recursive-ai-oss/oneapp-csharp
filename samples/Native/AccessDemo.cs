using OneUI.Components;

namespace OneApp.Kit.Gallery;

/// <summary>A page that gives a screen reader something of everything: tabs, a menu, a table, a link in a paragraph, a labelled field, an image and a toast.</summary>
public partial class AccessDemo
{
    /// <summary>A small logo as an SVG data URI, so the image has pixels to draw without a file.</summary>
    public const string Logo = "data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' width='48' height='24'><rect width='48' height='24' rx='4' fill='%23c4b5fd'/><circle cx='12' cy='12' r='6' fill='%23ede9fe'/><rect x='23' y='8' width='18' height='8' rx='2' fill='%23ede9fe'/></svg>";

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
