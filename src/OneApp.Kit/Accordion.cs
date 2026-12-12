using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A vertical stack of <see cref="AccordionItem"/>s, each with a header that opens and closes its content. The items share an <see cref="AccordionModel"/>.
/// </summary>
/// <remarks>Attributes the page writes on the tag that are not parameters (<c>class</c>, <c>style</c>, <c>data-*</c>) go to the root element. All members are for the UI thread.</remarks>
public partial class Accordion
{
    /// <summary>The shared open state. Required.</summary>
    [Param(Required = true)]
    public partial AccordionModel Model { get; set; }

    /// <summary>Creates the root with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public Accordion() => Model = new AccordionModel();
}
