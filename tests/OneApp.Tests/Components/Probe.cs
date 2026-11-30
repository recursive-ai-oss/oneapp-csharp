using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A component that exercises text, attributes, controls, events and a keyed list in a native window.</summary>
public partial class Probe
{
    public List<string> Notes { get; } = [];

    public int Outer { get; private set; }

    [State]
    public partial string Name { get; set; }

    [State]
    public partial bool Agree { get; set; }

    [State]
    public partial int Count { get; set; }

    [State]
    public partial List<int> Items { get; set; }

    public Probe()
    {
        Name = "";
        Items = [];
    }

    public ElementRef Field { get; } = new();

    private void Note(string what) => Notes.Add(what);

    private void Inc() => Count++;

    private void OuterClick() => Outer++;

    private void Stop(MouseEvent e)
    {
        e.StopPropagation();
        Notes.Add("stop");
    }

    private void OnKey(KeyboardEvent e) => Notes.Add("key:" + e.Key);
}
