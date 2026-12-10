using OneUI.Components;

namespace WindowEventsApp;

/// <summary>Counts the events a window and its document raise, to show when each one happens.</summary>
public partial class EventsPage
{
    [State]
    public partial double Width { get; set; }

    [State]
    public partial double Height { get; set; }

    [State]
    public partial int Resizes { get; set; }

    [State]
    public partial int Prints { get; set; }

    [State]
    public partial bool Printing { get; set; }

    [State]
    public partial string Visibility { get; set; }

    [State]
    public partial int Hidden { get; set; }

    [State]
    public partial string Network { get; set; }

    [State]
    public partial int FullscreenChanges { get; set; }

    [State]
    public partial string LastKey { get; set; }

    [State]
    public partial int Shown { get; set; }

    public EventsPage()
    {
        Visibility = "visible";
        Network = "online";
        LastKey = "none";
    }

    private void OnResize(ResizeEvent e)
    {
        Width = e.InnerWidth;
        Height = e.InnerHeight;
        Resizes++;
    }

    private void OnBeforePrint(DomEvent e)
    {
        Printing = true;
        Prints++;
    }

    private void OnAfterPrint(DomEvent e) => Printing = false;

    private void OnVisibility(VisibilityChangeEvent e)
    {
        Visibility = e.Hidden ? "hidden" : "visible";
        if (e.Hidden)
        {
            Hidden++;
        }
    }

    private void OnNetwork(DomEvent e) => Network = e.Type;

    private void OnFullscreen(DomEvent e) => FullscreenChanges++;

    private void OnKey(KeyboardEvent e) => LastKey = e.Key;

    private void OnShown(DomEvent e) => Shown++;
}
