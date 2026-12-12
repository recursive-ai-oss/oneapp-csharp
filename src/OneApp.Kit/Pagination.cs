using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// The navigation landmark around page links: a <c>nav</c> named "pagination" that centres its <see cref="PaginationContent"/>. For the usual bar driven
/// by a <see cref="PaginationModel"/> use <see cref="PaginationBar"/>; build from these parts for a custom one.
/// </summary>
/// <remarks>Attributes the page writes on the tag that are not parameters go to the <c>nav</c>. All members are for the UI thread.</remarks>
public partial class Pagination
{
    /// <summary>The accessible name of the landmark. Default "pagination".</summary>
    [Param]
    public partial string AriaLabel { get; set; }

    /// <summary>Creates a landmark named "pagination".</summary>
    public Pagination() => AriaLabel = "pagination";
}
