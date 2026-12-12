using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The button that opens and closes a <see cref="Sidebar"/>: the sheet on a narrow window, the sidebar itself otherwise.</summary>
/// <remarks>Its accessible name is "Toggle Sidebar" unless <see cref="AriaLabel"/> says otherwise. All members are for the UI thread.</remarks>
public partial class SidebarTrigger
{
    private Action? _modelChanged;
    private SidebarModel? _subscribed;

    /// <summary>The shared state. Required.</summary>
    [Param(Required = true)]
    public partial SidebarModel Model { get; set; }

    /// <summary>The accessible name. Default "Toggle Sidebar".</summary>
    [Param]
    public partial string AriaLabel { get; set; }

    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates a trigger with a placeholder model.</summary>
    public SidebarTrigger()
    {
        Model = new SidebarModel();
        AriaLabel = "Toggle Sidebar";
    }

    private string Expanded => Model.IsMobile ? (Model.OpenMobile ? "true" : "false") : (Model.Open ? "true" : "false");

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _modelChanged = () => Revision++;
        _subscribed.Changed += _modelChanged;
        Revision++;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _modelChanged;
        }
    }

    private void Clicked() => Model.Toggle();
}
