using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A component with elements to measure, a mix of focusable and unreachable controls, and timers.</summary>
public partial class Queried
{
    public Queried() => Status = "idle";

    [State]
    public partial string Status { get; set; }

    [State]
    public partial bool Late { get; set; }

    public ElementRef A { get; } = new();

    public ElementRef Box { get; } = new();

    public ElementRef Scroller { get; } = new();

    public ElementRef Field { get; } = new();

    public ElementRef LateBox { get; } = new();

    public ElementRef Wrap { get; } = new();

    public ElementRef Early { get; } = new();

    public ElementRef Skip { get; } = new();

    public ElementRef Off { get; } = new();

    public ElementRef Gone { get; } = new();

    public ElementRef Hid { get; } = new();

    public ElementRef Quiet { get; } = new();

    public ElementRef Ib { get; } = new();

    /// <summary>The element ids by the name of their <c>id</c> attribute, for tests.</summary>
    public Dictionary<string, int> Ids => new()
    {
        ["a"] = A.Node, ["box"] = Box.Node, ["scroller"] = Scroller.Node, ["field"] = Field.Node, ["wrap"] = Wrap.Node, ["early"] = Early.Node,
        ["skip"] = Skip.Node, ["off"] = Off.Node, ["gone"] = Gone.Node, ["hid"] = Hid.Node, ["quiet"] = Quiet.Node, ["ib"] = Ib.Node,
    };

    public IDisposable? Handle { get; private set; }

    public int Ticks { get; private set; }

    public void After(int ms) => Handle = SetTimeout(TimeSpan.FromMilliseconds(ms), () => Status = "fired");

    public void Every(int ms) => Handle = SetInterval(TimeSpan.FromMilliseconds(ms), () =>
    {
        Ticks++;
        Status = "tick" + Ticks;
    });
}
