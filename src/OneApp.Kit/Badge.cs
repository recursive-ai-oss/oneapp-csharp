using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A small pill of text: a status, a count or a tag.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class Badge
{
    /// <summary>The look of the badge.</summary>
    [Param]
    public partial BadgeVariant Variant { get; set; }
}
