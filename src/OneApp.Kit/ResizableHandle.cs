using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// The divider between two <see cref="ResizablePanel"/>s: a hairline the person drags, or focuses and moves with the arrow keys
/// (the WAI-ARIA window splitter pattern).
/// </summary>
/// <remarks>
/// It is <c>role="separator"</c> and focusable, with <c>aria-valuenow</c> (the size of the panel before it in percent), <c>aria-valuemin</c>, <c>aria-valuemax</c> and
/// <c>aria-controls</c>. Arrow keys along the group's axis move it by <see cref="ResizableModel.KeyboardStep"/> percent, Home and End move it to the
/// first panel's smallest and largest size. All members are for the UI thread.
/// </remarks>
public partial class ResizableHandle
{
    private Action? _modelChanged;
    private ResizableModel? _subscribed;
    private int _index = -1;

    /// <summary>The shared sizes. Required.</summary>
    [Param(Required = true)]
    public partial ResizableModel Model { get; set; }

    /// <summary>Whether a small grip is drawn on the line.</summary>
    [Param]
    public partial bool WithHandle { get; set; }

    /// <summary>The accessible name; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    [State]
    private partial int Revision { get; set; }

    private bool Dragging => Model.Dragging;

    /// <summary>Creates a handle with a placeholder model.</summary>
    public ResizableHandle() => Model = new ResizableModel();

    private bool Vertical => Model.Orientation == Orientation.Vertical;

    private string Now => Math.Round(Model.SizeOf(_index)).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private string Min => Math.Round(Model.MinOf(_index)).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private string Max => Math.Round(Math.Min(Model.MaxOf(_index), 100)).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private string Controls => Model.PanelId(_index);

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _modelChanged = () => Revision++;
        _subscribed.Changed += _modelChanged;
        _index = _subscribed.AddHandle();
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _modelChanged;
            _subscribed.RemoveHandle();
        }
    }

    private void Down(PointerEvent e)
    {
        if (e.Button != 0)
        {
            return;
        }

        e.PreventDefault();
        Model.BeginDrag(_index, Vertical ? e.ClientY : e.ClientX);
    }

    private void Key(KeyboardEvent e)
    {
        double? delta = e.Key switch
        {
            "ArrowLeft" when !Vertical => -Model.KeyboardStep,
            "ArrowRight" when !Vertical => Model.KeyboardStep,
            "ArrowUp" when Vertical => -Model.KeyboardStep,
            "ArrowDown" when Vertical => Model.KeyboardStep,
            "Home" => -100,
            "End" => 100,
            _ => null,
        };
        if (delta is { } d)
        {
            e.PreventDefault();
            Model.Resize(_index, d);
        }
    }
}
