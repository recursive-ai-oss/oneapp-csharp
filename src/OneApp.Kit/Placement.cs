namespace OneApp.Kit;

/// <summary>A rectangle in CSS pixels, with the origin at the top left of the viewport.</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width; not negative.</param>
/// <param name="Height">The height; not negative.</param>
public readonly record struct OverlayRect(double X, double Y, double Width, double Height)
{
    /// <summary>The right edge.</summary>
    public double Right => X + Width;

    /// <summary>The bottom edge.</summary>
    public double Bottom => Y + Height;
}

/// <summary>Where <see cref="Placement.Resolve"/> put a layer.</summary>
/// <param name="Side">The side actually used, which differs from the one asked for after a flip.</param>
/// <param name="X">The layer's left edge, in the same coordinates as the anchor.</param>
/// <param name="Y">The layer's top edge.</param>
public readonly record struct PlacedOverlay(OverlaySide Side, double X, double Y);

/// <summary>
/// Positions a layer against an anchor the way popovers and menus conventionally do: on the requested side, flipped to the opposite side
/// when it does not fit and the opposite side has more room, then shifted along the edge to stay inside the viewport.
/// </summary>
public static class Placement
{
    /// <summary>Computes the position of a layer.</summary>
    /// <param name="anchor">The anchor's rectangle.</param>
    /// <param name="layerWidth">The layer's width in CSS pixels; not negative.</param>
    /// <param name="layerHeight">The layer's height in CSS pixels; not negative.</param>
    /// <param name="viewport">The area the layer must stay inside.</param>
    /// <param name="side">The side to prefer.</param>
    /// <param name="align">How the layer lines up along that side.</param>
    /// <param name="offset">The gap between anchor and layer.</param>
    /// <param name="padding">The least distance kept from the viewport's edges.</param>
    /// <returns>The side used and the layer's top-left corner. A layer larger than the viewport is pinned to its start edge plus <paramref name="padding"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A size is negative or not finite.</exception>
    public static PlacedOverlay Resolve(OverlayRect anchor, double layerWidth, double layerHeight, OverlayRect viewport, OverlaySide side, OverlayAlign align, double offset = 0, double padding = 0)
    {
        Check(layerWidth, nameof(layerWidth));
        Check(layerHeight, nameof(layerHeight));
        Check(anchor.Width, nameof(anchor));
        Check(anchor.Height, nameof(anchor));
        Check(viewport.Width, nameof(viewport));
        Check(viewport.Height, nameof(viewport));

        double room(OverlaySide s) => s switch
        {
            OverlaySide.Bottom => viewport.Bottom - anchor.Bottom - padding,
            OverlaySide.Top => anchor.Y - viewport.Y - padding,
            OverlaySide.Right => viewport.Right - anchor.Right - padding,
            _ => anchor.X - viewport.X - padding,
        };

        double need(OverlaySide s) => (s is OverlaySide.Bottom or OverlaySide.Top ? layerHeight : layerWidth) + offset;
        OverlaySide opposite = side switch { OverlaySide.Bottom => OverlaySide.Top, OverlaySide.Top => OverlaySide.Bottom, OverlaySide.Left => OverlaySide.Right, _ => OverlaySide.Left };
        OverlaySide used = room(side) < need(side) && room(opposite) > room(side) ? opposite : side;

        double x;
        double y;
        if (used is OverlaySide.Bottom or OverlaySide.Top)
        {
            y = used == OverlaySide.Bottom ? anchor.Bottom + offset : anchor.Y - offset - layerHeight;
            x = align switch { OverlayAlign.Start => anchor.X, OverlayAlign.End => anchor.Right - layerWidth, _ => anchor.X + ((anchor.Width - layerWidth) / 2) };
            x = Clamp(x, viewport.X + padding, viewport.Right - padding - layerWidth);
        }
        else
        {
            x = used == OverlaySide.Right ? anchor.Right + offset : anchor.X - offset - layerWidth;
            y = align switch { OverlayAlign.Start => anchor.Y, OverlayAlign.End => anchor.Bottom - layerHeight, _ => anchor.Y + ((anchor.Height - layerHeight) / 2) };
            y = Clamp(y, viewport.Y + padding, viewport.Bottom - padding - layerHeight);
        }

        return new PlacedOverlay(used, x, y);
    }

    // When the layer is larger than the room, the low bound wins so the start edge stays visible.
    private static double Clamp(double v, double low, double high) => v > high ? Math.Max(low, high) : Math.Max(v, low);

    private static void Check(double v, string name)
    {
        if (v < 0 || !double.IsFinite(v))
        {
            throw new ArgumentOutOfRangeException(name, v, "A size must be finite and not negative.");
        }
    }
}
