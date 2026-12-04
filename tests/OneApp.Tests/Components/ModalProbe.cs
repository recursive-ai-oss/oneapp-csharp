using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A page with a button and a tab bar, and the three kinds of modal dialog that can open over it.</summary>
public partial class ModalProbe
{
    [State]
    public partial bool KitOpen { get; set; }

    [State]
    public partial bool AlertOpen { get; set; }

    [State]
    public partial bool PlainOpen { get; set; }
}
