using OneUI.Components;

namespace OneApp.Kit;

/// <summary>An error message under a control. It is <c>role="alert"</c>, so a screen reader announces it when it appears; show it only while there is an error.</summary>
/// <remarks>Point the control's <c>AriaDescribedBy</c> at <see cref="Id"/>. All members are for the UI thread.</remarks>
public partial class FieldError
{
    /// <summary>The element id, for the control's <c>aria-describedby</c>; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }
}
