using OneUI.Components;

namespace OneApp.Kit.Tests;

public partial class GroupAHost
{
    public RadioGroupModel Radio { get; } = new("comfortable");

    public AccordionModel Acc { get; } = new(false, "a");

    public CollapsibleModel Col { get; } = new();

    public PaginationModel Pager { get; } = new(10, 5);

    public ToggleGroupModel Group { get; } = new(true, "i") { Variant = ToggleVariant.Outline };

    [State]
    public partial double Volume { get; set; }

    [State]
    public partial double? Done { get; set; }

    [State]
    public partial int Fired { get; set; }

    [State]
    public partial bool Bold { get; set; }

    public GroupAHost() => Done = 66;
}
