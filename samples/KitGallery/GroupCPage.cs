using OneUI.Components;

namespace OneApp.Kit.Gallery;

/// <summary>One group-C demo on its own page, light or dark, for capturing.</summary>
public partial class GroupCPage
{
    /// <summary>Whether the page uses the dark theme.</summary>
    [Param]
    public partial bool Dark { get; set; }

    /// <summary>Whether the page reads right to left.</summary>
    [Param]
    public partial bool Rtl { get; set; }

    /// <summary>The demo to show; see <see cref="GroupCGallery.Show"/>.</summary>
    [Param]
    public partial string? Show { get; set; }

    /// <summary>The sidebar demo's state, so an app can keep it between runs.</summary>
    [Param]
    public partial SidebarModel Nav { get; set; }

    /// <summary>Creates the page.</summary>
    public GroupCPage() => Nav = new SidebarModel();
}
