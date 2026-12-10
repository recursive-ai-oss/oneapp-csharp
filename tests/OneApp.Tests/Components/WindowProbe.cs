using OneUI.Components;

namespace OneApp.Tests;

/// <summary>Listens on the window and the document and records what each handler saw, in the order the page raised it.</summary>
public partial class WindowProbe
{
    public WindowProbe() => Visibility = "visible";

    public List<string> Log { get; } = [];

    /// <summary>What the window-level keydown does: cancel the key, as an app-wide shortcut would.</summary>
    public bool CancelWindowKey { get; set; }

    [State]
    public partial int Resizes { get; set; }

    [State]
    public partial double Width { get; set; }

    [State]
    public partial double Height { get; set; }

    [State]
    public partial int Prints { get; set; }

    [State]
    public partial string Visibility { get; set; }

    [State]
    public partial bool Banner { get; set; }

    [State]
    public partial int Followed { get; set; }

    /// <summary>Changes what the page shows from outside an event, as a link hook that reacts to a followed link does.</summary>
    public void LinkFollowed()
    {
        Followed++;
        Banner = true;
    }

    private void OnResize(ResizeEvent e)
    {
        Resizes++;
        Width = e.InnerWidth;
        Height = e.InnerHeight;
        Log.Add($"resize:{e.InnerWidth}x{e.InnerHeight}");
    }

    private void OnPrint(DomEvent e)
    {
        if (e.Type == "beforeprint")
        {
            Prints++;
        }

        Log.Add(e.Type);
    }

    private void OnSystem(DomEvent e) => Log.Add(e.Type);

    private void OnVisibility(VisibilityChangeEvent e)
    {
        Visibility = e.Hidden ? "hidden" : "visible";
        Log.Add("visibilitychange:" + (e.Hidden ? "hidden" : "visible"));
    }

    private void OnFieldKey(KeyboardEvent e) => Log.Add("field:" + e.Key);

    private void OnDocumentKey(KeyboardEvent e) => Log.Add("document:" + e.Key);

    private void OnWindowKey(KeyboardEvent e)
    {
        Log.Add("window:" + e.Key);
        if (CancelWindowKey)
        {
            e.PreventDefault();
        }
    }

    private void OnCopy(ClipboardEvent e)
    {
        Log.Add("copy");
        e.ClipboardData.SetData("text/plain", "plain words");
        e.ClipboardData.SetData("text/html", "<b>bold words</b>");
        e.PreventDefault();
    }
}
