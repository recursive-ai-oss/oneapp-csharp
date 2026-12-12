using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A thin strip along the edge of a <see cref="Sidebar"/> that toggles it when clicked. It is a pointer convenience only and is out of the Tab order; <see cref="SidebarTrigger"/> is the accessible control.</summary>
/// <remarks>Place it inside the <see cref="Sidebar"/>. All members are for the UI thread.</remarks>
public partial class SidebarRail
{
    /// <summary>The shared state. Required.</summary>
    [Param(Required = true)]
    public partial SidebarModel Model { get; set; }

    /// <summary>Creates a rail with a placeholder model.</summary>
    public SidebarRail() => Model = new SidebarModel();

    private void Clicked() => Model.Toggle();
}
