using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A parent that owns a checkbox's value and refuses every change.</summary>
public partial class Locked
{
    [State]
    public partial bool Value { get; set; }

    [State]
    public partial int Asked { get; set; }
}
