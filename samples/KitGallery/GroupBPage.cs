using OneUI.Components;

namespace OneApp.Kit.Gallery;

/// <summary>One group-B demo on its own page, light or dark, for capturing.</summary>
public partial class GroupBPage
{
    /// <summary>Whether the page uses the dark theme.</summary>
    [Param]
    public partial bool Dark { get; set; }

    /// <summary>The demo to show, already open; see <see cref="GroupBGallery.Show"/>.</summary>
    [Param]
    public partial string? Show { get; set; }
}
