using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A grey placeholder entry for a <see cref="SidebarMenu"/> that is still loading.</summary>
/// <remarks>Decorative (<c>aria-hidden</c>). All members are for the UI thread.</remarks>
public partial class SidebarMenuSkeleton
{
    /// <summary>Whether a square icon placeholder shows before the text.</summary>
    [Param]
    public partial bool ShowIcon { get; set; }

    /// <summary>The width of the text placeholder in percent, 50 to 90 looks natural. Default 70.</summary>
    [Param]
    public partial int TextWidth { get; set; }

    /// <summary>Creates a skeleton with a 70% text placeholder.</summary>
    public SidebarMenuSkeleton() => TextWidth = 70;

    private string TextWidthCss => Math.Clamp(TextWidth, 10, 100).ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
}
