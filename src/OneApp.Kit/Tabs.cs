using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// The root of a set of tabs: a <see cref="TabsList"/> of <see cref="TabsTrigger"/>s and one <see cref="TabsContent"/> per trigger.
/// The selection lives in the <see cref="TabsModel"/> all the parts share.
/// </summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class Tabs
{
    /// <summary>The shared selection. Required.</summary>
    [Param(Required = true)]
    public partial TabsModel Model { get; set; }

    /// <summary>Creates the root with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public Tabs() => Model = new TabsModel("");
}
