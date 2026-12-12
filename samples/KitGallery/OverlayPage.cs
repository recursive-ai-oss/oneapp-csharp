using OneUI.Components;

namespace OneApp.Kit.Gallery;

/// <summary>One overlay demo on the themed page, for comparing it with a reference capture.</summary>
public partial class OverlayPage
{
    /// <summary>Whether the dark tokens apply.</summary>
    [Param]
    public partial bool Dark { get; set; }

    /// <summary>Whether the page reads right to left.</summary>
    [Param]
    public partial bool Rtl { get; set; }

    /// <summary>The demo to open; see <see cref="OverlayGallery.Show"/>.</summary>
    [Param]
    public partial string? Show { get; set; }
}
