using OnePlatform;
using OnePlatform.Shell;
using OneRender.Interaction;
using OneRender.Painting;

namespace OneApp;

/// <summary>What an <see cref="AppHost"/> shows and how its window starts.</summary>
public sealed class AppOptions
{
    /// <summary>Creates options for a page.</summary>
    /// <param name="html">The document: HTML with inline <c>&lt;style&gt;</c> and style attributes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="html"/> is empty or white space: there would be no page to show. Pass a component through the other constructor to show one.</exception>
    public AppOptions(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        if (string.IsNullOrWhiteSpace(html))
        {
            throw new ArgumentException("The page's HTML is empty; pass a document, or a component root through the constructor that takes one.", nameof(html));
        }

        Html = html;
    }

    /// <summary>Creates options for a OneUI component tree in the main window.</summary>
    /// <param name="root">The top-level component, not mounted anywhere. The app mounts it and shows what it renders.</param>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is null.</exception>
    public AppOptions(OneUI.Components.Component root)
    {
        ArgumentNullException.ThrowIfNull(root);
        Root = root;
        Html = "";
    }

    /// <summary>Copies another set of options, to be changed with an object initializer: <c>new AppOptions(options) { Setup = ... }</c>. The copy shows the same page or component.</summary>
    /// <param name="other">The options to copy.</param>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is null.</exception>
    public AppOptions(AppOptions other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Html = other.Html;
        Root = other.Root;
        Icon = other.Icon;
        IconFile = other.IconFile;
        Title = other.Title;
        SizeInLogicalUnits = other.SizeInLogicalUnits;
        Width = other.Width;
        Height = other.Height;
        Backend = other.Backend;
        DisplayName = other.DisplayName;
        Fonts = other.Fonts;
        SystemFonts = other.SystemFonts;
        SystemFontFolders = other.SystemFontFolders;
        UseGpu = other.UseGpu;
        Setup = other.Setup;
        ElementInterop = other.ElementInterop;
        ChangeRejected = other.ChangeRejected;
        BaseUrl = other.BaseUrl;
        ImageSource = other.ImageSource;
        StylesheetBytes = other.StylesheetBytes;
        Documents = other.Documents;
        DocumentConverters = other.DocumentConverters;
        Scrollbars = other.Scrollbars;
        TouchScrollbars = other.TouchScrollbars;
        FormTheme = other.FormTheme;
        WrapTabNavigation = other.WrapTabNavigation;
        IdleTrim = other.IdleTrim;
        GpuSwapchainImages = other.GpuSwapchainImages;
        SystemBarStyle = other.SystemBarStyle;
        ViewportFit = other.ViewportFit;
        Harness = other.Harness;
        AppId = other.AppId;
        Decorations = other.Decorations;
        MinWidth = other.MinWidth;
        MinHeight = other.MinHeight;
        KeepAbove = other.KeepAbove;
        MaxWidth = other.MaxWidth;
        MaxHeight = other.MaxHeight;
        Resizable = other.Resizable;
        Frameless = other.Frameless;
        Transparent = other.Transparent;
        UrlSchemes = other.UrlSchemes;
        DocumentTypes = other.DocumentTypes;
        OpenDocuments = other.OpenDocuments;
        WindowState = other.WindowState;
        RememberPlacement = other.RememberPlacement;
        StateDirectory = other.StateDirectory;
        Router = other.Router;
        CrashReports = other.CrashReports;
        CrashReportDirectory = other.CrashReportDirectory;
        Exit = other.Exit;
        SingleInstance = other.SingleInstance;
        ActivateOnSecondLaunch = other.ActivateOnSecondLaunch;
        ShowWindowOnReopen = other.ShowWindowOnReopen;
        Accessibility = other.Accessibility;
        SessionBusAddress = other.SessionBusAddress;
        DesktopServices = other.DesktopServices;
        OpenLinks = other.OpenLinks;
        TrackVisitedLinks = other.TrackVisitedLinks;
        UrlOpener = other.UrlOpener;
    }

    /// <summary>The document to show; empty exactly when the app shows a component (<see cref="Root"/>). The constructors make the two sources exclusive: one of them is always set, never both.</summary>
    public string Html { get; }

    /// <summary>The top-level component the main window shows, or null for an HTML page.</summary>
    public OneUI.Components.Component? Root { get; }

    /// <summary>
    /// The application's icon as the bytes of a PNG, JPEG, WebP or SVG file; null for the default. OneApp applies it to every window the app opens (the
    /// title bar and taskbar on Wayland and X11) and to the tray item <see cref="AppShell.ShowTrayAsync"/> makes, with nothing installed in an icon theme.
    /// Windows and macOS windows keep the icon of the executable or bundle. Without this and <see cref="IconFile"/> the app uses the picture named by
    /// the project's <c>OneAppIcon</c> property, which the build embeds, so an app needs no code for an icon. A square picture of 256 pixels or more is best.
    /// <see cref="AppHost.Create"/> throws <see cref="ArgumentException"/> when these bytes are not a picture.
    /// </summary>
    public byte[]? Icon { get; init; }

    /// <summary>
    /// The path of an icon file (PNG, JPEG, WebP or SVG), read when the host is created; the same as <see cref="Icon"/> but from disk. <see cref="Icon"/> wins when both are set.
    /// <see cref="AppHost.Create"/> throws <see cref="ArgumentException"/> when it cannot be read or decoded.
    /// </summary>
    public string? IconFile { get; init; }

    /// <summary>
    /// Whether <see cref="Width"/>, <see cref="Height"/>, <see cref="MinWidth"/>, <see cref="MinHeight"/> and the sizes of the app's other windows are logical
    /// units (like CSS pixels, times the display's scale), the default, or physical window pixels as OneApp 1.1 treated them on Windows, macOS and X11.
    /// Set false to keep 1.1 sizes; Wayland windows were always logical. <see cref="AppWindowOptions.SizeInLogicalUnits"/> overrides it per window.
    /// </summary>
    public bool SizeInLogicalUnits { get; init; } = true;

    /// <summary>The window's title. Default <c>"OneApp"</c>.</summary>
    public string Title { get; init; } = "OneApp";

    /// <summary>The window's initial width in logical units (like CSS pixels; multiplied by the display's scale to get window pixels). Default 960.</summary>
    public int Width { get; init; } = 960;

    /// <summary>The window's initial height in logical units (like CSS pixels; multiplied by the display's scale to get window pixels). Default 640.</summary>
    public int Height { get; init; } = 640;

    /// <summary>
    /// The windowing backend. <see cref="PlatformBackendKind.Auto"/> (the default) uses the session's, and a headless window when there is none.
    /// </summary>
    public PlatformBackendKind Backend { get; init; } = PlatformBackendKind.Auto;

    /// <summary>The display to connect to, such as a Wayland socket name; null uses the process's environment.</summary>
    public string? DisplayName { get; init; }

    /// <summary>
    /// Extra font files (TTF/OTF/TTC bytes) added to the fonts that ship with OneRender. Their family names come from the files. A file the font reader
    /// cannot load is skipped with a message on standard error and listed in <see cref="AppHost.SkippedFonts"/>; it never stops the app from starting.
    /// A file may be at most 64 MiB; installed fonts have a larger limit. Colour emoji: the system's own emoji font draws them, and the <c>RecursiveAI.OneRender.Fonts.Emoji</c> package supplies Noto Color Emoji as the fallback for a system without one.
    /// </summary>
    public IReadOnlyList<byte[]> Fonts { get; init; } = [];

    /// <summary>
    /// Whether pages may use the fonts installed on the system: a family named in <c>font-family</c> that the app and OneRender's fonts don't have is
    /// looked up among them, <c>system-ui</c> and its siblings map to the platform's fonts, and a character no listed family has is drawn from an installed
    /// font that has it, chosen by script and the text's <c>lang</c>. Default true. Set false for output that is the same on every machine (tests and pixel
    /// comparisons); setting the environment variable <c>ONEAPP_SYSTEM_FONTS</c> to <c>off</c> does the same without a code change. Pages only; the
    /// app's own element-tree screens keep using the app's and packaged fonts.
    /// </summary>
    public bool SystemFonts { get; init; } = true;

    /// <summary>
    /// The folders searched for installed fonts, recursively. Null (the default) searches the operating system's own font folders. A list replaces them,
    /// which gives an app or a test exactly the fonts it names. Ignored when <see cref="SystemFonts"/> is false.
    /// </summary>
    public IReadOnlyList<string>? SystemFontFolders { get; init; }

    /// <summary>
    /// Whether to draw on the GPU. When false (or when no GPU device can be made, or the user sets <c>ONEAPP_PRESENTER=cpu</c>) windows that can show
    /// CPU pixels are drawn by the rasterizer; others are not drawn and only the rasterizer capture works (<see cref="AppHost.Presenter"/> says which).
    /// A native window that can do neither makes <see cref="AppHost.Create"/> throw <see cref="PresenterUnavailableException"/>.
    /// </summary>
    public bool UseGpu { get; init; } = true;

    /// <summary>
    /// Runs on the UI thread when the page is created, before the first frame. A size or scale change resizes the page in place, so listeners,
    /// focus, typed values and scroll positions stay without being set again.
    /// </summary>
    public Action<InteractivePage>? Setup { get; init; }

    /// <summary>
    /// Takes part in custom elements the components use (properties, listeners, events from the element) in this window; null for none.
    /// See <see cref="IElementInterop"/>. It has to be set here, before the first component is mounted.
    /// </summary>
    public IElementInterop? ElementInterop { get; init; }

    /// <summary>
    /// Told of each change the page refuses because of its value (see <see cref="AppHost.ChangeRejected"/>), from the first one on: the event cannot be
    /// subscribed before the first window mounts its components, this can. Raised on the UI thread; do not touch the page or component state from it.
    /// </summary>
    public EventHandler<ChangeRejectedEventArgs>? ChangeRejected { get; init; }

    /// <summary>
    /// Decides which HTML documents the page's <c>iframe</c>, <c>object</c> and <c>embed</c> elements show. It is called on the UI thread, once per address, with the
    /// absolute address, and answers <see cref="DocumentAnswer.Allow"/>, <see cref="DocumentAnswer.Deny"/>, <see cref="DocumentAnswer.Supply"/> (the app hands over
    /// the document) or <see cref="DocumentAnswer.Default"/>. <c>srcdoc</c> and <c>data:</c> documents are part of the page and never asked about. Default rule: files inside the
    /// page's own folder are read, everything else, network addresses included, is refused, since remote content inside an app is a security choice that is the
    /// app's to make; answer <see cref="DocumentAnswer.Allow"/> for an address to fetch it in the background (the frame shows once it arrives; layout does not wait). A hook that throws refuses the document.
    /// </summary>
    public Func<DocumentRequest, DocumentAnswer>? Documents { get; init; }

    /// <summary>
    /// Shows documents that are not HTML in those elements: a converter turns the bytes of a document (a PDF, say, with <c>RecursiveAI.OneApp.Pdf</c>) into HTML.
    /// The address still has to pass <see cref="Documents"/>. Default none: such an address shows an empty box.
    /// </summary>
    public IReadOnlyList<IDocumentConverter>? DocumentConverters { get; init; }

    /// <summary>
    /// Supplies images and <c>canvas</c> bitmaps the page's own images (<c>data:</c> URLs and the ones the app registers) do not have, for
    /// a library that draws into bitmaps, such as a script runtime. It is asked after the app's own images, on the UI thread, for <c>img</c>, <c>url()</c> and
    /// <c>canvas</c> (OneRender's <c>IImageSource</c>: <c>TryGetImage</c>, <c>TryGetElementSource</c>, <c>TryGetCanvas</c>). The handles it returns are its own; the pixels
    /// behind them come from the same object when it also implements OneRender.Image's <c>IImageResolver</c> (straight-alpha RGBA, at least 1 x 1), and a handle
    /// it cannot resolve shows nothing. After it changes the pixels behind a handle and keeps their size, call <see cref="AppWindow.InvalidateImage"/>. A window can
    /// set its own (<see cref="AppWindowOptions.ImageSource"/>), which wins. Null, the default, is no host images: a canvas is an empty, transparent box.
    /// </summary>
    public IImageSource? ImageSource { get; init; }

    /// <summary>
    /// The address the app's pages are deemed to have: a relative <c>href</c> of <c>&lt;link rel="stylesheet"&gt;</c> or <c>@import</c>, and a relative
    /// <c>src</c> or <c>url()</c> of a picture, resolves against it (the HTML and CSS specifications' base URL; a <c>&lt;base href&gt;</c> in the page moves it). Null, the
    /// default, is the app's content root: the folder of the running application (<see cref="AppContext.BaseDirectory"/>), or the working folder on Android, as a
    /// <c>file:</c> address, so a <c>.css</c> or image file copied next to the program is found (see <c>OneAppAsset</c> in <c>docs/images.md</c>). A window can set its own (<see cref="AppWindowOptions.BaseUrl"/>).
    /// </summary>
    public string? BaseUrl { get; init; }

    /// <summary>
    /// Supplies the bytes of a linked or imported style sheet. It is called on the UI thread with the absolute address (the <c>href</c> resolved against
    /// <see cref="BaseUrl"/>) and returns the UTF-8 sheet, or null when there is none: a sheet that is null or throws is skipped, as a failed fetch is, and the
    /// page paints without it. Null, the default, reads <c>file:</c> addresses from disk, but only files inside the base address's folder, and loads nothing for other
    /// schemes. A window can set its own (<see cref="AppWindowOptions.StylesheetBytes"/>), which wins over this one.
    /// </summary>
    public Func<string, byte[]?>? StylesheetBytes { get; init; }

    /// <summary>
    /// How scroll containers and the document are laid out: <c>ScrollbarMode.Classic</c> (the default) gives a box with <c>overflow: scroll</c>, or
    /// <c>overflow: auto</c> and content beyond its box, a 15 px scrollbar that narrows its content, and does the same for the document: the layout Chrome gives
    /// a page with classic scrollbars (Linux, Windows), which is what the same components get in a browser there. A box that does not overflow keeps its full width.
    /// <c>ScrollbarMode.Hidden</c> reserves no space and draws no bars, as a browser with overlay scrollbars lays out (macOS); an element can also opt out
    /// with <c>scrollbar-width: none</c>.
    /// </summary>
    public OneRender.Layout.ScrollbarMode Scrollbars { get; init; } = OneRender.Layout.ScrollbarMode.Classic;

    /// <summary>
    /// The scrollbar layout used instead of <see cref="Scrollbars"/> on a phone or tablet (Android, iOS). The default is <c>ScrollbarMode.Hidden</c>: a
    /// finger scrolls, and a 15 px desktop bar would only take space from the content, as it would not in a mobile browser.
    /// </summary>
    public OneRender.Layout.ScrollbarMode TouchScrollbars { get; init; } = OneRender.Layout.ScrollbarMode.Hidden;

    /// <summary>
    /// The look unstyled form controls take (HTML Standard §15.5): <c>FormTheme.Desktop</c>, <c>Android</c> (Chrome for Android: dates and times are plain
    /// fields with a chevron that open the system picker) or <c>Ios</c> (Safari on iOS). Null, the default, picks the running platform's own: Android and iOS get
    /// theirs, every other system gets <c>Desktop</c>. A page's own styles and <c>appearance: none</c> win over any of them.
    /// </summary>
    public OneRender.Forms.FormTheme? FormTheme { get; init; }

    /// <summary>
    /// How long a page can stay unchanged before it gives back the memory it keeps only to make the next change fast (the spare layout, the painter's
    /// working arrays, the hit-test index), and also the delay's off switch: <see cref="TimeSpan.Zero"/> never trims, neither after a wait nor when the
    /// window is hidden. The default is five seconds. The first change after a trim lays out and paints the whole page again, which a page of tens of
    /// thousands of elements takes a noticeable fraction of a second to do; a small page does not notice. The trim runs inside the loop's normal
    /// wake-up, so an idle app still sleeps until the operating system wakes it. A window that is minimized or hidden (on a phone or tablet, in the
    /// background) trims at once, and its first frame after it shows again is drawn in full.
    /// </summary>
    public TimeSpan IdleTrim { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How many images a GPU window's swapchain holds: 2 (the default) or 3. An app draws on change, so two are enough, and each one costs about 13 bytes
    /// per window pixel of driver memory (about 12 MB at 1280x800, 50 MB at 4K). Choose 3 when a measurement shows the window waiting for an image
    /// during continuous animation; the driver may still raise the count to its own minimum. Read when a window's swapchain is created. Ignored by
    /// the CPU presenter. Throws <see cref="ArgumentOutOfRangeException"/> from the window's first GPU frame for any other value.
    /// </summary>
    public int GpuSwapchainImages { get; init; } = 2;

    /// <summary>
    /// Whether text fields and editing hosts are spell checked, and in which language. The default, <see cref="SpellcheckSetting.On"/>, checks in the
    /// language of the element's <c>lang</c>, else the user's, with the system's spell checker (Hunspell dictionaries on Linux), marks misspelled words
    /// and offers suggestions, Add to dictionary and Ignore in the edit menu. A page opts a field out with <c>spellcheck="false"</c>. When the system
    /// has no checker or dictionary nothing is marked and <see cref="AppHost.SpellcheckStatus"/> says why. In a browser the browser checks, and the
    /// <c>spellcheck</c> attribute passes through to it.
    /// </summary>
    public SpellcheckSetting Spellcheck { get; init; } = SpellcheckSetting.On;

    /// <summary>
    /// Whether a right click, the Menu key and Shift+F10 open the built-in edit menu (Undo, Redo, Cut, Copy, Paste, Delete, Select All in a text field or
    /// editing host; Copy and Select All over selected text). Default true. A page turns it off for one element by cancelling that element's
    /// <c>contextmenu</c> event (<c>preventDefault</c>), as in a browser, and an app can draw its own menu from the event. On Windows and macOS the menu
    /// is the system's own; elsewhere it is a popup the app draws.
    /// </summary>
    public bool DefaultContextMenu { get; init; } = true;

    /// <summary>
    /// Whether Tab pressed on the last focusable element moves focus to the first, and Shift+Tab on the first to the last. The default is true: an
    /// application window has no browser toolbar for focus to move out to, so it cycles within the window, as native toolkits' windows do. When false,
    /// focus is cleared after the last element going forward and before the first going backward, so a host that has controls of its own can take it from there.
    /// </summary>
    public bool WrapTabNavigation { get; init; } = true;

    /// <summary>
    /// The colour scheme the app's windows start with: <see cref="ColorSchemePreference.System"/> (the default) follows the operating system's light or dark
    /// setting, <c>Light</c> or <c>Dark</c> fixes it. Changed later with <see cref="AppHost.ColorScheme"/>.
    /// </summary>
    public ColorSchemePreference ColorScheme { get; init; } = ColorSchemePreference.System;

    /// <summary>
    /// Whether the operating system's text size scales pages (Android's font size, iOS's Dynamic Type, Windows' Text size, the desktop's text scaling on
    /// GNOME and KDE). Default true: a page is laid out at the system's text scale times the display scale, so lengths in the page grow with it as a mobile
    /// browser's text zoom does. Set false for an app that has its own size setting, or per window with <see cref="AppWindow.FollowTextScale"/>.
    /// </summary>
    public bool FollowTextScale { get; init; } = true;

    /// <summary>
    /// The page zoom the app's windows start with: 1 is 100%, from 0.25 to 5. Zoom is the person's to change while the app runs (<see cref="AppWindow.Zoom"/>,
    /// the browser-style shortcuts), and it scales the page like the display's scale does. Default 1. A window's own <see cref="AppWindowOptions.Zoom"/> wins.
    /// </summary>
    public double Zoom { get; init; } = 1;

    /// <summary>
    /// Whether Ctrl and +, -, 0 (Command on macOS) and Ctrl with the mouse wheel zoom a window, as a browser's do, unless the page handles the key or wheel itself
    /// and cancels it. Default true; set false for an app that has its own zoom. A window's own <see cref="AppWindowOptions.ZoomShortcuts"/> wins.
    /// </summary>
    public bool ZoomShortcuts { get; init; } = true;

    /// <summary>
    /// Whether Ctrl and P (Command and P on macOS) print a window's page, unless the page handles the key itself and cancels it. Default true; set false for an app that
    /// prints from its own menu or button with <see cref="AppWindow.PrintAsync"/>. A window's own <see cref="AppWindowOptions.PrintShortcut"/> wins.
    /// </summary>
    public bool PrintShortcut { get; init; } = true;

    /// <summary>
    /// Whether Ctrl and F (Command and F on macOS) open the find bar of a window, as a browser's does, unless the page handles the key itself and cancels it. Default true; set
    /// false for an app that has its own search. The window's <see cref="AppWindow.OpenFind"/> works either way. A window's own <see cref="AppWindowOptions.FindShortcut"/> wins.
    /// </summary>
    public bool FindShortcut { get; init; } = true;

    /// <summary>
    /// The colour of the status bar's icons and text on a phone or tablet. <c>Auto</c> (the default) follows the page: light icons over a dark colour at
    /// the top edge, dark icons over a light one, chosen again whenever the page changes (a theme switch included). <c>LightContent</c> or
    /// <c>DarkContent</c> fixes it. Desktop windows ignore it.
    /// </summary>
    public SystemBarStyle SystemBarStyle { get; init; } = SystemBarStyle.Auto;

    /// <summary>
    /// Whether a page on a phone or tablet lays out inside the safe area (<c>Auto</c>, the default) or under the system bars (<c>Cover</c>), for a page
    /// that has no <c>&lt;meta name="viewport" content="viewport-fit=cover"&gt;</c> of its own: that tag, when the document has one, decides. See <see cref="OneApp.ViewportFit"/>.
    /// </summary>
    public ViewportFit ViewportFit { get; init; } = ViewportFit.Auto;

    /// <summary>
    /// Where a development build listens for tools driving the app over MCP (see <c>docs/harness.md</c>): <c>unix:PATH</c>,
    /// <c>unix:auto</c> (a socket in a private per-user folder), or <c>tcp:PORT</c> (loopback only, with a token; port 0 picks one).
    /// Null reads the <c>ONEAPP_HARNESS</c> environment variable, and with neither set nothing listens. A build with the harness switched off (the default
    /// for Release; the <c>OneAppHarness</c> MSBuild property) ignores the setting and never listens.
    /// </summary>
    public string? Harness { get; init; }

    /// <summary>
    /// Settings for <see cref="AppHost.Updater"/>, over what the build wrote into the app (<c>OneAppUpdateUrl</c>, <c>OneAppUpdateKey</c>). Null with no
    /// update address in the build means the app has no updater.
    /// </summary>
    public Update.AppUpdaterOptions? Updates { get; init; }

    /// <summary>
    /// Development trace: a comma-separated list of <c>input</c>, <c>autofill</c> or <c>all</c>. Each named area writes one line per event to standard error
    /// (on Android that is logcat, tag <c>oneplatform</c>): the input events a window takes and the focus changes, or the form and the fill traffic with the
    /// system's autofill. Null reads the <c>ONEAPP_TRACE</c> environment variable, and with neither set nothing is written. Text typed by the person is never
    /// written, only the kind of event and its position.
    /// </summary>
    public string? Trace { get; init; }

    /// <summary>
    /// The application id: reverse-DNS such as <c>org.example.Notes</c>. It is the window's app id (which the window system matches to the app's
    /// <c>.desktop</c> file for its icon and grouping) and, with <see cref="SingleInstance"/>, the app's name on the session bus. Default <c>"oneapp"</c>.
    /// </summary>
    public string AppId { get; init; } = "oneapp";

    /// <summary>Who draws the main window's frame. Default: the window system where it can, otherwise the platform layer.</summary>
    public DecorationPreference Decorations { get; init; } = DecorationPreference.Auto;

    /// <summary>Smallest width in logical units (like CSS pixels) the user can resize the main window to; 0 for no limit.</summary>
    public int MinWidth { get; init; }

    /// <summary>Smallest height in logical units (like CSS pixels) the user can resize the main window to; 0 for no limit.</summary>
    public int MinHeight { get; init; }

    /// <summary>Largest width in logical units (like CSS pixels) the user can resize the main window to; 0 for no limit.</summary>
    public int MaxWidth { get; init; }

    /// <summary>Largest height in logical units (like CSS pixels) the user can resize the main window to; 0 for no limit.</summary>
    public int MaxHeight { get; init; }

    /// <summary>Whether the user can resize the main window. Default true.</summary>
    public bool Resizable { get; init; } = true;

    /// <summary>Gives the main window no frame; the page draws its own title bar and marks it with <c>--app-region: drag</c>. See <see cref="AppWindowOptions.Frameless"/>.</summary>
    public bool Frameless { get; init; }

    /// <summary>Makes the main window see-through where the page paints no background. See <see cref="AppWindowOptions.Transparent"/>.</summary>
    public bool Transparent { get; init; }

    /// <summary>
    /// The URL schemes that open this app (<c>myapp</c> for <c>myapp:open?id=3</c>), lower case without the colon. Links with these schemes on the
    /// command line, handed over by a second launch, or delivered by the system reach <see cref="AppHost.UrlOpened"/>. The system sends them to the app
    /// only where they are declared: <c>oneapp install</c> and the packages write the declaration from the project's <c>OneAppUrlScheme</c> items,
    /// and <see cref="AppHost.RegisterUrlSchemes"/> does it for a program run in place. Web, file and mail schemes are refused. A link with any other scheme than these, however it arrives,
    /// is dropped, except a web link delivered by Android (see <see cref="AppHost.UrlOpened"/>).
    /// </summary>
    public IReadOnlyList<string> UrlSchemes { get; init; } = [];

    /// <summary>
    /// The file types the app opens, for <see cref="AppHost.RegisterDocumentTypes"/> when a program is run in place. An installed app gets the same
    /// declaration from its package, written from the project's <c>OneAppDocumentType</c> items (<c>oneapp install</c>, <c>oneapp package</c>); the
    /// packages need no code. Setting this does not by itself turn on <see cref="OpenDocuments"/>.
    /// </summary>
    public IReadOnlyList<DocumentType> DocumentTypes { get; init; } = [];

    /// <summary>
    /// Whether launch arguments that name existing files, and files a second launch hands over, become <see cref="AppHost.DocumentOpened"/> events.
    /// Off by default so an ordinary argument that happens to be a file name is not taken for a document. Documents the system delivers to a running
    /// app (macOS, iOS, Android) always arrive.
    /// </summary>
    public bool OpenDocuments { get; init; }

    /// <summary>How the main window starts: normal, maximized or fullscreen. See <see cref="AppWindowOptions.State"/>.</summary>
    public WindowState WindowState { get; init; }

    /// <summary>Remembers the main window's place, size and state between runs. See <see cref="AppWindowOptions.RememberPlacement"/>.</summary>
    public bool RememberPlacement { get; init; }

    /// <summary>The folder the app keeps its per-user state in, such as remembered window places. Default: the app's folder (<see cref="AppId"/>) under the user's local application data.</summary>
    public string? StateDirectory { get; init; }

    /// <summary>
    /// The app's router. With one, the system's ways back (the phone back gesture, the mouse's back button, Alt+Left) go to it, and links that open
    /// the app go to <see cref="OneApp.Navigation.Router.Open"/>. See <see cref="AppHost.Router"/>.
    /// </summary>
    public OneApp.Navigation.Router? Router { get; init; }

    /// <summary>
    /// Writes a crash report, a plain text file with the exception and the system, when an exception ends the process (see <see cref="AppHost.UnhandledException"/>). Default true.
    /// Reports stay on this machine; nothing is sent anywhere.
    /// </summary>
    public bool CrashReports { get; init; } = true;

    /// <summary>The folder crash reports go to. Default: <c>crashes</c> inside the state folder (<see cref="StateDirectory"/>).</summary>
    public string? CrashReportDirectory { get; init; }

    /// <summary>Asks for the main window to be kept above ordinary windows once it is shown; see <see cref="AppWindow.KeepAbove"/>.</summary>
    public bool KeepAbove { get; init; }

    /// <summary>When the app ends. Default: when its last main window closes.</summary>
    public ExitPolicy Exit { get; init; } = ExitPolicy.LastMainWindowClosed;

    /// <summary>
    /// Allows one running copy of the app per login session (needs <see cref="AppId"/> to be a valid bus name). Start it with
    /// <see cref="AppHost.CreateOrActivate"/>: a second launch hands its arguments to the first and gets no host. Ignored on a phone, where the system
    /// already keeps one copy of an app.
    /// </summary>
    public bool SingleInstance { get; init; }

    /// <summary>
    /// When a second launch hands over to a single-instance app, bring its main window to the front, un-minimized and focused, with the
    /// activation token the launcher gave that launch, before <see cref="AppHost.Activated"/> is raised. Set false to leave the window alone
    /// and decide in the handler. Default true.
    /// </summary>
    public bool ActivateOnSecondLaunch { get; init; } = true;

    /// <summary>
    /// When a click on the Dock icon (macOS) finds the app running with no window on screen, show the window that was hidden last, as Mac apps do.
    /// Set false for a menu-bar app that decides in <see cref="AppHost.Reopened"/>. Default true.
    /// </summary>
    public bool ShowWindowOnReopen { get; init; } = true;

    /// <summary>
    /// Whether the app's windows are offered to assistive technology such as screen readers (on Linux through the AT-SPI accessibility bus, on macOS through NSAccessibility, which only builds anything once a client asks).
    /// The default, <see cref="AccessibilityMode.Auto"/>, does it when the desktop asks for assistive technology and costs nothing otherwise.
    /// </summary>
    public AccessibilityMode Accessibility { get; init; } = AccessibilityMode.Auto;

    /// <summary>
    /// Whether <see cref="AppHost.Shell"/> uses the real desktop or stand-ins a test drives through the harness (notifications recorded, tray menu
    /// listed, file dialogs answered by a verb). The default, <see cref="DesktopServicesMode.Auto"/>, uses stand-ins when the window backend is headless,
    /// so a headless run never reaches the desktop it was started from. See <c>docs/shell.md</c>.
    /// </summary>
    public DesktopServicesMode DesktopServices { get; init; } = DesktopServicesMode.Auto;

    /// <summary>
    /// Push notifications on a phone: what Android needs to register (the sender id; iOS needs nothing here). Setting it, even to an empty
    /// <see cref="OnePlatform.Shell.PushConfiguration"/>, opens the push service when the app starts, so the tap that started the app reaches
    /// <see cref="AppShell.PushOpened"/>. Null (the default) opens it on the first <see cref="AppShell.RegisterForPushAsync"/>. See <c>docs/push.md</c>.
    /// </summary>
    public OnePlatform.Shell.PushConfiguration? Push { get; init; }

    /// <summary>
    /// Whether following a link to an <c>http</c>, <c>https</c>, <c>mailto</c> or <c>tel</c> address opens it in the system's handler when no
    /// <see cref="AppWindow.LinkActivated"/> handler took the link. Default true. Set it to false for an app that handles every link itself.
    /// </summary>
    public bool OpenLinks { get; init; } = true;

    /// <summary>
    /// Whether the app keeps a history of the links its windows followed, so <c>a:visited</c> rules paint (<see cref="AppHost.VisitedLinks"/>).
    /// Default false: a history is a privacy choice the app makes. See <see cref="VisitedLinks"/> for what it exposes to pages.
    /// </summary>
    public bool TrackVisitedLinks { get; init; }

    /// <summary>
    /// Opens addresses instead of the system's handler, for <see cref="AppHost.OpenUrl"/> and followed links: an app that shows addresses in its own
    /// window, or a test that records them. It gets the absolute address on the UI thread. Null (the default) uses the system's handler.
    /// </summary>
    public Action<string>? UrlOpener { get; init; }

    // For tests: the session bus to find the accessibility bus on, instead of the one the environment names.
    internal string? SessionBusAddress { get; init; }
}

/// <summary>When an <see cref="AppHost"/> ends.</summary>
public enum ExitPolicy : byte
{
    /// <summary>When the last main window closes, or <see cref="AppHost.Quit"/> is called. Dialogs, overlays and popups do not keep the app alive.</summary>
    LastMainWindowClosed,

    /// <summary>Only when <see cref="AppHost.Quit"/> is called or the window system asks the app to quit: a tray app keeps running with no window.</summary>
    Never,
}
