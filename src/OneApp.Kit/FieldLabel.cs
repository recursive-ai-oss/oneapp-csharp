using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The visible name of a field's control. It can wrap a whole <see cref="Field"/> to make a selectable card.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class FieldLabel
{
    /// <summary>The <c>Id</c> of the control this label names; null to label the control inside it.</summary>
    [Param]
    public partial string? For { get; set; }
}
