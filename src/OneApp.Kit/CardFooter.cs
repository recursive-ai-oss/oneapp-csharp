using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The bottom of a <see cref="Card"/>: a tinted strip with a top border, usually holding buttons. Runs to the card's edges.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class CardFooter
{
    /// <summary>Whether the children stack top to bottom, each as wide as the strip, instead of sitting in a row.</summary>
    [Param]
    public partial bool Vertical { get; set; }
}
