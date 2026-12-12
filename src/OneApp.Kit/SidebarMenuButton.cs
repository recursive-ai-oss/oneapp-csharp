using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The size of a <see cref="SidebarMenuButton"/>.</summary>
public enum SidebarButtonSize
{
    /// <summary>32 px high.</summary>
    Default,

    /// <summary>28 px high, with smaller text.</summary>
    Sm,

    /// <summary>48 px high, for an entry with two lines.</summary>
    Lg,
}

/// <summary>One clickable entry of a <see cref="SidebarMenu"/>: an icon and a label. While the sidebar is an icon rail only the icon shows, and <see cref="TooltipText"/> appears on hover.</summary>
/// <remarks>
/// Wrap the label in a <c>span</c> so it can be hidden in the rail. Pass <c>on:click</c> through the tag to navigate. <see cref="Active"/> marks the current page and sets
/// <c>aria-current="page"</c>. All members are for the UI thread.
/// </remarks>
public partial class SidebarMenuButton
{
    private Action? _modelChanged;
    private SidebarModel? _subscribed;

    /// <summary>The shared state, so the button knows when to show its tooltip; null for a button that never does.</summary>
    [Param]
    public partial SidebarModel? Model { get; set; }

    /// <summary>Whether this entry is the current page.</summary>
    [Param]
    public partial bool Active { get; set; }

    /// <summary>The height of the button. Default <see cref="SidebarButtonSize.Default"/>.</summary>
    [Param]
    public partial SidebarButtonSize Size { get; set; }

    /// <summary>Whether the button has a border and the page background instead of a bare look.</summary>
    [Param]
    public partial bool Outline { get; set; }

    /// <summary>Whether the button ignores input and is drawn dimmed.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>The text shown beside the icon while the sidebar is an icon rail; null for none.</summary>
    [Param]
    public partial string? TooltipText { get; set; }

    [State]
    private partial int Revision { get; set; }

    private bool RailShown => Model is { IsMobile: false, Open: false };

    private bool TipOff => TooltipText is null || !RailShown;

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        if (_subscribed is not null)
        {
            _modelChanged = () => Revision++;
            _subscribed.Changed += _modelChanged;
        }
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
