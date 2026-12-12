using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// The trail that shows where the person is: a <c>nav</c> named "breadcrumb" holding an ordered list of <see cref="BreadcrumbItem"/>s, with
/// <see cref="BreadcrumbSeparator"/>s between them and the current page last.
/// </summary>
/// <remarks>
/// This one component is shadcn/ui's <c>Breadcrumb</c> and <c>BreadcrumbList</c> together: its content goes straight into the list. The page writes the
/// separators itself, as <c>&lt;BreadcrumbSeparator /&gt;</c> inside the list between items. Attributes the page writes on the tag that are not parameters go to the <c>nav</c>. All members are for the UI thread.
/// </remarks>
public partial class Breadcrumb
{
    /// <summary>The accessible name of the navigation landmark. Default "breadcrumb".</summary>
    [Param]
    public partial string AriaLabel { get; set; }

    /// <summary>Creates a breadcrumb named "breadcrumb".</summary>
    public Breadcrumb() => AriaLabel = "breadcrumb";
}
