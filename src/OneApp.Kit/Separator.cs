using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A hairline that divides content, horizontal (the default) or vertical.</summary>
/// <remarks>A horizontal separator is as wide as its container; a vertical one is as tall as its container, so give that container a height or a flex row. All members are for the UI thread.</remarks>
public partial class Separator
{
    /// <summary>The direction of the line.</summary>
    [Param]
    public partial Orientation Orientation { get; set; }

    /// <summary>Whether the line is only decoration. A decorative separator has <c>role="none"</c>; otherwise it is <c>role="separator"</c> with <c>aria-orientation</c>.</summary>
    [Param]
    public partial bool Decorative { get; set; }
}
