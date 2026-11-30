using OneUI.Components;

namespace OneApp.Kit.Gallery;

/// <summary>Triggers pinned against the edges of the window, to show overlays flipping and shifting to stay on screen.</summary>
public partial class EdgeDemo
{
    /// <summary>Whether the dark tokens apply.</summary>
    [Param]
    public partial bool Dark { get; set; }

    /// <summary>The dropdown's open state and items.</summary>
    public MenuModel Account { get; } = new();

    /// <summary>The select's chosen value.</summary>
    public SelectModel Fruit { get; } = new("");

    [State]
    private partial int Revision { get; set; }

    /// <inheritdoc />
    protected override void OnMounted() => Account.Changed += () => Revision++;
}
