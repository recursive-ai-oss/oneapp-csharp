using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A surface that groups related content: a rounded box on the card colour with a hairline ring. Put <see cref="CardHeader"/>,
/// <see cref="CardContent"/> and <see cref="CardFooter"/> inside it, in that order.
/// </summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class Card
{
    /// <summary>The density: <see cref="ControlSize.Default"/> or <see cref="ControlSize.Sm"/> (12 px padding instead of 16).</summary>
    [Param]
    public partial ControlSize Size { get; set; }
}
