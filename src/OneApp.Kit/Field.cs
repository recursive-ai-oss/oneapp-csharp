using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// One form field: a <see cref="FieldLabel"/>, a control and a <see cref="FieldDescription"/> or <see cref="FieldError"/>, laid out vertically or
/// side by side. Group fields in a <see cref="FieldGroup"/> and related ones in a <see cref="FieldSet"/>.
/// </summary>
/// <remarks>The element is <c>role="group"</c>. Pair the label with its control through <see cref="FieldLabel.For"/> and the control's <c>Id</c>. All members are for the UI thread.</remarks>
public partial class Field
{
    /// <summary>How the label and control are laid out. Default <see cref="FieldOrientation.Vertical"/>.</summary>
    [Param]
    public partial FieldOrientation Orientation { get; set; }

    /// <summary>Whether the value is wrong: the label and any <see cref="FieldError"/> turn destructive. Put <c>Invalid</c> on the control itself too.</summary>
    [Param]
    public partial bool Invalid { get; set; }

    /// <summary>Whether the field is dimmed (its label too). The control needs its own <c>Disabled</c>.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    private string OrientationName => Orientation switch { FieldOrientation.Horizontal => "horizontal", FieldOrientation.Responsive => "responsive", _ => "vertical" };
}
