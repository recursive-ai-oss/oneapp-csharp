using OneRender.Painting;
using OnePlatform;
using OneRender.Interaction;

namespace OneApp;

/// <summary>What <see cref="AppHost.OpenWindow"/> opens: a window of the app with its own page.</summary>
/// <remarks>
/// With neither <see cref="Parent"/> nor <see cref="Overlay"/> set the window is an ordinary main window. With a parent it is a dialog the
/// window system keeps above that window. With <see cref="Overlay"/> it is a keep-on-top window without a frame (a layer-shell surface on
/// Wayland).
/// </remarks>
public sealed class AppWindowOptions
{
    /// <summary>Creates options for a page.</summary>
    /// <param name="html">The document: HTML with inline <c>&lt;style&gt;</c> and style attributes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="html"/> is empty or white space: there would be no page to show. Pass a component through the other constructor to show one.</exception>
    public AppWindowOptions(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        if (string.IsNullOrWhiteSpace(html))
        {
            throw new ArgumentException("The page's HTML is empty; pass a document, or a component root through the constructor that takes one.", nameof(html));
        }

        Html = html;
    }

    /// <summary>Creates options for a OneUI component tree.</summary>
    /// <param name="root">The top-level component, not mounted anywhere. The window mounts it and shows what it renders; its markup's styles apply to the whole window.</param>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is null.</exception>
    public AppWindowOptions(OneUI.Components.Component root)
    {
        ArgumentNullException.ThrowIfNull(root);
        Root = root;
        Html = "";
    }

    /// <summary>The document to show; empty exactly when the window shows a component (<see cref="Root"/>). The constructors make the two sources exclusive: one of them is always set, never both.</summary>
    public string Html { get; private init; }

    /// <summary>The top-level component the window shows, or null for an HTML window.</summary>
    public OneUI.Components.Component? Root { get; private init; }

    /// <summary>The window's title. Default is the app's title.</summary>
    public string? Title { get; init; }

    /// <summary>Initial width in logical units (like CSS pixels; multiplied by the display's scale to get window pixels). Default 480.</summary>
    public int Width { get; init; } = 480;

    /// <summary>Initial height in logical units (like CSS pixels; multiplied by the display's scale to get window pixels). Default 320.</summary>
    public int Height { get; init; } = 320;

    /// <summary>Smallest width in logical units (like CSS pixels) the user can resize to; 0 for no limit.</summary>
    public int MinWidth { get; init; }

    /// <summary>Smallest height in logical units (like CSS pixels) the user can resize to; 0 for no limit.</summary>
    public int MinHeight { get; init; }

    /// <summary>Largest width in logical units (like CSS pixels) the user can resize to; 0 for no limit.</summary>
    public int MaxWidth { get; init; }

    /// <summary>Largest height in logical units (like CSS pixels) the user can resize to; 0 for no limit.</summary>
    public int MaxHeight { get; init; }

    /// <summary>Whether the user can resize the window. Default true.</summary>
    public bool Resizable { get; init; } = true;

    /// <summary>Who draws the frame. Default: the window system where it can, otherwise the platform layer.</summary>
    public DecorationPreference Decorations { get; init; } = DecorationPreference.Auto;

    /// <summary>Makes the window a dialog of this window. It must belong to the same host and be open.</summary>
    public AppWindow? Parent { get; init; }

    /// <summary>Makes the window a keep-on-top overlay. Throws <see cref="OverlayUnavailableException"/> from <see cref="AppHost.OpenWindow"/> when the window system has none, unless <see cref="OverlayOptions.FallbackToToplevel"/> is set.</summary>
    public OverlayOptions? Overlay { get; init; }

    /// <summary>Asks for the window to be kept above ordinary windows once it is shown; see <see cref="AppWindow.KeepAbove"/>. A failure is reported through <see cref="AppWindow.KeepAboveFailed"/>.</summary>
    public bool KeepAbove { get; init; }

    /// <summary>Whether closing this window counts toward ending the app. Default: true for ordinary windows, false for dialogs and overlays.</summary>
    public bool? IsMain { get; init; }

    /// <summary>Runs on the UI thread when this window's page is made (see <see cref="AppOptions.Setup"/>).</summary>
    public Action<InteractivePage>? Setup { get; init; }

    /// <summary>Takes part in custom elements the components use in this window; see <see cref="AppOptions.ElementInterop"/>.</summary>
    public IElementInterop? ElementInterop { get; init; }

    /// <summary>A host's image and canvas source for this window's pages; null uses <see cref="AppOptions.ImageSource"/>. When set it wins. See there.</summary>
    public IImageSource? ImageSource { get; init; }

    /// <summary>The address this window's pages are deemed to have; null uses <see cref="AppOptions.BaseUrl"/>. See there.</summary>
    public string? BaseUrl { get; init; }

    /// <summary>Supplies linked style sheets for this window's pages; null uses <see cref="AppOptions.StylesheetBytes"/>. When set it wins over the app's, and replaces the default disk lookup. See there.</summary>
    public Func<string, byte[]?>? StylesheetBytes { get; init; }

    /// <summary>Scrollbar layout for this window's page; see <see cref="AppOptions.Scrollbars"/>.</summary>
    public OneRender.Layout.ScrollbarMode Scrollbars { get; init; } = OneRender.Layout.ScrollbarMode.Classic;

    /// <summary>Scrollbar layout on a phone or tablet; see <see cref="AppOptions.TouchScrollbars"/>.</summary>
    public OneRender.Layout.ScrollbarMode TouchScrollbars { get; init; } = OneRender.Layout.ScrollbarMode.Hidden;

    /// <summary>Whether Tab and Shift+Tab wrap around at the ends of this window; see <see cref="AppOptions.WrapTabNavigation"/>.</summary>
    public bool WrapTabNavigation { get; init; } = true;

    /// <summary>This window's colour scheme; <see cref="ColorSchemePreference.System"/>, the default, takes the app's (<see cref="AppHost.ColorScheme"/>).</summary>
    public ColorSchemePreference ColorScheme { get; init; } = ColorSchemePreference.System;

    /// <summary>Whether the system's text size scales this window's page; null, the default, follows <see cref="AppOptions.FollowTextScale"/>.</summary>
    public bool? FollowTextScale { get; init; }

    /// <summary>Whether this window's sizes are logical units (true) or physical pixels (false); null, the default, follows <see cref="AppOptions.SizeInLogicalUnits"/>.</summary>
    public bool? SizeInLogicalUnits { get; init; }

    /// <summary>Status bar icon colour on a phone or tablet; see <see cref="AppOptions.SystemBarStyle"/>.</summary>
    public SystemBarStyle SystemBarStyle { get; init; } = SystemBarStyle.Auto;

    // The main window's settings from the app's options.
    internal AppWindowOptions With(AppOptions app) => new(this)
    {
        Title = app.Title,
        Width = app.Width,
        Height = app.Height,
        MinWidth = app.MinWidth,
        MinHeight = app.MinHeight,
        Decorations = app.Decorations,
        KeepAbove = app.KeepAbove,
        Setup = app.Setup,
        ElementInterop = app.ElementInterop,
        Scrollbars = app.Scrollbars,
        TouchScrollbars = app.TouchScrollbars,
        WrapTabNavigation = app.WrapTabNavigation,
        SystemBarStyle = app.SystemBarStyle,
        SizeInLogicalUnits = app.SizeInLogicalUnits,
        IsMain = true,
    };

    /// <summary>Copies another set of window options, to be changed with an object initializer: <c>new AppWindowOptions(options) { Title = ... }</c>. The copy shows the same page or component.</summary>
    /// <param name="from">The options to copy.</param>
    /// <exception cref="ArgumentNullException"><paramref name="from"/> is null.</exception>
    public AppWindowOptions(AppWindowOptions from)
    {
        ArgumentNullException.ThrowIfNull(from);
        Html = from.Html;
        Root = from.Root;
        Title = from.Title;
        SizeInLogicalUnits = from.SizeInLogicalUnits;
        Width = from.Width;
        Height = from.Height;
        MinWidth = from.MinWidth;
        MinHeight = from.MinHeight;
        MaxWidth = from.MaxWidth;
        MaxHeight = from.MaxHeight;
        Resizable = from.Resizable;
        Decorations = from.Decorations;
        Parent = from.Parent;
        Overlay = from.Overlay;
        KeepAbove = from.KeepAbove;
        IsMain = from.IsMain;
        Setup = from.Setup;
        ElementInterop = from.ElementInterop;
        BaseUrl = from.BaseUrl;
        ImageSource = from.ImageSource;
        StylesheetBytes = from.StylesheetBytes;
        Scrollbars = from.Scrollbars;
        TouchScrollbars = from.TouchScrollbars;
        WrapTabNavigation = from.WrapTabNavigation;
        SystemBarStyle = from.SystemBarStyle;
        ColorScheme = from.ColorScheme;
        FollowTextScale = from.FollowTextScale;
    }
}
