using OneUI.Components;

namespace TodoSample;

/// <summary>A tab strip with roving focus (arrow keys move the selection and focus) and an inline SVG icon bound to the selection.</summary>
public partial class RovingTabs
{
    private readonly List<string> _log = [];

    [State]
    public partial int Selected { get; set; }

    [State]
    public partial string LogText { get; set; }

    /// <summary>Stroke width of the icon; it follows the selected tab.</summary>
    public int StrokeWidth => 1 + Selected;

    public ElementRef First { get; } = new();

    public ElementRef Second { get; } = new();

    public ElementRef Third { get; } = new();

    public RovingTabs() => LogText = "";

    private int TabIndex(int i) => i == Selected ? 0 : -1;

    private void Log(string what)
    {
        _log.Add(what);
        LogText = string.Join(" ", _log);
    }

    private void Choose(int i) => Selected = i;

    private void OnKey(KeyboardEvent e)
    {
        int next = e.Key switch
        {
            "ArrowRight" => (Selected + 1) % 3,
            "ArrowLeft" => (Selected + 2) % 3,
            _ => -1,
        };
        if (next < 0)
        {
            return;
        }

        Selected = next;
        (next == 0 ? First : next == 1 ? Second : Third).Focus();
    }
}
