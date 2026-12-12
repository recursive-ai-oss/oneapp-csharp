using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// Panels that the person can resize by dragging or using the keyboard on the <see cref="ResizableHandle"/> between them. Put <see cref="ResizablePanel"/>s
/// and <see cref="ResizableHandle"/>s alternately inside, all sharing one <see cref="ResizableModel"/>.
/// </summary>
/// <remarks>
/// The group fills its container, so give the container a height (and width). Panels' sizes are percentages of the group along <see cref="Orientation"/>.
/// All members are for the UI thread.
/// </remarks>
public partial class ResizablePanelGroup
{
    private ElementRef Root { get; } = new();

    private Action? _modelChanged;
    private ResizableModel? _subscribed;

    /// <summary>The shared sizes. Required.</summary>
    [Param(Required = true)]
    public partial ResizableModel Model { get; set; }

    /// <summary>The direction the panels are laid along: horizontal puts them side by side (the default), vertical stacks them.</summary>
    [Param]
    public partial Orientation Orientation { get; set; }

    [State]
    private partial int Revision { get; set; }

    private bool Dragging => Model.Dragging;

    /// <summary>Creates a horizontal group with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public ResizablePanelGroup() => Model = new ResizableModel();

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _subscribed.Orientation = Orientation;
        _subscribed.Root = Root;
        _modelChanged = () => Revision++;
        _subscribed.Changed += _modelChanged;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _modelChanged;
            _subscribed.Root = null;
        }
    }

    private double Position(MouseEvent e) => Orientation == Orientation.Vertical ? e.ClientY : e.ClientX;

    private void Move(PointerEvent e)
    {
        if (!Model.Dragging)
        {
            return;
        }

        if ((e.Buttons & 1) == 0)
        {
            Model.EndDrag();
            return;
        }

        Model.Drag(Position(e));
    }

    private void Up() => Model.EndDrag();
}
