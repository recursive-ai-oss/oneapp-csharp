using OneApp.Kit;
using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A card with the kit's form controls, for the PDF export tests.</summary>
public partial class KitReport
{
    [State]
    public partial bool Dark { get; set; }

    [State]
    public partial string Name { get; set; }

    [State]
    public partial string Notes { get; set; }

    public SelectModel Fruit { get; } = new("pear");

    public KitReport()
    {
        Name = "";
        Notes = "";
    }
}
