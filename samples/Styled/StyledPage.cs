using OneUI.Components;

namespace Styled;

/// <summary>Kit components sized, placed and hooked by their caller: class, style, native attributes and events pass through to the element inside.</summary>
public partial class StyledPage
{
    /// <summary>Whether the dark tokens apply to the whole window.</summary>
    [Param]
    public partial bool Dark { get; set; }

    [State]
    public partial int Saves { get; set; }

    [State]
    public partial int Keys { get; set; }

    [State]
    public partial string Name { get; set; }

    [State]
    public partial string Submitted { get; set; }

    public StyledPage()
    {
        Name = "";
        Submitted = "";
    }

    private void Entered(KeyboardEvent e)
    {
        if (e.Key == "Enter")
        {
            Submitted = Name;
            Saves++;
        }
    }
}
