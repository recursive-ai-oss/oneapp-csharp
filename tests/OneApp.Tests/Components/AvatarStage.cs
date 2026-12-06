using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A page holding one kit avatar whose picture address the test sets.</summary>
public partial class AvatarStage
{
    [State]
    public partial string? Src { get; set; }
}
