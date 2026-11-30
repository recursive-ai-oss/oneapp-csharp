using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A round picture of a person or thing, with initials shown behind it until the picture loads and in its place if it never does.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class Avatar
{
    /// <summary>The picture's address, or null for none (the fallback shows).</summary>
    [Param]
    public partial string? Src { get; set; }

    /// <summary>The picture's alternative text, for a screen reader.</summary>
    [Param]
    public partial string Alt { get; set; }

    /// <summary>The text shown when there is no picture or it fails to load, usually one or two initials.</summary>
    [Param]
    public partial string Fallback { get; set; }

    /// <summary>The diameter: 32 px by default, 24 px small, 40 px large.</summary>
    [Param]
    public partial ControlSize Size { get; set; }

    /// <summary>Whether the picture failed to load.</summary>
    [State]
    private partial bool Failed { get; set; }

    /// <summary>Creates an avatar with no picture and no initials.</summary>
    public Avatar()
    {
        Alt = "";
        Fallback = "";
    }

    private bool ShowImage => !string.IsNullOrEmpty(Src) && !Failed;

    private void ImageFailed() => Failed = true;
}
