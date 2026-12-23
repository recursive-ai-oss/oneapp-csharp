using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A box that has grown by its animation, and one that a condition inserts later.</summary>
public partial class AnimationStage
{
    [State]
    public partial bool Marked { get; set; }

    [State]
    public partial bool Inserted { get; set; }
}
