using OneUI.Components;

namespace Relay;

/// <summary>An outline icon from <see cref="Icons"/>, drawn in the surrounding text colour. It is decoration: put the accessible name on the control that holds it.</summary>
public partial class Icon
{
    /// <summary>The icon's name.</summary>
    [Param(Required = true)]
    public partial string Name { get; set; }

    /// <summary>Width and height in CSS pixels.</summary>
    [Param]
    public partial int Size { get; set; }

    /// <summary>Creates a 16 px icon.</summary>
    public Icon()
    {
        Size = 16;
    }
}
