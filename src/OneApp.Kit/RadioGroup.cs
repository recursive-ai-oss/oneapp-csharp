using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A set of radio buttons of which one at most is chosen: a <c>role="radiogroup"</c> holding <see cref="RadioGroupItem"/>s that share a
/// <see cref="RadioGroupModel"/>.
/// </summary>
/// <remarks>
/// Only the chosen radio (or the first one while none is chosen) is in the Tab order; the arrow keys move the choice, as the WAI-ARIA radio
/// group pattern asks. Name the group with <see cref="AriaLabel"/> or a visible label. Attributes the page writes on the tag that are not
/// parameters (<c>class</c>, <c>style</c>, <c>data-*</c>, events) go to the group's element. All members are for the UI thread.
/// </remarks>
public partial class RadioGroup
{
    /// <summary>The shared choice. Required.</summary>
    [Param(Required = true)]
    public partial RadioGroupModel Model { get; set; }

    /// <summary>The accessible name of the group; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>The direction the radios are laid out: <see cref="Orientation.Vertical"/> (the default) stacks them, <see cref="Orientation.Horizontal"/> puts them in a row.</summary>
    [Param]
    public partial Orientation Orientation { get; set; }

    /// <summary>Creates the group with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public RadioGroup()
    {
        Model = new RadioGroupModel();
        Orientation = Orientation.Vertical;
    }
}
