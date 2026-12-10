using OneApp;
using OneUI.Components;

namespace VerifyApp;

/// <summary>A page for checking input methods, live regions, dialogs, display scale and zoom by hand.</summary>
public partial class VerifyPage
{
    private AppHost? _host;
    private int _items;
    private int _pads;

    [State]
    public partial string Status { get; set; }

    [State]
    public partial string CompText { get; set; }

    // Only the length is shown, so a check of the password field can see that a value arrived without the secret being printed anywhere.
    [State]
    public partial string SecretText { get; set; }

    [State]
    public partial string ScaleText { get; set; }

    [State]
    public partial string HitText { get; set; }

    public VerifyPage()
    {
        Status = "No items";
        CompText = "composition: none";
        SecretText = "password length: 0";
        ScaleText = "";
        HitText = "pad: 0";
    }

    /// <summary>Follows the host's window scale and zoom.</summary>
    public void Attach(AppHost host)
    {
        _host = host;
        var w = host.MainWindow;
        w.ZoomChanged += _ => Refresh();
        w.StateChanged += _ => Refresh();
        w.ScaleChanged += _ => Refresh();
        Refresh();
    }

    private void Refresh()
    {
        if (_host?.MainWindow is { } w)
        {
            ScaleText = $"zoom {w.Zoom:0.##}, display scale {w.Scale:0.##}, window {w.Bounds.Width}x{w.Bounds.Height} px";
        }
    }

    private void CompStart(CompositionEvent e) => CompText = "start";

    private void CompUpdate(CompositionEvent e) => CompText = "update: " + e.Data;

    private void CompEnd(CompositionEvent e) => CompText = "end: " + e.Data;

    private void SecretTyped(InputEvent e) => SecretText = "password length: " + e.Value.Length;

    private void Typed(InputEvent e) => CompText = "input: " + e.Value;

    private void Add() => Status = $"Added item {++_items}";

    private void Pad(PointerEvent e) => HitText = $"pad: {++_pads} at {e.OffsetX:0},{e.OffsetY:0}";

    private void OpenDialog() => _host?.MainWindow.ShowModalDialog("confirm");

    private void OpenAriaDialog() => _host?.MainWindow.ShowModalDialog("confirm2");

    private void CloseAriaDialog() => _host?.MainWindow.CloseDialog("confirm2");

    private void CloseDialog() => _host?.MainWindow.CloseDialog("confirm");
}
