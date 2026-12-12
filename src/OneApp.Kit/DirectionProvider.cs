using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// Sets the text direction for everything inside it, with the <c>dir</c> attribute, so inline text, flex rows and the kit's logical spacing follow it. Wrap a page, a window's
/// content or one panel.
/// </summary>
/// <remarks>All members are for the UI thread. The wrapper takes no space of its own (<c>display: contents</c>).</remarks>
public partial class DirectionProvider
{
    /// <summary>The direction to set. Default <see cref="TextDirection.Ltr"/>.</summary>
    [Param]
    public partial TextDirection Direction { get; set; }

    private string DirValue => Direction == TextDirection.Rtl ? "rtl" : "ltr";
}
