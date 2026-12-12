using OneUI.Components;

namespace OneApp.Kit.Gallery;

/// <summary>
/// Radio groups, sliders, progress bars, alerts, skeletons, spinners, accordions, collapsibles, breadcrumbs, pagination, toggles and toggle groups
/// on a themed page, for comparing them with reference captures. Each demo sits in an element with a <c>data-demo</c> name.
/// </summary>
public partial class ControlsGallery
{
    /// <summary>Whether the dark tokens apply.</summary>
    [Param]
    public partial bool Dark { get; set; }

    [State]
    private partial double Volume { get; set; }

    [State]
    private partial bool Bookmarked { get; set; }

    /// <summary>The chosen density.</summary>
    public RadioGroupModel Density { get; } = new("comfortable");

    /// <summary>A model on its own, for the radio drawn as invalid.</summary>
    public RadioGroupModel Spare { get; } = new();

    /// <summary>A group that cannot be changed.</summary>
    public RadioGroupModel Locked { get; } = new("a") { Disabled = true };

    /// <summary>The open shipping question.</summary>
    public AccordionModel Faq { get; } = new(false, "shipping");

    /// <summary>The order details.</summary>
    public CollapsibleModel Order { get; } = new();

    /// <summary>The page of the pager.</summary>
    public PaginationModel Pager { get; } = new(20, 2);

    /// <summary>The text formatting toggles.</summary>
    public ToggleGroupModel Format { get; } = new(true, "bold") { Variant = ToggleVariant.Outline };

    /// <summary>An alignment group where only one is on, in the default look.</summary>
    public ToggleGroupModel Align { get; } = new(false, "left");

    /// <summary>Creates the gallery with the light theme.</summary>
    public ControlsGallery() => Volume = 75;
}
