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

    // The least distance kept from the window's edge; the same 5 px ui.shadcn.com's current components keep.
    private const double CollisionPadding = 5;

    private ElementRef Layer { get; } = new();

    [State]
    private partial bool Placed { get; set; }

    [State]
    private partial OverlaySide PlacedSide { get; set; }

    [State]
    private partial string? AvailableHeight { get; set; }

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
        var anchorRect = new OverlayRect(anchor.X, anchor.Y, anchor.Width, anchor.Height);
        PlacedOverlay at = Placement.Resolve(
            anchorRect,
            layer.Width,
            layer.Height,
            new OverlayRect(0, 0, view.Width, view.Height),
            Side,
            Align,
            Offset,
            CollisionPadding);
        OnPlaced?.Invoke(at.Side);

        // A layer taller than the room on its side is capped (a menu reads --kit-available-height) and placed with the height it will have.
        double room = at.Side switch
        {
            OverlaySide.Bottom => view.Height - anchor.Bottom - Offset - CollisionPadding,
            OverlaySide.Top => anchor.Y - Offset - CollisionPadding,
            _ => view.Height - (2 * CollisionPadding),
        };
        if (layer.Height > room && room > 0)
        {
            AvailableHeight = Px(room);
            double y = at.Side switch
            {
                OverlaySide.Bottom => anchor.Bottom + Offset,
                OverlaySide.Top => anchor.Y - Offset - room,
                _ => 0,
            };
            at = new PlacedOverlay(at.Side, at.X, y);
        }

        if (AvailableHeight is null && at.Side == Side && Math.Abs(at.X - layer.X) < 0.5 && Math.Abs(at.Y - layer.Y) < 0.5)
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
