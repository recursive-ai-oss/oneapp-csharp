using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// The root of a sidebar layout: it sizes the <see cref="Sidebar"/>, puts it beside a <see cref="SidebarInset"/> (or any content), watches the window's width to
/// switch to a sheet on a narrow window, and toggles the sidebar with Ctrl+B (Command+B on a Mac).
/// </summary>
/// <remarks>
/// The provider fills its container (<c>height: 100%</c>), so give that a height; the sidebar is positioned inside it rather than against the window, and the page content scrolls on its own.
/// All members are for the UI thread.
/// </remarks>
public partial class SidebarProvider
{
    private Action? _modelChanged;
    private SidebarModel? _subscribed;

    /// <summary>The shared state. Required.</summary>
    [Param(Required = true)]
    public partial SidebarModel Model { get; set; }

    /// <summary>The width of the open sidebar as a CSS length. Default <c>16rem</c>.</summary>
    [Param]
    public partial string Width { get; set; }

    /// <summary>The width of the icon rail as a CSS length. Default <c>3rem</c>.</summary>
    [Param]
    public partial string WidthIcon { get; set; }

    /// <summary>The key that, with Ctrl or Command, toggles the sidebar; empty or null for no shortcut. Default <c>b</c>.</summary>
    [Param]
    public partial string? ShortcutKey { get; set; }

    /// <summary>The window width in CSS pixels below which the sidebar is a sheet. Default 768.</summary>
    [Param]
    public partial double MobileBreakpoint { get; set; }

    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates a provider with a placeholder model.</summary>
    public SidebarProvider()
    {
        Model = new SidebarModel();
        Width = "16rem";
        WidthIcon = "3rem";
        ShortcutKey = "b";
        MobileBreakpoint = 768;
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _modelChanged = () => Revision++;
        _subscribed.Changed += _modelChanged;
        try
        {
            _subscribed.IsMobile = Context.GetViewportSize().Width is > 0 and var w && w < MobileBreakpoint;
        }
        catch (InvalidOperationException)
        {
            // No layout yet (a document without a viewport): stay on the wide layout until the first resize.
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

    private void Resized(ResizeEvent e) => Model.IsMobile = e.InnerWidth < MobileBreakpoint;

    // The shortcut works wherever the focus is: a key pressed in the page reaches the document, and one pressed on an element inside the provider reaches the provider first.
    private void Key(KeyboardEvent e)
    {
        if (e.DefaultPrevented)
        {
            return;
        }

        if (!string.IsNullOrEmpty(ShortcutKey) && (e.CtrlKey || e.MetaKey) && !e.AltKey && !e.ShiftKey && string.Equals(e.Key, ShortcutKey, StringComparison.OrdinalIgnoreCase))
        {
            e.PreventDefault();
            Model.Toggle();
        }
    }
}
