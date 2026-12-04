using OneApp.Kit;
using OneUI.Components;

namespace OneApp.Tests;

/// <summary>One of each activatable kit control, for the accessibility tests.</summary>
public partial class KitControls
{
    [State]
    public partial bool Locked { get; set; }

    public TabsModel Tab { get; } = new("one");

    public SelectModel Fruit { get; } = new("");

    public MenuModel Account { get; } = new();

    /// <inheritdoc />
    protected override void OnMounted() => Locked = true;
}
