using OneUI.Components;

namespace OneApp.Kit;

/// <summary>One resizable region of a <see cref="ResizablePanelGroup"/>. Its content scrolls or clips inside it.</summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class ResizablePanel
{
    private Action? _modelChanged;
    private ResizableModel? _subscribed;
    private int _index = -1;

    /// <summary>The shared sizes. Required.</summary>
    [Param(Required = true)]
    public partial ResizableModel Model { get; set; }

    /// <summary>
    /// The element's id, written like the native attribute (<c>id="files"</c>). The handle before or after the panel names it in <c>aria-controls</c>.
    /// Null gives the panel a generated id.
    /// </summary>
    [Param]
    public partial string? id { get; set; }

    /// <summary>The starting size in percent of the group; null shares what the other panels leave equally.</summary>
    [Param]
    public partial double? DefaultSize { get; set; }

    /// <summary>The smallest size in percent. Default 0.</summary>
    [Param]
    public partial double MinSize { get; set; }

    /// <summary>The largest size in percent. Default 100.</summary>
    [Param]
    public partial double MaxSize { get; set; }

    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates a panel with no limits and a placeholder model.</summary>
    public ResizablePanel()
    {
        Model = new ResizableModel();
        MaxSize = 100;
    }

    private string Flex => Size.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + " 1 0px";

    private double Size => Model.SizeOf(_index);

    internal string PanelElementId => id ?? Model.GeneratedPanelId(_index);

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _modelChanged = () => Revision++;
        _subscribed.Changed += _modelChanged;
        _index = _subscribed.AddPanel(this);
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _modelChanged;
            _subscribed.RemovePanel(this);
        }
    }
}
