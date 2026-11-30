using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A layer positioned against the element it is declared inside (that element must be <c>position: relative</c>): on one of its four sides,
/// lined up to its start, centre or end, with a gap. The popover, menu and tooltip put their panels in it.
/// </summary>
/// <remarks>
/// CSS puts the layer where its side says. When the host can measure (<see cref="UiContext.HasQueries"/>) and <see cref="Anchor"/> is bound,
/// the layer is measured once it is on screen and <see cref="Placement.Resolve"/> moves it if it would leave the window: flipped to the
/// opposite side when that has more room, then shifted along the edge. It is placed when it opens and not again if the window is resized
/// while it is open. All members are for the UI thread.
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

    /// <summary>The element the layer is positioned against (the <c>position: relative</c> element it is declared in), bound with <c>ref</c>; unbound or null leaves placement to CSS.</summary>
    [Param]
    public partial ElementRef? Anchor { get; set; }

    /// <summary>Called after the layer was measured, with the side it ended up on (the requested one unless it flipped).</summary>
    [Param]
    public partial Action<OverlaySide>? OnPlaced { get; set; }

    private ElementRef Layer { get; } = new();

    [State]
    private partial bool Placed { get; set; }

    [State]
    private partial OverlaySide PlacedSide { get; set; }

    [State]
    private partial string? PlacedLeft { get; set; }

    [State]
    private partial string? PlacedTop { get; set; }

    private string SideName => (Placed ? PlacedSide : Side).ToString().ToLowerInvariant();

    private string? Gap(OverlaySide side) => !Placed && Side == side ? Offset.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px" : null;

    /// <inheritdoc />
    protected override void OnMounted()
    {
        if (Anchor is not { IsBound: true } || !Context.HasQueries || !Layer.IsBound)
        {
            return;
        }

        if (Anchor.GetBoundingClientRect() is not { } anchor || Layer.GetBoundingClientRect() is not { } layer)
        {
            return;
        }

        DomSize view = Context.GetViewportSize();
        PlacedOverlay at = Placement.Resolve(
            new OverlayRect(anchor.X, anchor.Y, anchor.Width, anchor.Height),
            layer.Width,
            layer.Height,
            new OverlayRect(0, 0, view.Width, view.Height),
            Side,
            Align,
            Offset);
        OnPlaced?.Invoke(at.Side);
        if (at.Side == Side && Math.Abs(at.X - layer.X) < 0.5 && Math.Abs(at.Y - layer.Y) < 0.5)
        {
            return;
        }

        // The layer is absolutely positioned inside the anchor, so offsets are measured from the anchor's corner.
        PlacedSide = at.Side;
        PlacedLeft = Px(at.X - anchor.X);
        PlacedTop = Px(at.Y - anchor.Y);
        Placed = true;
    }

    private static string Px(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "px";
}
