using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// Joins buttons (and inputs, selects and <see cref="ButtonGroupText"/>) into one control: the inner corners square off and the borders overlap.
/// Nested groups sit apart with a gap.
/// </summary>
/// <remarks>The element is <c>role="group"</c>; give it <c>aria-label</c> through the tag when its meaning is not clear from the buttons. All members are for the UI thread.</remarks>
public partial class ButtonGroup
{
    /// <summary>Whether the buttons sit side by side or one above another.</summary>
    [Param]
    public partial Orientation Orientation { get; set; }
}
