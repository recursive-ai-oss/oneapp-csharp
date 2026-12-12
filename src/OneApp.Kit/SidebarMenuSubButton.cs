using OneUI.Components;

namespace OneApp.Kit;

/// <summary>One clickable entry of a <see cref="SidebarMenuSub"/>: a smaller, plainer <see cref="SidebarMenuButton"/>.</summary>
/// <remarks>Pass <c>on:click</c> through the tag to navigate. <see cref="Active"/> sets <c>aria-current="page"</c>. All members are for the UI thread.</remarks>
public partial class SidebarMenuSubButton
{
    /// <summary>Whether this entry is the current page.</summary>
    [Param]
    public partial bool Active { get; set; }

    /// <summary>Whether the text is 14 px instead of the default 12 px.</summary>
    [Param]
    public partial bool Medium { get; set; }
}
