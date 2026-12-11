using OneApp.Kit;
using OneUI.Components;

namespace OneApp.Tests;

/// <summary>The kit's Dialog with a trigger, two fields and two buttons, between two buttons of the page.</summary>
public partial class KitDialogStage
{
    [State]
    public partial bool DialogOpen { get; set; }
}
