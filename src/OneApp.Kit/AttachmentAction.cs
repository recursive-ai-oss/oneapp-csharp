using OneUI.Components;

namespace OneApp.Kit;

/// <summary>An icon-only action on an <see cref="Attachment"/> (remove, download). It is a <see cref="Button"/>: give it an <c>aria-label</c> naming the action and the file.</summary>
/// <remarks>Pass <c>on:click</c> on the tag. All members are for the UI thread.</remarks>
public partial class AttachmentAction
{
    /// <summary>The accessible name; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }
}
