namespace OneApp.Kit;

/// <summary>How a <see cref="Sidebar"/> gives up its space when it is closed.</summary>
public enum SidebarCollapsible
{
    /// <summary>It slides out of the window.</summary>
    Offcanvas,

    /// <summary>It shrinks to a narrow rail of icons.</summary>
    Icon,

    /// <summary>It cannot be closed.</summary>
    None,
}

/// <summary>How a <see cref="Sidebar"/> sits in the page.</summary>
public enum SidebarVariant
{
    /// <summary>Fixed to the edge with a border.</summary>
    Sidebar,

    /// <summary>Inset from the edge as a rounded, bordered card with a shadow.</summary>
    Floating,

    /// <summary>The page content becomes the card: a rounded, inset <see cref="SidebarInset"/> beside a sidebar without a border.</summary>
    Inset,
}

/// <summary>The edge a <see cref="Sidebar"/> is attached to.</summary>
public enum SidebarSide
{
    /// <summary>The left edge.</summary>
    Left,

    /// <summary>The right edge.</summary>
    Right,
}

/// <summary>
/// The shared state of one <see cref="SidebarProvider"/>: whether the sidebar is open, and whether the window is narrow enough that it is shown as a sheet over the page
/// instead. The app creates one and passes it as <c>Model</c> to the provider, the <see cref="Sidebar"/>, every <see cref="SidebarTrigger"/>, <see cref="SidebarRail"/> and
/// <see cref="SidebarMenuButton"/>. To keep the open state between runs, save <see cref="Open"/> when <see cref="OpenChanged"/> is raised and pass the saved value to the constructor.
/// </summary>
/// <remarks>Not thread-safe; use it on the UI thread like the components that share it.</remarks>
public sealed class SidebarModel
{
    private bool _open;
    private bool _openMobile;
    private bool _mobile;

    /// <summary>Creates a model.</summary>
    /// <param name="open">Whether the sidebar starts open on a wide window.</param>
    public SidebarModel(bool open = true) => _open = open;

    /// <summary>Raised after any state changes (open, mobile or the mobile sheet).</summary>
    public event Action? Changed;

    /// <summary>Raised with the new value after <see cref="Open"/> changes, for saving it.</summary>
    public event Action<bool>? OpenChanged;

    /// <summary>Whether the sidebar is open on a wide window. Setting it raises <see cref="Changed"/> and <see cref="OpenChanged"/> if it differs.</summary>
    public bool Open
    {
        get => _open;
        set
        {
            if (_open != value)
            {
                _open = value;
                Changed?.Invoke();
                OpenChanged?.Invoke(value);
            }
        }
    }

    /// <summary>Whether the window is narrow and the sidebar is a sheet. Set by <see cref="SidebarProvider"/>.</summary>
    public bool IsMobile
    {
        get => _mobile;
        set
        {
            if (_mobile != value)
            {
                _mobile = value;
                _openMobile = false;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>Whether the sheet is showing on a narrow window.</summary>
    public bool OpenMobile
    {
        get => _openMobile;
        set
        {
            if (_openMobile != value)
            {
                _openMobile = value;
                Changed?.Invoke();
            }
        }
    }

    /// <summary><c>expanded</c> or <c>collapsed</c>, as the wide-window sidebar is now.</summary>
    public string State => _open ? "expanded" : "collapsed";

    /// <summary>Opens or closes the sidebar: the sheet on a narrow window, the sidebar itself otherwise.</summary>
    public void Toggle()
    {
        if (_mobile)
        {
            OpenMobile = !_openMobile;
        }
        else
        {
            Open = !_open;
        }
    }
}
