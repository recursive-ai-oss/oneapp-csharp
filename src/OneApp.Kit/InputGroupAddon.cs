using OneUI.Components;

namespace OneApp.Kit;

/// <summary>An icon, text or button around the control of an <see cref="InputGroup"/>. Clicking the empty part of it focuses the control.</summary>
/// <remarks>Put it before or after the control in the markup, in any order; <see cref="Align"/> decides where it is drawn. All members are for the UI thread.</remarks>
public partial class InputGroupAddon
{
    /// <summary>Where the addon sits. Default <see cref="InputGroupAlign.InlineStart"/>.</summary>
    [Param]
    public partial InputGroupAlign Align { get; set; }

    private string AlignName => Align switch
    {
        InputGroupAlign.InlineEnd => "inline-end",
        InputGroupAlign.BlockStart => "block-start",
        InputGroupAlign.BlockEnd => "block-end",
        _ => "inline-start",
    };
}
