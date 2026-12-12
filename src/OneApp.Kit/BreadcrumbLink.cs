using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A link to an earlier step of a <see cref="Breadcrumb"/>, in the muted colour that turns to the foreground colour under the pointer.</summary>
/// <remarks>Give it <see cref="Href"/> for a link that navigates; use <c>on:click</c> on the tag to handle the click in the app (an <c>a</c> without <c>href</c> is not in the Tab order). All members are for the UI thread.</remarks>
public partial class BreadcrumbLink
{
    /// <summary>Where the link goes; null for a link the app handles itself.</summary>
    [Param]
    public partial string? Href { get; set; }
}
