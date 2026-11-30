using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The look of a <see cref="TabsList"/>.</summary>
public enum TabsVariant
{
    /// <summary>A muted pill that holds the triggers; the selected trigger is a raised chip.</summary>
    Default,

    /// <summary>No background; the selected trigger has an underline.</summary>
    Line,
}

/// <summary>
/// The row of <see cref="TabsTrigger"/>s. It handles the arrow keys, Home and End as the WAI-ARIA tabs pattern describes: the selection
/// follows the key (automatic activation) and wraps around.
/// </summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class TabsList
{
    /// <summary>The shared selection. Required.</summary>
    [Param(Required = true)]
    public partial TabsModel Model { get; set; }

    /// <summary>The look of the list.</summary>
    [Param]
    public partial TabsVariant Variant { get; set; }

    /// <summary>Creates the list with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public TabsList() => Model = new TabsModel("");

    private void Key(KeyboardEvent e)
    {
        if (Model.Navigate(e.Key))
        {
            e.PreventDefault();
        }
    }
}
