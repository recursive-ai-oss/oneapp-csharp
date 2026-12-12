using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A dialog, an alert dialog and a sheet, each holding the same bench of overlays.</summary>
public partial class KitOverlayDialogs
{
    [State]
    public partial bool DialogOpen { get; set; }

    [State]
    public partial bool AlertOpen { get; set; }

    [State]
    public partial bool SheetOpen { get; set; }
}
