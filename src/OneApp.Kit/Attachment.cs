using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A file or image in a chat composer, a message or an upload list: media (an icon or a picture), a name and a line of detail, optional actions, and an upload state. Compose
/// it from <see cref="AttachmentMedia"/>, <see cref="AttachmentContent"/> (with <see cref="AttachmentTitle"/> and <see cref="AttachmentDescription"/>) and
/// <see cref="AttachmentActions"/>; add an <see cref="AttachmentTrigger"/> to make the whole card open something while the actions stay clickable.
/// </summary>
/// <remarks>
/// Keep the failure reason in the description, so the error state is not conveyed by colour alone. Lay several out with <see cref="AttachmentGroup"/>. All members are for the UI thread.
/// </remarks>
public partial class Attachment
{
    /// <summary>The upload state. Default <see cref="AttachmentState.Done"/>.</summary>
    [Param]
    public partial AttachmentState State { get; set; }

    /// <summary>The size. Default <see cref="AttachmentSize.Default"/>.</summary>
    [Param]
    public partial AttachmentSize Size { get; set; }

    /// <summary>Media beside the text, or above it. Default <see cref="AttachmentOrientation.Horizontal"/>.</summary>
    [Param]
    public partial AttachmentOrientation Orientation { get; set; }

    /// <summary>Creates a finished, horizontal attachment of the normal size.</summary>
    public Attachment() => State = AttachmentState.Done;

    private string StateName => State.ToString().ToLowerInvariant();

    private string SizeName => Size.ToString().ToLowerInvariant();

    private string OrientationName => Orientation == AttachmentOrientation.Vertical ? "vertical" : "horizontal";
}
