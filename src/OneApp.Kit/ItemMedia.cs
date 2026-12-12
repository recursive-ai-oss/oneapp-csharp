using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The icon, image or avatar at the start of an <see cref="Item"/>.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class ItemMedia
{
    /// <summary>How the content is framed.</summary>
    [Param]
    public partial ItemMediaVariant Variant { get; set; }
}
