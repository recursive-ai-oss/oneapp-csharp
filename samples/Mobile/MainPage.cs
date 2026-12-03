using OneApp.Kit;
using OneUI.Components;

namespace MobileSample;

/// <summary>A card with a field, a counter, a dialog and a long list: what a touch screen needs to show.</summary>
public partial class MainPage
{
    [State]
    private partial string Name { get; set; }

    [State]
    private partial int Taps { get; set; }

    [State]
    private partial bool DialogOpen { get; set; }

    [State]
    private partial string DialogState { get; set; }

    [State]
    private partial List<int> Rows { get; set; }

    /// <summary>Starts with the state the first build reads (a list the page loops over must exist before it is built).</summary>
    public MainPage()
    {
        Name = "World";
        DialogState = "closed";
        Rows = [.. Enumerable.Range(1, 200)];
    }

    private void SetDialog(bool open)
    {
        DialogOpen = open;
        DialogState = open ? "open" : "closed";
    }
}
