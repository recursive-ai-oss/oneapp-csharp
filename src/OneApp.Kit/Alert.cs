using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The look of an <see cref="Alert"/>.</summary>
public enum AlertVariant
{
    /// <summary>A card-coloured box with the foreground text.</summary>
    Default,

    /// <summary>The title and icon in the destructive colour, for errors.</summary>
    Destructive,
}

/// <summary>
/// A callout that tells the person something: an optional icon, an <see cref="AlertTitle"/> and an <see cref="AlertDescription"/>.
/// </summary>
/// <remarks>
/// It is <c>role="alert"</c>. Put an icon (an <c>&lt;svg&gt;</c> sized 16 px, drawn with <c>currentColor</c>) in the <c>icon</c> slot and set
/// <see cref="HasIcon"/>; without it the title and description use the full width. Attributes the page writes on the tag that are not parameters go to
/// the alert's element. All members are for the UI thread.
/// </remarks>
public partial class Alert
{
    /// <summary>The look of the alert.</summary>
    [Param]
    public partial AlertVariant Variant { get; set; }

    /// <summary>Whether the <c>icon</c> slot has content; it makes room for the icon in the first column.</summary>
    [Param]
    public partial bool HasIcon { get; set; }
}
