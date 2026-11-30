using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The visible name of a form control. Clicking it activates the control it names.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class Label
{
    /// <summary>The <c>Id</c> of the control this label names (a <see cref="Input"/>, <see cref="Textarea"/>, <see cref="Checkbox"/> or <see cref="Switch"/>); null to label the control inside it.</summary>
    [Param]
    public partial string? For { get; set; }
}
