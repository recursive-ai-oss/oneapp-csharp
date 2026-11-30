using OneUI.Components;

namespace OneApp.Kit.Gallery;

/// <summary>One data demo on the themed page, for comparing it with a reference capture.</summary>
public partial class DataPage
{
    /// <summary>Whether the dark tokens apply.</summary>
    [Param]
    public partial bool Dark { get; set; }

    /// <summary>The demo to show; see <see cref="DataGallery.Show"/>.</summary>
    [Param]
    public partial string? Show { get; set; }
}
