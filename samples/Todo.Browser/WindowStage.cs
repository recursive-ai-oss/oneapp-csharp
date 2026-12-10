using OneUI.Components;

namespace TodoSample;

/// <summary>Listens on the window and the document and shows what the handlers saw, for a page that resizes and hides a real tab.</summary>
public partial class WindowStage
{
    [State]
    public partial int Resizes { get; set; }

    [State]
    public partial double Width { get; set; }

    [State]
    public partial double Height { get; set; }

    [State]
    public partial string Visibility { get; set; }

    [State]
    public partial int Hidden { get; set; }

    [State]
    public partial string LastKey { get; set; }

    public WindowStage()
    {
        Visibility = "visible";
        LastKey = "none";
    }

    private void OnResize(ResizeEvent e)
    {
        Resizes++;
        Width = e.InnerWidth;
        Height = e.InnerHeight;
    }

    private void OnVisibility(VisibilityChangeEvent e)
    {
        Visibility = e.Hidden ? "hidden" : "visible";
        if (e.Hidden)
        {
            Hidden++;
        }
    }

    private void OnKey(KeyboardEvent e)
    {
        LastKey = e.Key;
        if (e.Key == "q")
        {
            e.PreventDefault();
        }
    }
}
