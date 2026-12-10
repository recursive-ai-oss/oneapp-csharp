using OneApp;
using OnePlatform;
using OneUI.Components;

namespace FramelessApp;

/// <summary>A page with its own title bar for a window that has no frame.</summary>
public partial class FramelessPage
{
    private AppWindow? _window;

    [State]
    public partial string StateText { get; set; }

    [State]
    public partial string BoundsText { get; set; }

    [State]
    public partial string VisText { get; set; }

    [State]
    public partial string MaxGlyph { get; set; }

    [State]
    public partial string MaxLabel { get; set; }

    // A compositor without minimize leaves the button out rather than offering one that throws.
    [State]
    public partial bool CanMinimize { get; set; }

    public FramelessPage()
    {
        VisText = "";
        StateText = "";
        BoundsText = "";
        MaxGlyph = "\u25A1";
        MaxLabel = "Maximize";
        CanMinimize = true;
    }

    /// <summary>Follows the window the page is shown in.</summary>
    public void Attach(AppWindow window)
    {
        _window = window;
        CanMinimize = window.CanMinimize;
        window.StateChanged += _ => Refresh();
        window.BoundsChanged += _ => Refresh();
        Refresh();
    }

    private void Refresh()
    {
        if (_window is not { } w)
        {
            return;
        }

        VisText = "visible: " + w.IsVisible;
        StateText = "State: " + w.State.ToString().ToLowerInvariant();
        var b = w.Bounds;
        BoundsText = w.CanPlace ? $"{b.Width} x {b.Height} at {b.X}, {b.Y}" : $"{b.Width} x {b.Height} (the window system places the window)";
        var maximized = w.State == WindowState.Maximized;
        MaxGlyph = maximized ? "\u2750" : "\u25A1";
        MaxLabel = maximized ? "Restore" : "Maximize";
    }

    private void Minimize() => _window?.Minimize();

    private void ToggleMaximize()
    {
        if (_window is { } w)
        {
            if (w.State == WindowState.Maximized)
            {
                w.Restore();
            }
            else
            {
                w.Maximize();
            }
        }
    }

    private void ToggleFullscreen()
    {
        if (_window is { } w)
        {
            w.Fullscreen = !w.Fullscreen;
        }
    }

    private void HideWindow()
    {
        _window?.Hide();
        Refresh();
    }

    private async void HideThenShow()
    {
        if (_window is not { } w)
        {
            return;
        }

        w.Hide();
        await Task.Delay(3000);
        w.Show();
        Refresh();
    }

    private void Close() => _window?.Close();
}
