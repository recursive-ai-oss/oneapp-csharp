using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A small spinner, eight spokes that fade in turn, that shows something is loading, 16 px by default and in the current text colour.</summary>
/// <remarks>
/// It is <c>role="status"</c> named by <see cref="Label"/>. Resize it with <c>style</c> or <c>class</c> on the tag (<c>width</c> and <c>height</c>), and
/// put one inside a <see cref="Button"/> to show a busy action. The fade is a CSS animation, so the page repaints about every frame while a
/// spinner is on screen. All members are for the UI thread.
/// </remarks>
public partial class Spinner
{
    /// <summary>What assistive technology announces. Default "Loading".</summary>
    [Param]
    public partial string Label { get; set; }

    /// <summary>Creates a spinner labelled "Loading".</summary>
    public Spinner() => Label = "Loading";
}
