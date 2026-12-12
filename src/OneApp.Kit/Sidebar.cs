using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// The navigation panel of a <see cref="SidebarProvider"/>: a <see cref="SidebarHeader"/>, a scrolling <see cref="SidebarContent"/> of <see cref="SidebarGroup"/>s and a
/// <see cref="SidebarFooter"/>. It can be closed (sliding out, or shrinking to an icon rail), is a sheet over the page on a narrow window, and remembers nothing itself: its
/// open state is the <see cref="SidebarModel"/>'s.
/// </summary>
/// <remarks>
/// The panel is a <c>nav</c>-like landmark: give it <see cref="AriaLabel"/> (the default is "Sidebar"). On a narrow window the sheet is a modal dialog with the focus handling of
/// <see cref="Sheet"/>. All members are for the UI thread.
/// </remarks>
public partial class Sidebar
{
    private Action? _modelChanged;
    private SidebarModel? _subscribed;

    /// <summary>The shared state. Required.</summary>
    [Param(Required = true)]
    public partial SidebarModel Model { get; set; }

    /// <summary>The edge it is attached to. Default <see cref="SidebarSide.Left"/>.</summary>
    [Param]
    public partial SidebarSide Side { get; set; }

    /// <summary>How it sits in the page. Default <see cref="SidebarVariant.Sidebar"/>.</summary>
    [Param]
    public partial SidebarVariant Variant { get; set; }

    /// <summary>How it gives up its space when closed. Default <see cref="SidebarCollapsible.Offcanvas"/>.</summary>
    [Param]
    public partial SidebarCollapsible Collapsible { get; set; }

    /// <summary>The accessible name. Default "Sidebar".</summary>
    [Param]
    public partial string AriaLabel { get; set; }

    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates a left sidebar with a placeholder model.</summary>
    public Sidebar()
    {
        Model = new SidebarModel();
        AriaLabel = "Sidebar";
    }

    private bool Sheeted => Model.IsMobile && Collapsible != SidebarCollapsible.None;

    private bool SheetOpen => Model.OpenMobile;

    private void SheetChanged(bool open) => Model.OpenMobile = open;

    private bool Closed => Collapsible != SidebarCollapsible.None && !Model.Open;

    private string StateName => Collapsible == SidebarCollapsible.None ? "expanded" : Model.State;

    private string CollapsibleName => Closed ? (Collapsible == SidebarCollapsible.Icon ? "icon" : "offcanvas") : "";

    private SheetSide SheetEdge => Side == SidebarSide.Right ? OneApp.Kit.SheetSide.Right : OneApp.Kit.SheetSide.Left;

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _modelChanged = () => Revision++;
        _subscribed.Changed += _modelChanged;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _modelChanged;
        }
    }
}
