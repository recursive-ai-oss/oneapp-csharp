using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A layer positioned against the element it is declared inside (that element must be <c>position: relative</c>): on one of its four sides,
/// lined up to its start, centre or end, with a gap. The popover, menu, select and tooltip put their panels in it.
/// </summary>
/// <remarks>
/// Placement is by CSS, so the layer stays where its side says even when that leaves the window; <see cref="Placement"/> computes the
/// flipped and shifted side and offset for a host that can measure. All members are for the UI thread.
/// </remarks>
internal partial class Anchored
{
    /// <summary>The side of the anchor the layer sits on.</summary>
    [Param]
    public partial OverlaySide Side { get; set; }

    /// <summary>How the layer lines up along that side.</summary>
    [Param]
    public partial OverlayAlign Align { get; set; }

    /// <summary>The gap between the anchor and the layer, in CSS pixels.</summary>
    [Param]
    public partial int Offset { get; set; }

    private string? Gap(OverlaySide side) => Side == side ? Offset.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px" : null;
}
