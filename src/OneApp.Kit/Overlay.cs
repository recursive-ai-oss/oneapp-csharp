namespace OneApp.Kit;

/// <summary>Where an overlay sits relative to the element it belongs to.</summary>
public enum OverlaySide
{
    /// <summary>Below the anchor.</summary>
    Bottom,

    /// <summary>Above the anchor.</summary>
    Top,

    /// <summary>To the right of the anchor.</summary>
    Right,

    /// <summary>To the left of the anchor.</summary>
    Left,
}

/// <summary>How an overlay lines up with the anchor along the edge it sits against.</summary>
public enum OverlayAlign
{
    /// <summary>Its start edge (left, or top for a side placement) matches the anchor's.</summary>
    Start,

    /// <summary>Centred on the anchor.</summary>
    Center,

    /// <summary>Its end edge matches the anchor's.</summary>
    End,
}

/// <summary>The look of a toast message.</summary>
public enum ToastVariant
{
    /// <summary>Neutral.</summary>
    Default,

    /// <summary>Something worked.</summary>
    Success,

    /// <summary>Information.</summary>
    Info,

    /// <summary>Something needs attention.</summary>
    Warning,

    /// <summary>Something failed.</summary>
    Error,
}

/// <summary>Helpers shared by the overlay components.</summary>
internal static class OverlayIds
{
    private static int _next;

    /// <summary>A document-unique element id for an overlay part, such as <c>kit-menu-3</c>.</summary>
    public static string Next(string prefix) => prefix + "-" + Interlocked.Increment(ref _next).ToString(System.Globalization.CultureInfo.InvariantCulture);
}
