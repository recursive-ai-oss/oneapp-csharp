using OneApp;
using OneUI.Components;

namespace DesktopApp;

/// <summary>A page that shows what the window and the app are doing, for checking desktop behaviour by hand.</summary>
public partial class DesktopPage
{
    private AppHost? _host;
    private int _keys;
    private int _dock;
    private int _inputs;
    private int _changes;

    [State]
    public partial string ColorLog { get; set; }

    [State]
    public partial string ColorLog2 { get; set; }

    [State]
    public partial string StateText { get; set; }

    [State]
    public partial string FocusText { get; set; }

    [State]
    public partial string KeysText { get; set; }

    [State]
    public partial string DockText { get; set; }

    public DesktopPage()
    {
        ColorLog = "no colour chosen";
        ColorLog2 = "no colour chosen";
        StateText = "";
        FocusText = "";
        KeysText = "keys: 0";
        DockText = "dock clicks: 0";
    }

    /// <summary>Follows the host's window and Dock clicks.</summary>
    public void Attach(AppHost host)
    {
        _host = host;
        var w = host.MainWindow;
        w.StateChanged += _ => Refresh();
        w.FocusChanged += _ => Refresh();
        w.PreviewKey += k =>
        {
            if (k.IsDown)
            {
                _keys++;
                KeysText = $"keys: {_keys} (last {k.Key})";
            }
        };
        host.Reopened += visible =>
        {
            _dock++;
            DockText = $"dock clicks: {_dock} (a window was on screen: {visible})";
            Refresh();
        };
        Refresh();
    }

    private void Refresh()
    {
        if (_host?.MainWindow is { } w)
        {
            StateText = $"state: {w.State.ToString().ToLowerInvariant()}, visible: {w.IsVisible}";
            FocusText = "focused: " + w.IsFocused;
        }
    }

    private void ColorInput(InputEvent e) => ColorLog = $"input {e.Value} (inputs {++_inputs}, changes {_changes})";

    private void ColorChanged(InputEvent e) => ColorLog = $"change {e.Value} (inputs {_inputs}, changes {++_changes})";

    private void ChangeOnly(InputEvent e) => ColorLog2 = "change " + e.Value;

    private void ToggleFullscreen()
    {
        if (_host?.MainWindow is { } w)
        {
            w.Fullscreen = !w.Fullscreen;
        }
    }

    private void HideWindow()
    {
        _host?.MainWindow.Hide();
        Refresh();
    }

    private async void HideThenShow()
    {
        if (_host?.MainWindow is not { } w)
        {
            return;
        }

        w.Hide();
        await Task.Delay(3000);
        w.Show();
        Refresh();
    }
}
