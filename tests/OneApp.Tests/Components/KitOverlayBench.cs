using OneApp.Kit;
using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A select, a dropdown menu, a combobox, a tooltip and a popover side by side, each writing what was chosen into a line of text. Put inside a dialog, alert dialog or sheet.</summary>
public partial class KitOverlayBench
{
    [Param]
    public partial string Prefix { get; set; }

    [State]
    private partial string Picked { get; set; }

    [State]
    private partial string? Framework { get; set; }

    [State]
    private partial bool ComboOpen { get; set; }

    [State]
    private partial bool PopoverOpen { get; set; }

    [State]
    private partial int ModelRevision { get; set; }

    public SelectModel Fruit { get; } = new("");

    public MenuModel Account { get; } = new();

    public IReadOnlyList<ComboboxOption> Frameworks { get; } = [new("next", "Next.js"), new("astro", "Astro"), new("remix", "Remix")];

    public KitOverlayBench()
    {
        Prefix = "";
        Picked = "";
        Account.Changed += () => ModelRevision++;
        Fruit.Changed += () => ModelRevision++;
    }

    private string FruitText => Fruit.Value ?? "";
}
