using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The caption of a <see cref="FieldSet"/>.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class FieldLegend
{
    /// <summary>Whether the legend reads as a small label (14 px) rather than the set's heading (16 px).</summary>
    [Param]
    public partial bool AsLabel { get; set; }
}
