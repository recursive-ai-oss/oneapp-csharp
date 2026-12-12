using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A transparent button that covers a whole <see cref="Attachment"/> to open a preview or a link, behind its actions so both stay clickable. Give it an <c>aria-label</c> for what it does.</summary>
/// <remarks>Pass <c>on:click</c> on the tag. All members are for the UI thread.</remarks>
public partial class AttachmentTrigger
{
    /// <summary>The accessible name; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }
}
