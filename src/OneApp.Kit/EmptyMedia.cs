using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The icon, illustration or avatars at the top of an <see cref="EmptyHeader"/>.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class EmptyMedia
{
    /// <summary>How the content is framed: as it is, or as an icon tile.</summary>
    [Param]
    public partial EmptyMediaVariant Variant { get; set; }
}
