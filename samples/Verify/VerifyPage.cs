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

    /// <summary>The composition and input events the fields received, newest last, one per line: field, event, data, whether composing.</summary>
    [State]
    public partial string EventLog { get; set; }

    /// <summary>The last events, newest last, as the page shows them.</summary>
    [State]
    public partial string RecentLog { get; set; }

    [State]
    public partial string ScaleText { get; set; }

    [State]
    public partial string HitText { get; set; }

    public VerifyPage()
    {
        Status = "No items";
        CompText = "composition: none";
        SecretText = "password length: 0";
        EventLog = "";
        RecentLog = "";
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

    private readonly List<string> _log = [];

    private void Log(string field, DomEvent e)
    {
        var text = e switch
        {
            KeyboardEvent k => $"{field} {e.Type} {k.Key} {k.Code} composing={k.IsComposing}",
            CompositionEvent c => $"{field} {e.Type} '{c.Data}'",
            InputEvent i => $"{field} {e.Type} {i.InputType} '{i.Data}' composing={i.IsComposing}",
            _ => $"{field} {e.Type}",
        };
        _log.Add(text);
        if (_log.Count > 80)
        {
            _log.RemoveAt(0);
        }

        EventLog = string.Join('\n', _log);
        RecentLog = string.Join('\n', _log.Skip(Math.Max(0, _log.Count - 12)));
        CompText = text;
    }

    // A page may stop a key's propagation (the character still types) or cancel a character key (it types nothing).
    private void StopKey(KeyboardEvent e)
    {
        Log("stopper", e);
        e.StopPropagation();
    }

    private void CancelKey(KeyboardEvent e)
    {
        Log("canceller", e);
        if (e.Key.Length == 1)
        {
            e.PreventDefault();
        }
    }

    private void SecretTyped(InputEvent e) => SecretText = "password length: " + e.Value.Length;

    private void Add() => Status = $"Added item {++_items}";

    private void Pad(PointerEvent e) => HitText = $"pad: {++_pads} at {e.OffsetX:0},{e.OffsetY:0}";

    private void OpenDialog() => _host?.MainWindow.ShowModalDialog("confirm");

    private void OpenAriaDialog() => _host?.MainWindow.ShowModalDialog("confirm2");

    private void CloseAriaDialog() => _host?.MainWindow.CloseDialog("confirm2");

    private void CloseDialog() => _host?.MainWindow.CloseDialog("confirm");
}
