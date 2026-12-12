using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A "more" mark in a <see cref="Breadcrumb"/> that stands for steps left out; three dots, with "More" for assistive technology.</summary>
/// <remarks>Wrap it in a <see cref="BreadcrumbItem"/>. Put it in a button yourself when it should open a menu. All members are for the UI thread.</remarks>
public partial class BreadcrumbEllipsis
{
    /// <summary>The text assistive technology reads. Default "More".</summary>
    [Param]
    public partial string Label { get; set; }

    /// <summary>Creates an ellipsis labelled "More".</summary>
    public BreadcrumbEllipsis() => Label = "More";
}
