using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// An inline note in a conversation: a status ("Thinking…"), a system message, a bordered row, or a labelled separator ("Today"). Put a <see cref="MarkerIcon"/> and a
/// <see cref="MarkerContent"/> in it. A marker is presentational; for one that streams or reports progress add <c>role="status"</c> so the update is announced.
/// </summary>
/// <remarks>Do not add <c>role="separator"</c> to a labelled separator: its text is read as ordinary content. All members are for the UI thread.</remarks>
public partial class Marker
{
    /// <summary>The look of the marker. Default <see cref="MarkerVariant.Default"/>.</summary>
    [Param]
    public partial MarkerVariant Variant { get; set; }

    private string VariantName => Variant switch { MarkerVariant.Border => "border", MarkerVariant.Separator => "separator", _ => "default" };
}
