using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A "more pages" mark in a <see cref="Pagination"/>: three dots in a 32 px square, with "More pages" for assistive technology.</summary>
/// <remarks>Wrap it in a <see cref="PaginationItem"/>. All members are for the UI thread.</remarks>
public partial class PaginationEllipsis
{
    /// <summary>The text assistive technology reads. Default "More pages".</summary>
    [Param]
    public partial string Label { get; set; }

    /// <summary>Creates an ellipsis labelled "More pages".</summary>
    public PaginationEllipsis() => Label = "More pages";
}
