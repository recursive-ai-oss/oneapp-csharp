using System.Collections.Concurrent;
using System.Diagnostics;
using OneApp.Rendering;
using OneRender.Painting;
using OnePlatform;
using OnePlatform.DBus;
using OnePlatform.Shell;
using RecursiveAI.OneGpu;
using EventKind = OnePlatform.PlatformEventKind;

namespace OneApp;

/// <summary>
/// An app: its windows, each showing one HTML page, and the services around them (menus, tray, notifications, dialogs). It is a retained app loop: <see cref="Step"/> sleeps in the operating system until an event arrives or a page asks for a frame (a CSS transition is
/// running, the text caret is about to blink), feeds each window's input to its page, and draws and presents a frame only for a window whose page
/// changed. An app nobody touches uses no CPU.
/// </summary>
/// <remarks>
/// All members must be called on the thread that created the host (the UI thread), except <see cref="Post"/>. 
/// </remarks>
public sealed partial class AppHost : IDisposable
{
    // The longest sleep when nothing needs drawing: an hour. Real wake-ups are input and the pages' own timers.
    private const int IdleSleepMilliseconds = 3_600_000;

    private readonly AppOptions _options;
    private readonly PlatformApp _app;
    private readonly PageDrawer _drawer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly ConcurrentQueue<Action> _posted = new();
    private readonly List<AppWindow> _windows = [];
    private readonly Dictionary<int, AppWindow> _byId = [];
    private readonly SingleInstance? _single;
    private Accessibility.AtspiBridge? _a11y;
    private Accessibility.PlatformAccessibility? _ax;
    private Action? _releaseLocal;
    private GpuDevice? _device;
    private PresenterReason _presenterReason;
    private string? _presenterDetail;
    private DBusConnection? _bus;
    private AppShell? _shell;
    private MenuPopup? _menu;
    private readonly SpellingService _spelling;

    internal MenuPopup? OpenMenuPopup => _menu is { IsOpen: true } ? _menu : null;
    private AppWindow? _first;
    private bool _quit;
    private bool _disposed;
    private HostSynchronizationContext? _context;
    private readonly int _uiThreadId = Environment.CurrentManagedThreadId;

    private AppHost(AppOptions options, DBusConnection? bus, SingleInstance? single)
    {
        _options = options;
        // A PDF saved on Android hashes and draws random bytes through the system's providers, not the class library's (see PlatformPdfCrypto).
        Internal.PlatformPdfCrypto.InstallIfNeeded();
        VisitedLinks = new VisitedLinks(options.TrackVisitedLinks);
        VisitedLinks.Changed += () =>
        {
            foreach (var w in _windows.ToArray())
            {
                w.RefreshVisited();
            }
        };
        _spelling = new SpellingService(options.Spellcheck);
        _spelling.WordsChanged += () =>
        {
            foreach (var w in _windows.ToArray())
            {
                w.InvalidateSpelling();
            }
        };
        _spelling.StatusChanged += s => SpellcheckStatusChanged?.Invoke(s);
        AppTrace.Configure(options.Trace);
        _colorScheme = options.ColorScheme;
        Icon = AppIcon.Load(options);
        _bus = bus;
        if (bus is not null)
        {
            DeclarePortalApp(bus, options);
        }

        _single = single;
        var backend = options.Backend;
        OverrideBackend(ref backend);
        // A tool that asks for the headless backend (`oneapp run --headless`, ONEAPP_BACKEND) wants no GPU either, whatever the program's options say.
        var toolWantsHeadless = backend == PlatformBackendKind.Headless && options.Backend != PlatformBackendKind.Headless;
        _app = PlatformApp.Create(new PlatformOptions { Backend = backend, DisplayName = options.DisplayName, EnableGamepadDevices = false, TouchEmulatesPointer = false, UrlSchemes = [.. options.UrlSchemes.Where(OnePlatform.Shell.UrlSchemes.IsValidScheme)], OpenDocuments = options.OpenDocuments });
        // Windows runs its own loop while a window is moved, sized or its system menu is open. Without this turn nothing of ours would run for
        // that whole time: the harness would not answer, timers would stop, and the page would not follow a live resize.
        _app.ModalLoopTick = ModalTurn;
        if (options.Backend == PlatformBackendKind.Auto && backend == PlatformBackendKind.Auto && _app.Backend == PlatformBackendKind.Headless
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ONEPLATFORM_BACKEND")))
        {
            // Auto settled on headless because nothing else was reachable: say so once, or the program just seems to hang with no window.
            Console.Error.WriteLine(NoDisplayMessage);
        }

        if (SynchronizationContext.Current is null)
        {
            // Awaits begun on this thread come back to it (see HostSynchronizationContext).
            _context = new HostSynchronizationContext(this);
            SynchronizationContext.SetSynchronizationContext(_context);
        }

        WatchExceptions();
        try
        {
            if (PresenterStatus.ForcedReason(options.UseGpu && !toolWantsHeadless, Environment.GetEnvironmentVariable(PresenterStatus.EnvironmentVariable)) is { } forced)
            {
                _presenterReason = forced;
            }
            else
            {
                try
                {
                    _device = GpuDevices.Create(options.Title);
                }
                catch (Exception ex) when (ex is GpuException or DllNotFoundException or EntryPointNotFoundException)
                {
                    // No driver (a virtual machine, a remote session): windows that can show CPU pixels draw with the rasterizer instead.
                    GpuUnavailable = ex.Message;
                    _presenterReason = PresenterReason.NoGpuDevice;
                    _presenterDetail = ex.Message;
                }
            }

            _drawer = new PageDrawer(_device, options.Fonts, SystemFontsFor(options));
            _drawer.Media = Media = new Media.AppMediaHost(Post);
            _drawer.Images.Loader.Configure(Post, () =>
            {
                // A picture fetched in the background arrived (or failed): every window that shows pages asks for its pictures again.
                foreach (var w in _windows.ToArray())
                {
                    w.ImagesArrived();
                }
            });
            _first = OpenWindow(FirstWindow(options));
            if (_device is null)
            {
                _first.RequireCpuPresenter();
            }

            AttachHarness(options);
            AttachHotReload();
            if (Accessibility.PlatformAccessibility.UsesPlatformBridge(RunningOn.Phone))
            {
                // The system's own accessibility service (NSAccessibility, UI Automation, UIAccessibility, Android's node provider) pulls from each
                // window's provider; nothing is built until a client asks.
                _ax = new Accessibility.PlatformAccessibility(this, options.Accessibility, options.DisplayName ?? options.Title);
                _ax.StatusChanged += s => AccessibilityStatusChanged?.Invoke(s);
                foreach (var w in _windows)
                {
                    _ax.Attach(w);
                }
            }
            else
            {
                // Linux desktops: AT-SPI on the session bus.
                _a11y = Accessibility.AtspiBridge.Start(this, options.Accessibility, options.DisplayName ?? options.Title, options.SessionBusAddress);
                _a11y.StatusChanged += s => AccessibilityStatusChanged?.Invoke(s);
            }

            // A notification the user tapped while the app was not running reaches the app once its phone services are open, so they open with the host.
            if (RunningOn.Phone && options.DesktopServices != DesktopServicesMode.Simulated)
            {
                Post(Shell.OpenPhoneServices);
            }
        }
        catch
        {
            StopWatchingExceptions();
            foreach (var w in _windows.ToArray())
            {
                w.ReleaseGpu();
            }

            _drawer?.Dispose();
            _device?.Dispose();
            _app.Dispose();
            throw;
        }
    }

    /// <summary>What a program prints, once, when the backend was left on automatic and no window system could be reached.</summary>
    internal const string NoDisplayMessage = "OneApp: no display found, running headless: no window will open. "
        + "Run it from a desktop session (on Linux a Wayland or X11 session: WAYLAND_DISPLAY or DISPLAY set), or drive it without a window with `dotnet oneapp run . --headless`.";

    /// <summary>
    /// The form-control look of the platform the app runs on: Chrome for Android draws date and time fields differently from a desktop's. Safari's look
    /// is the iOS theme; every other system keeps the desktop look.
    /// </summary>
    private static OneRender.Forms.FormTheme PlatformFormTheme =>
        OnePlatform.RunningOn.Android ? OneRender.Forms.FormTheme.Android
        : OnePlatform.RunningOn.IOS ? OneRender.Forms.FormTheme.Ios : OneRender.Forms.FormTheme.Desktop;

    private static SystemFontIndex? SystemFontsFor(AppOptions options)
    {
        if (!options.SystemFonts || string.Equals(Environment.GetEnvironmentVariable("ONEAPP_SYSTEM_FONTS"), "off", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return options.SystemFontFolders is { } folders ? new SystemFontIndex(folders) : SystemFontIndex.ForThisPlatform();
    }

    private static AppWindowOptions FirstWindow(AppOptions options)
    {
        var first = options.Root is { } root ? new AppWindowOptions(root) : new AppWindowOptions(options.Html);
        return first.With(options);
    }

    /// <summary>Opens the app's first window.</summary>
    /// <param name="options">What to show.</param>
    /// <returns>The running host; dispose it to close the windows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><see cref="AppOptions.SingleInstance"/> is set: start such an app with <see cref="CreateOrActivate"/>.</exception>
    /// <exception cref="PlatformException">The window system refused.</exception>
    /// <exception cref="PresenterUnavailableException">The GPU is not used and the window cannot show CPU pixels either (see <see cref="PresenterStatus"/>).</exception>
    public static AppHost Create(AppOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Update.UpdateHelper.RunIfRequested();
        WaitForPredecessor();
        if (options.SingleInstance)
        {
            throw new InvalidOperationException("AppOptions.SingleInstance is set; start the app with AppHost.CreateOrActivate so a second launch can hand over to the first.");
        }

        return new AppHost(options, null, null);
    }

    /// <summary>
    /// Starts the app, or, when <see cref="AppOptions.SingleInstance"/> is set and a copy is already running in this login session, hands this
    /// launch's arguments to that copy (it raises <see cref="Activated"/>) and returns null: the process should then exit.
    /// </summary>
    /// <param name="options">What to show.</param>
    /// <param name="arguments">This launch's command-line arguments, passed to the running copy when there is one.</param>
    /// <returns>The running host, or null when another instance took over.</returns>
    /// <remarks>On Linux without a D-Bus session bus (a bare X session, a container) the copies find each other through a private Unix socket, as on macOS and Windows.</remarks>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="DBusException">The bus refused, or the hand-over failed.</exception>
    /// <exception cref="PlatformException">The window system refused.</exception>
    /// <exception cref="PresenterUnavailableException">The GPU is not used and the window cannot show CPU pixels either (see <see cref="PresenterStatus"/>).</exception>
    public static AppHost? CreateOrActivate(AppOptions options, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(arguments);
        Update.UpdateHelper.RunIfRequested();
        WaitForPredecessor();
        if (!options.SingleInstance || OnePlatform.RunningOn.Phone)
        {
            // A phone runs one copy of an app by itself (the system hands a second launch to the running activity). The desktop mechanisms below hash
            // the app id with System.Security.Cryptography, which has no backing library in an Android app and aborts the process.
            return WithLaunch(new AppHost(options, null, null), arguments);
        }

        if (OperatingSystem.IsMacOS() || OperatingSystem.IsWindows())
        {
            return CreateOrActivateLocal(options, arguments);
        }

        if (WantsStandIns(options))
        {
            // On Linux a headless run is a test of the app, never a second copy of one on the desktop it was started from: it is the only instance and
            // needs no bus, so the same program runs headless and on a desktop.
            return WithLaunch(new AppHost(options, null, null), arguments);
        }

        // The activation handler runs on the UI thread through the connection's dispatcher, which needs the host that does not exist yet:
        // the queue below holds work until the host's loop runs it.
        var pending = new ConcurrentQueue<Action>();
        AppHost? host = null;
        DBusConnection bus;
        try
        {
            bus = DBusConnection.ConnectSession(a => { if (host is { } h) { h.Post(a); } else { pending.Enqueue(a); } });
        }
        catch (DBusException ex) when (ex is not DBusServiceUnavailableException)
        {
            // A bare X session or a container has no bus: one copy per user still works through the private socket macOS and Windows use.
            return CreateOrActivateLocal(options, arguments);
        }
        SingleInstance single;
        try
        {
            single = SingleInstance.Acquire(bus, options.AppId, arguments, r =>
            {
                if (host is { } h)
                {
                    h.HandleActivation(r);
                }
            });
        }
        catch
        {
            bus.Dispose();
            throw;
        }

        if (!single.IsPrimary)
        {
            single.Dispose();
            bus.Dispose();
            return null;
        }

        try
        {
            host = new AppHost(options, bus, single);
        }
        catch
        {
            single.Dispose();
            bus.Dispose();
            throw;
        }

        while (pending.TryDequeue(out var work))
        {
            host.Post(work);
        }

        WithLaunch(host, arguments);

        return host;
    }

    // Without a session bus (macOS) the running copy listens on a private Unix socket; a later launch's arguments arrive there.
    private static AppHost? CreateOrActivateLocal(AppOptions options, IReadOnlyList<string> arguments)
    {
        var pending = new ConcurrentQueue<ActivationRequest>();
        AppHost? host = null;
        var local = LocalSingleInstance.Acquire(options.AppId, arguments, request =>
        {
            if (host is { } h)
            {
                h.Post(() => h.HandleActivation(request));
            }
            else
            {
                pending.Enqueue(request);
            }
        });

        if (!local.IsPrimary)
        {
            local.Dispose();
            return null;
        }

        try
        {
            host = new AppHost(options, null, null) { _releaseLocal = local.Dispose };
        }
        catch
        {
            local.Dispose();
            throw;
        }

        while (pending.TryDequeue(out var queued))
        {
            var request = queued;
            host.Post(() => host.HandleActivation(request));
        }

        WithLaunch(host, arguments);

        return host;
    }

    /// <summary>The platform connection: the injector for synthetic input and the clipboard.</summary>
    public PlatformApp Platform => _app;

    /// <summary>The app's first window. It stays valid after it is closed (check <see cref="AppWindow.IsClosed"/>).</summary>
    public AppWindow MainWindow => _first!;

    /// <summary>The first window's operating-system window.</summary>
    public Window Window => _first!.Window;

    /// <summary>The open windows, oldest first. Menu popups are included while they are open.</summary>
    public IReadOnlyList<AppWindow> Windows => _windows;

    /// <summary>The first window's page, or null until the first <see cref="Step"/> (or capture) has laid it out.</summary>
    public OneRender.Interaction.InteractivePage? Page => _first!.Page;

    /// <summary>Why the GPU is not used (no device could be made), or null.</summary>
    public string? GpuUnavailable { get; private set; }

    /// <summary>How the first window is presented (GPU or CPU) and why it is not on the GPU. See <see cref="AppWindow.Presenter"/> for other windows.</summary>
    public PresenterStatus Presenter => DefaultWindow.Presenter;

    /// <summary>True once the app should end: <see cref="Quit"/> was called, the window system asked to quit, or (by default) the last main window closed.</summary>
    public bool IsClosed => _quit || _disposed || (_options.Exit == ExitPolicy.LastMainWindowClosed && !_windows.Exists(w => w.IsMain && !w.IsClosed));

    /// <summary>How many frames were presented to the first window.</summary>
    public int PresentedFrames => _first!.PresentedFrames;

    /// <summary>How many times the first window's page was laid out and painted again after a change (the first layout counts).</summary>
    public int PageCreations => _first!.PageCreations;

    /// <summary>
    /// Raised on the UI thread when a second launch of a single-instance app handed over to this one (see <see cref="CreateOrActivate"/>),
    /// after the host has tried to bring the main window to the front (see <see cref="AppOptions.ActivateOnSecondLaunch"/>). The handler
    /// decides what else to do with the launch's arguments: open a file, show another window, post a notification.
    /// </summary>
    public event Action<ActivationRequest>? Activated;

    /// <summary>
    /// Raised on the UI thread, after the host has tried to bring the main window to the front (see <see cref="AppOptions.ActivateOnSecondLaunch"/>),
    /// when a second launch of a single-instance app handed over to this one, on every desktop. The arguments are that launch's command line.
    /// <see cref="Activated"/> carries the same launch on Linux, with the activation details the session bus delivers.
    /// </summary>
    public event Action<IReadOnlyList<string>>? LaunchedAgain;

    /// <summary>
    /// Raised on the UI thread, just before <see cref="Activated"/>, when the window system could not bring the main window forward for a
    /// second launch (for example a Wayland compositor without <c>xdg_activation_v1</c>, whose <see cref="ActivationUnavailableException.Requirement"/>
    /// names it). <see cref="Activated"/> is still raised.
    /// </summary>
    public event Action<PlatformException>? ActivationFailed;

    /// <summary>
    /// The history of followed links that <c>:visited</c> rules paint from, shared by every window. It records only when
    /// <see cref="AppOptions.TrackVisitedLinks"/> is set; the app can fill it, read it and clear it.
    /// </summary>
    public VisitedLinks VisitedLinks { get; }

    /// <summary>
    /// Raised on the UI thread when a link in any window is followed, after that window's <see cref="AppWindow.LinkActivated"/>. See
    /// <see cref="LinkActivation"/> for what the default does and how to take the link over.
    /// </summary>
    public event Action<LinkActivation>? LinkActivated;

    /// <summary>
    /// Raised on the UI thread when opening the address of a followed link failed (nothing on the desktop opens addresses, the portal did not
    /// answer, or the person dismissed the program chooser of a <c>file</c> address). The arguments are the address and the exception <see cref="OpenUrl"/> threw. Without a handler the failure is dropped, as a browser
    /// drops a link that nothing handles.
    /// </summary>
    public event Action<string, Exception>? LinkOpenFailed;

    /// <summary>
    /// Opens an address in the system's handler: the default browser for <c>http</c> and <c>https</c>, the mail program for <c>mailto</c>, the
    /// dialer for <c>tel</c> (Linux: the XDG OpenURI portal; Windows: <c>ShellExecute</c>; macOS: <c>NSWorkspace</c>; Android and iOS: the
    /// system's open-URL call). It returns once the request was handed over. With <see cref="AppOptions.UrlOpener"/> that opener gets the address
    /// instead; a headless app on stand-ins (<see cref="AppOptions.DesktopServices"/>) records it for the harness's <c>opened_urls</c> verb.
    /// </summary>
    /// <param name="url">An absolute <c>http</c>, <c>https</c>, <c>mailto</c>, <c>tel</c> or <c>file</c> address. A <c>file</c> address names a local file or folder (no host, or <c>localhost</c>) and is opened like <see cref="AppShell.OpenPathAsync"/>; since that finishes later, a failure of the system to open it, or a person dismissing its program chooser (an <see cref="OperationCanceledException"/>), goes to <see cref="LinkOpenFailed"/>. Page links never reach this path with a <c>file</c> address: a page cannot make the app open local files.</param>
    /// <exception cref="ArgumentException"><paramref name="url"/> is not such an address, or a <c>file</c> address names another host.</exception>
    /// <exception cref="FileNotFoundException">A <c>file</c> address names a file or folder that does not exist.</exception>
    /// <exception cref="MobileCapabilityException">This backend has no handler to give the address to (a headless or browser backend without stand-ins).</exception>
    /// <exception cref="ShellUnavailableException">On a desktop, the portal or application that opens addresses is missing or does not answer.</exception>
    /// <remarks>Call it on the UI thread.</remarks>
    public void OpenUrl(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (_options.UrlOpener is { } opener)
        {
            var address = CheckedAddress(url);
            _openedUrls.Add(address);
            opener(address);
        }
        else if (Uri.TryCreate(url, UriKind.Absolute, out var local) && local.Scheme == "file")
        {
            OpenFileUrl(url, local);
        }
        else if (Shell.IsSimulated)
        {
            _openedUrls.Add(CheckedAddress(url));
        }
        else
        {
            _app.OpenUrl(url);
        }
    }

    // A file address goes to the system's file opener, the same path as AppShell.OpenPathAsync. Only an explicit call gets here; OpenLink refuses it first.
    private void OpenFileUrl(string url, Uri uri)
    {
        if (!uri.IsFile || uri.Host.Length > 0 && !uri.IsLoopback)
        {
            throw new ArgumentException("A file address must name a local path (no host, or localhost).", nameof(url));
        }

        var path = uri.LocalPath;
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            throw new FileNotFoundException("There is no file or folder at this address.", path);
        }

        ReportFileOpen(url, Shell.OpenPathAsync(path));
    }

    // A chooser the person dismissed ends the open as a cancellation and a missing opener as ShellUnavailableException; neither is thrown into the
    // caller, which has long returned, so both reach LinkOpenFailed.
    internal void ReportFileOpen(string url, Task opening) =>
        opening.ContinueWith(
            t => Post(() => LinkOpenFailed?.Invoke(url, t.Exception?.InnerException ?? t.Exception ?? (Exception)new OperationCanceledException("The open was dismissed or canceled."))),
            CancellationToken.None, TaskContinuationOptions.NotOnRanToCompletion, TaskScheduler.Default);

    private readonly List<string> _openedUrls = [];

    /// <summary>The addresses handed to <see cref="AppOptions.UrlOpener"/> or recorded on stand-ins, oldest first.</summary>
    internal IReadOnlyList<string> OpenedUrls => _openedUrls;

    internal void ClearOpenedUrls() => _openedUrls.Clear();

    private static string CheckedAddress(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto" or "tel"
            ? uri.AbsoluteUri
            : throw new ArgumentException("The address must be an absolute http, https, mailto or tel URL.", nameof(url));

    internal void RaiseLinkActivated(LinkActivation args) => LinkActivated?.Invoke(args);

    // The default action of a followed link: failures go to LinkOpenFailed, not up through the input handler that found the link.
    internal void OpenLink(string url)
    {
        try
        {
            if (url.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("A page's link cannot open a local file.", nameof(url));
            }

            OpenUrl(url);
        }
        catch (Exception ex) when (ex is ArgumentException or MobileCapabilityException or ShellUnavailableException or PlatformException)
        {
            LinkOpenFailed?.Invoke(url, ex);
        }
    }

    /// <summary>The reason the last second launch could not raise the main window, or null when it could (or none has happened).</summary>
    public PlatformException? LastActivationFailure { get; private set; }

    /// <summary>
    /// Whether the app's windows are visible to assistive technology (screen readers) on the desktop, and when they are not, why. With
    /// <see cref="AccessibilityMode.Auto"/> it moves from <see cref="AccessibilityState.Waiting"/> to <see cref="AccessibilityState.Active"/> when the
    /// desktop asks for assistive technology.
    /// </summary>
    public AccessibilityStatus AccessibilityStatus => _ax?.Status ?? _a11y?.Status ?? new AccessibilityStatus(AccessibilityState.Off, AccessibilityReason.Disabled, "");

    /// <summary>Raised on the UI thread when <see cref="AccessibilityStatus"/> changes. It is also raised once while the host is created, before this event can be subscribed to; read the property for that first value.</summary>
    public event Action<AccessibilityStatus>? AccessibilityStatusChanged;

    /// <summary>
    /// Whether text fields are spell checked, and when they cannot be, why: no spell checker on the system, or no dictionary for the language (on Linux
    /// install a Hunspell dictionary such as <c>hunspell-en-us</c>). Fields are then left unmarked; nothing is thrown. Read on the UI thread.
    /// </summary>
    public SpellcheckStatus SpellcheckStatus => _spelling.Status;

    /// <summary>Raised on the UI thread when <see cref="SpellcheckStatus"/> changes, for instance when the first field that asks finds no dictionary.</summary>
    public event Action<SpellcheckStatus>? SpellcheckStatusChanged;

    internal SpellingService Spelling => _spelling;

    /// <summary>The desktop services: notifications, file dialogs, tray, global hotkeys, screenshots. Created on first use.</summary>
    public AppShell Shell => _shell ??= new AppShell(this);

    private SpeechSynthesis? _speech;

    /// <summary>
    /// Speaking text aloud through the system's speech service, shaped like the Web Speech API's <c>speechSynthesis</c>. The service is reached the
    /// first time a member needs it. UI thread only. See <c>docs/speech.md</c>.
    /// </summary>
    public SpeechSynthesis SpeechSynthesis => _speech ??= new SpeechSynthesis(this);

    /// <summary>The text of an element of the first window by <c>id</c> (or a text control's value), or null when there is none.</summary>
    /// <param name="id">The element's id.</param>
    /// <returns>The text.</returns>
    public string? TextOf(string id) => _first!.TextOf(id);

    /// <summary>The box of an element of the first window by <c>id</c> in device pixels (X, Y, width, height), or null when there is none.</summary>
    /// <param name="id">The element's id.</param>
    /// <returns>The box.</returns>
    public (float X, float Y, float W, float H)? BoundsOf(string id) => _first!.BoundsOf(id);

    // What the platform window is made from. Sizes are logical units (like CSS pixels) unless the window or the app opted out.
    internal static WindowOptions PlatformWindowOptions(AppWindowOptions options, AppOptions app, WindowPlacement? remembered = null) => new()
    {
        Placement = remembered,
        Fullscreen = options.State == WindowState.Fullscreen && remembered is null,
        Title = options.Title ?? app.Title,
        Width = options.Width,
        Height = options.Height,
        Resizable = options.Resizable,
        AppId = options.PlatformAppId ?? app.AppId,
        Decorations = options.Frameless && options.Decorations == DecorationPreference.Auto ? DecorationPreference.None : options.Decorations,
        MinWidth = options.MinWidth,
        MinHeight = options.MinHeight,
        MaxWidth = options.MaxWidth,
        MaxHeight = options.MaxHeight,
        Parent = options.Parent?.Window,
        Overlay = options.Overlay,
        SizeInLogicalUnits = options.SizeInLogicalUnits ?? app.SizeInLogicalUnits,
        Transparent = options.Transparent,
    };

    /// <summary>
    /// Opens another window of the app with its own page: an ordinary window, a dialog of a parent window, or a keep-on-top overlay, by
    /// <paramref name="options"/>.
    /// </summary>
    /// <param name="options">What to show and how the window behaves.</param>
    /// <returns>The window.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">The parent window belongs to another host or is closed.</exception>
    /// <exception cref="OverlayUnavailableException">An overlay was asked for and the window system cannot make one.</exception>
    /// <exception cref="PlatformException">The window system refused.</exception>
    /// <exception cref="PresenterUnavailableException">The GPU is not used and the window cannot show CPU pixels either (see <see cref="PresenterStatus"/>).</exception>
    public AppWindow OpenWindow(AppWindowOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Parent is { } parent && (parent.IsClosed || !_windows.Contains(parent)))
        {
            throw new ArgumentException("The parent window belongs to another host or is closed.", nameof(options));
        }

        var memory = options.RememberPlacement ? Memory : null;
        var remembered = memory?.Load(options.PlacementId);
        if (remembered is { HasPosition: true } at && Displays.Count > 0)
        {
            // The platform layer clamps to the work areas it can read; the display list covers the systems where it cannot (macOS).
            remembered = at.ClampTo(Displays.Select(d => d.WorkArea).ToArray());
        }

        var window = _app.CreateWindow(PlatformWindowOptions(options, _options, remembered));
        if (Icon is { } icon)
        {
            // Wayland and X11 draw the app's own pictures; the name only helps where the theme really has it. Other backends keep what they have.
            window.SetIcon(icon, AppIcon.IsInstalled(_options.AppId) ? _options.AppId : null);
        }

        Components.ComponentHost? components = options.Root is { } root ? new Components.ComponentHost(root, new Components.HostScheduler(this), options.ElementInterop, _drawer.Fonts, e => { _options.ChangeRejected?.Invoke(this, e); ChangeRejected?.Invoke(this, e); }) : null;
        var scrollbars = RunningOn.Phone ? options.TouchScrollbars : options.Scrollbars;
        var formTheme = options.FormTheme ?? _options.FormTheme ?? PlatformFormTheme;
        // Safari on iOS rounds a font's ascent and descent up to whole pixels, so its lines are taller than other engines'; the iOS form look is drawn with its metrics.
        // The catalog is shared by the app's windows, so the last window created decides.
        _drawer.Fonts.Catalog.RoundLineMetricsUp = formTheme == OneRender.Forms.FormTheme.Ios;
        var imageSource = options.ImageSource ?? _options.ImageSource;
        var sheets = StylesheetSource.For(options.BaseUrl ?? _options.BaseUrl, options.StylesheetBytes ?? _options.StylesheetBytes);
        if (components is not null)
        {
            // Canvases the components draw are bitmaps this host makes; the page asks for them before the app's own image source.
            imageSource = new Rendering.CanvasImages(components.Canvases, imageSource);
        }

        Action<OneRender.Interaction.InteractivePage> setup = p =>
        {
            // Listener exceptions reach UnhandledException; a Setup of the app may replace this handler on its own page.
            p.Events.ListenerExceptionHandler = OnListenerFailed;
            options.Setup?.Invoke(p);
        };
        var screen = components is not null ? _drawer.CreateScreen(components, setup, scrollbars, sheets, imageSource, options.WrapTabNavigation, options.Documents ?? _options.Documents, options.DocumentConverters ?? _options.DocumentConverters, options.IdleTrim, formTheme) : _drawer.CreateScreen(options.Html, setup, scrollbars, sheets, imageSource, options.WrapTabNavigation, options.Documents ?? _options.Documents, options.DocumentConverters ?? _options.DocumentConverters, options.IdleTrim, formTheme);
        var opened = Register(window, screen, options.IsMain ?? (options.Parent is null && options.Overlay is null), options.Parent);
        if (components is not null)
        {
            ConnectCanvases(components, opened, sheets.BaseUrl);
        }

        opened.SystemBarStyle = options.SystemBarStyle;
        opened.ViewportFit = options.ViewportFit;
        opened.StartAppearance(options.ColorScheme, options.FollowTextScale);
        opened.StartZoom(options.Zoom ?? _options.Zoom, options.ZoomShortcuts ?? _options.ZoomShortcuts);
        opened.PrintShortcut = options.PrintShortcut ?? _options.PrintShortcut;
        opened.FindShortcut = options.FindShortcut ?? _options.FindShortcut;
        opened.StartPlacement(options, remembered is not null, memory);
        if (options.KeepAbove)
        {
            opened.RequestKeepAbove(true);
        }

        return opened;
    }

    // A canvas drew: the page shows the new pixels in its next frame. A bitmap of a new size needs a new layout, which waits for the next step so it
    // never runs inside the commit that drew.
    private void ConnectCanvases(Components.ComponentHost components, AppWindow window, string baseUrl)
    {
        var canvases = components.Canvases;
        var pending = new HashSet<int>();
        var resized = false;
        canvases.NodeOf = components.NodeIdOf;
        canvases.Pictures = (node, address) =>
        {
            address ??= components.AttributeOf(node, "src");
            if (string.IsNullOrEmpty(address))
            {
                return null;
            }

            var absolute = OneRender.ResourceAddress.Resolve(baseUrl, address);
            var images = _drawer.Images;
            if (!((IImageSource)images).TryGetImage(address, out var info) && !((IImageSource)images).TryGetImage(absolute, out info))
            {
                if (images.Loader.Request(absolute) != Rendering.ImageStatus.Loaded || !((IImageSource)images).TryGetImage(absolute, out info))
                {
                    return null;
                }
            }

            return images.Resolve(info.Handle) is { } rgba ? new Rendering.PixelImage(rgba.Width, rgba.Height, rgba.Pixels) : null;
        };
        canvases.Changed = (node, sizeChanged) =>
        {
            resized |= sizeChanged;
            if (!pending.Add(node) || pending.Count > 1)
            {
                return;
            }

            Post(() =>
            {
                var nodes = pending.ToArray();
                var layout = resized;
                pending.Clear();
                resized = false;
                if (window.IsClosed)
                {
                    return;
                }

                if (layout)
                {
                    window.ImagesArrived();
                }

                foreach (var n in nodes)
                {
                    window.InvalidateImage(new ImageHandle(Rendering.CanvasSurfaces.HandleBase | n));
                }
            });
        };
    }

    /// <summary>
    /// Shows a menu as a popup window next to a point of a window, drawn by the page renderer, with arrow-key navigation, Enter or a click to
    /// pick, and Escape or a click elsewhere to dismiss. Only one menu is open at a time; opening another closes the first.
    /// </summary>
    /// <param name="parent">The window the menu opens from.</param>
    /// <param name="menu">The items.</param>
    /// <param name="x">Left edge of the point the menu opens at, in the parent's pixels.</param>
    /// <param name="y">Top edge of that point.</param>
    /// <returns>The open menu, which can be closed early with <see cref="MenuHandle.Close"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="parent"/> is closed or belongs to another host, or the menu has no items.</exception>
    /// <exception cref="PlatformException">The window system cannot make popups here, or refused (a grabbing popup needs a recent click or key press in the parent).</exception>
    public MenuHandle ShowMenu(AppWindow parent, Menu menu, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(menu);
        if (parent.IsClosed || !_windows.Contains(parent))
        {
            throw new ArgumentException("The parent window belongs to another host or is closed.", nameof(parent));
        }

        _menu?.Close();
        var popup = new MenuPopup(this, parent, menu, x, y);
        _menu = popup;
        return new MenuHandle(popup);
    }

    /// <summary>
    /// Runs <paramref name="action"/> on the UI thread during a later <see cref="Step"/>. Safe to call from any thread, also after the host was
    /// disposed (the action then never runs). It wakes a loop that is waiting for events, so the action runs promptly and nothing polls.
    /// </summary>
    /// <param name="action">The work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="action"/> is null.</exception>
    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _posted.Enqueue(action);
        _app.Wake();
    }

    private bool _inModalTurn;

    // One turn of the loop from inside the system's modal loop: the platform already queued the events, and must not be asked to pump again.
    private void ModalTurn()
    {
        if (_inModalTurn || IsClosed || _disposed)
        {
            return;
        }

        _inModalTurn = true;
        try
        {
            Step(0);
        }
        finally
        {
            _inModalTurn = false;
        }
    }

    /// <summary>True on the thread that created the host, which runs its loop.</summary>
    internal bool IsOnUiThread => Environment.CurrentManagedThreadId == _uiThreadId;

    /// <summary>Ends the loop's wait so it looks at its work again. Safe to call from any thread.</summary>
    internal void Wake() => _app.Wake();

    /// <summary>Ends the app: <see cref="IsClosed"/> becomes true and <see cref="Run"/> returns.</summary>
    public void Quit() => _quit = true;

    /// <summary>
    /// Tells the host the pages' documents were changed outside input handling (from a timer, a task or a script runtime, say): every window picks the
    /// change up and draws it in its next frame. See <see cref="AppWindow.Invalidate"/> for one window. UI thread only; use <see cref="Post"/> from another.
    /// </summary>
    public void Invalidate()
    {
        foreach (var w in _windows.ToArray())
        {
            if (!w.IsClosed && !w.IsPopup)
            {
                w.Invalidate();
            }
        }
    }

    /// <summary>Runs until the app ends (see <see cref="IsClosed"/>).</summary>
    /// <remarks>
    /// An exception from the loop is offered to <see cref="UnhandledException"/>; when the app chooses to continue the loop goes on, otherwise the exception
    /// leaves <c>Run</c> as it always did.
    /// </remarks>
    public void Run()
    {
        while (true)
        {
            try
            {
                if (!Step(IdleSleepMilliseconds))
                {
                    return;
                }
            }
            catch (Exception ex) when (ex is not (PresenterUnavailableException or OutOfMemoryException))
            {
                if (!OfferUiException(ex, UnhandledExceptionSource.UiThread))
                {
                    throw;
                }
            }
        }
    }

    /// <summary>
    /// One turn of the loop: waits for events, applies them to the windows' pages, runs work posted from other threads, and draws each window
    /// whose page changed. When nothing needs drawing it sleeps in the operating system.
    /// </summary>
    /// <param name="maxWaitMilliseconds">The longest to wait for an event or a page timer when nothing needs drawing; 0 does not wait.</param>
    /// <returns>False once the app has ended.</returns>
    public bool Step(int maxWaitMilliseconds = IdleSleepMilliseconds)
    {
        if (IsClosed)
        {
            return false;
        }

        RunPosted();
        if (_disposed)
        {
            return false;
        }

        EnsurePages();
        int wait;
        if (_windows.Exists(w => w.DrawPending))
        {
            wait = _windows.Exists(w => w.DrawPending && !w.Throttled) ? 0 : AppWindow.ThrottledRetryMilliseconds;
        }
        else
        {
            wait = Math.Min(maxWaitMilliseconds, WaitUntilPageNeedsAFrame());
        }

        if (!_posted.IsEmpty)
        {
            wait = 0;
        }

        // The wait blocks in the operating system. Post (and so the session bus and the harness listener) ends it through Wake.
        try
        {
            if (!_inModalTurn)
            {
                _app.PumpEvents(Math.Max(0, wait));
            }
        }
        catch (PlatformException ex) when (_device is not null && _app.Backend == PlatformBackendKind.Wayland && PresentedFrames <= 2)
        {
            // Wayland ends the connection on a protocol error, and the first GPU frames are where a driver the compositor cannot import buffers from shows up.
            var status = new PresenterStatus(PresenterKind.None, PresenterReason.GpuFailed, ex.Message);
            throw new PresenterUnavailableException(status,
                "The window system ended the connection right after the first GPU frame (" + ex.Message + "). Expected a GPU whose buffers the compositor can import; " +
                "the connection cannot be reused, so the app cannot continue on the CPU path. Start it with ONEAPP_PRESENTER=cpu where the backend can show CPU pixels.", ex);
        }

        PumpHarness();
        PumpHotReload();
        RunPosted();
        if (_disposed)
        {
            return false;
        }

        var now = Now;
        EnsurePages();
        foreach (var w in _windows.ToArray())
        {
            w.Advance(now);
        }

        while (_app.TryGetEvent(out var e))
        {
            try
            {
                Route(e);
                ThrowFailedListener();
            }
            catch (Exception ex) when (UnhandledException is not null && ex is not (OutOfMemoryException or PresenterUnavailableException))
            {
                if (!OfferUiException(ex, UnhandledExceptionSource.EventHandler))
                {
                    throw;
                }
            }
        }

        foreach (var w in _windows.ToArray())
        {
            w.FlushHeldKey();
        }

        // Work the input posted (a handler's follow-up) shows in this frame instead of the next.
        RunPosted();
        ThrowFailedListener();
        if (_disposed)
        {
            return false;
        }

        Reap();
        foreach (var w in _windows.ToArray())
        {
            if (w.DrawPending && !w.IsClosed && !IsClosed)
            {
                w.Present(grab: null);
            }
        }

        _a11y?.Flush();
        _ax?.Flush();
        return !IsClosed;
    }

    /// <summary>Paints the first window's page with OneRender's rasterizer at its current size and scale. Needs no GPU.</summary>
    /// <returns>The frame.</returns>
    public CapturedFrame CaptureRasterized() => _first!.CaptureRasterized();

    /// <summary>Draws the first window's page on the GPU into an offscreen image at its current size and scale and reads it back.</summary>
    /// <returns>The frame.</returns>
    /// <exception cref="InvalidOperationException">There is no GPU (<see cref="GpuUnavailable"/>).</exception>
    public CapturedFrame CaptureGpu() => _first!.CaptureGpu();

    /// <summary>Draws the first window's page to the window and returns the image that was presented, read from the window's own back buffer.</summary>
    /// <returns>The frame.</returns>
    /// <exception cref="InvalidOperationException">The window cannot present: it is headless, minimized, or has no GPU.</exception>
    public CapturedFrame CaptureWindow() => _first!.CaptureWindow();

    /// <summary>Writes the first window's page to a PDF as it is now; see <see cref="AppWindow.ExportPdf(Stream, PdfExportOptions?)"/>.</summary>
    /// <param name="output">Where the file goes; it is left open.</param>
    /// <param name="options">Page, tagging and print rules; null for the defaults.</param>
    /// <returns>The page count and what was approximated or left out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The window is closed, or the call is not on the thread that runs the loop.</exception>
    public PdfExportResult ExportPdf(Stream output, PdfExportOptions? options = null) => _first!.ExportPdf(output, options);

    /// <summary>Writes the first window's page to a PDF file; see <see cref="AppWindow.ExportPdf(string, PdfExportOptions?)"/>.</summary>
    /// <param name="path">The file to write; an existing file is replaced.</param>
    /// <param name="options">Page, tagging and print rules; null for the defaults.</param>
    /// <returns>The page count and what was approximated or left out.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    /// <exception cref="IOException">The file could not be written.</exception>
    /// <exception cref="InvalidOperationException">The window is closed, or the call is not on the thread that runs the loop.</exception>
    public PdfExportResult ExportPdf(string path, PdfExportOptions? options = null) => _first!.ExportPdf(path, options);

    /// <summary>Returns the first window's page as PDF bytes; see <see cref="AppWindow.ExportPdfBytes(PdfExportOptions?)"/>.</summary>
    /// <param name="options">Page, tagging and print rules; null for the defaults.</param>
    /// <returns>The file's bytes.</returns>
    /// <exception cref="InvalidOperationException">The window is closed, or the call is not on the thread that runs the loop.</exception>
    public byte[] ExportPdfBytes(PdfExportOptions? options = null) => _first!.ExportPdfBytes(options);

    /// <summary>Closes every window, the tray and the bus connection, and releases the GPU.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_context is not null && ReferenceEquals(SynchronizationContext.Current, _context))
        {
            SynchronizationContext.SetSynchronizationContext(null);
        }

        foreach (var w in _windows)
        {
            w.RememberPlacement();
        }

        StopWatchingExceptions();
        StopWatchingSystem();
        DetachHarness();
        DetachHotReload();
        _menu = null;
        _a11y?.Dispose();
        _ax?.Dispose();
        _shell?.Dispose();
        _speech?.Dispose();
        _spelling.Dispose();
        _single?.Dispose();
        _releaseLocal?.Invoke();
        _bus?.Dispose();
        _bus = null;

        foreach (var w in _windows.ToArray())
        {
            w.ReleaseGpu();
            w.Screen.Dispose();
        }

        _device?.WaitIdleUnlessLost();
        _drawer.Dispose();
        _device?.Dispose();
        _device = null;
        _app.Dispose();
    }

    // Hooks for the development harness (Harness/AppHost.Harness.cs). They do nothing when the app's build has the harness switched off.
    static partial void OverrideBackend(ref PlatformBackendKind backend);

    // The same rule as AppShell.IsSimulated, decided before a host exists.
    private static bool WantsStandIns(AppOptions options)
    {
        if (options.DesktopServices == DesktopServicesMode.Simulated)
        {
            return true;
        }

        var backend = options.Backend;
        OverrideBackend(ref backend);
        return options.DesktopServices == DesktopServicesMode.Auto && backend == PlatformBackendKind.Headless && options.SessionBusAddress is null;
    }

    partial void AttachHarness(AppOptions options);

    partial void PumpHarness();

    partial void DetachHarness();

    internal AppOptions Options => _options;

    // The app's icon pictures, or null when it has none.
    internal IReadOnlyList<OnePlatform.IconImage>? Icon { get; }

    // Something a page shows or a window's focus changed: the accessibility bridge, when it is running, looks again at the next turn.
    // How many times the bridge has looked at the pages again (for tests: an idle app must not).
    internal int AccessibilityLooks => (_a11y?.Looks ?? 0) + (_ax?.Looks ?? 0);

    // What the looks cost: how many patched the picture, how many built all of it, how many objects were worked out from the page, and why the latest build was needed.
    internal (int Patches, int Rebuilds, long ObjectsBuilt, string Reason) AccessibilityWork => _a11y?.Work ?? _ax?.Work ?? (0, 0, 0, "");

    internal void NoteAccessibilityChange()
    {
        _a11y?.MarkDirty();
        _ax?.MarkDirty();
    }

    // The window a harness verb acts on when it names none: the first main window that is still open.
    internal AppWindow DefaultWindow => _windows.Find(w => w.IsMain && !w.IsClosed) ?? _windows.Find(w => !w.IsClosed) ?? _first!;

    internal AppWindow? FindWindow(int id) => _byId.TryGetValue(id, out var w) && !w.IsClosed ? w : null;

    internal GpuDevice? Device => _device;

    internal PresenterReason PresenterReason => _presenterReason;

    internal string? PresenterDetail => _presenterDetail;

    internal PageDrawer Drawer => _drawer;

    /// <summary>Plays the windows' media elements.</summary>
    internal Media.AppMediaHost Media { get; private set; } = null!;

    private Media.PictureInPicture? _pip;

    internal Media.PictureInPicture PictureInPictureState => _pip ??= new Media.PictureInPicture(this);

    /// <summary>The small window that shows a floating video (see <see cref="AppWindow.RequestPictureInPicture"/>), or null when no video floats.</summary>
    public AppWindow? PictureInPictureWindow => PictureInPictureState.Window;

    /// <summary>Closes the picture-in-picture window, if there is one: the video's element receives <c>leavepictureinpicture</c> and playback stays with it.</summary>
    /// <returns>Whether a window was closed.</returns>
    public bool ExitPictureInPicture() => PictureInPictureState.Exit();

    /// <summary>
    /// The indexes in <see cref="AppOptions.Fonts"/> of the font files that could not be loaded and were skipped: a file the font reader rejects (damaged,
    /// or a colour bitmap font with no outline table) is logged to standard error and left out instead of stopping <see cref="Create"/>. Empty when
    /// every file loaded. May be read from any thread.
    /// </summary>
    public IReadOnlyList<int> SkippedFonts => _drawer.SkippedFonts;

    /// <summary>Replaces the real clock so tests can make time pass by exact amounts; null uses the stopwatch.</summary>
    internal Func<double>? TimeSource { get; set; }

    internal double Now => TimeSource?.Invoke() ?? _clock.Elapsed.TotalMilliseconds;

    internal DBusConnection Bus
    {
        get
        {
            if (_bus is null)
            {
                _bus = _options.SessionBusAddress is { } address ? DBusConnection.Connect(address, Post) : DBusConnection.ConnectSession(Post);
                DeclarePortalApp(_bus, _options);
            }

            return _bus;
        }
    }

    internal AppWindow OpenPopup(AppWindow parent, PopupOptions options, string html, Action<OneRender.Interaction.InteractivePage>? setup)
    {
        var popup = Register(_app.CreatePopup(parent.Window, options), _drawer.CreateScreen(html, setup), isMain: false, parent);
        popup.IsPopup = true;
        return popup;
    }

    // Removes windows that are gone (closed by the program, the user, or the window system) and tells their owners.
    private WindowMemory? _memory;

    // The remembered window placements, kept in the app's per-user state folder.
    private WindowMemory Memory => _memory ??= new WindowMemory(_options.StateDirectory ?? WindowMemory.DefaultDirectory(_options.AppId));

    internal void Reap()
    {
        // Looked up afresh each time: a Closed handler may close another window, which is reaped from inside this call.
        while (_windows.FindLast(x => x.IsClosed) is { } w)
        {
            _windows.Remove(w);
            _byId.Remove(w.Window.Id);
            w.RememberPlacement();
            w.ReleaseGpu();
            w.RaiseClosed();
            // After the Closed handlers, which may still want to know where a player stood.
            w.Screen.Dispose();
            NoteAccessibilityChange();
        }

        if (_menu is { IsOpen: false })
        {
            _menu = null;
        }
    }

    // A program that no sandbox or service manager names is anonymous to the desktop portals, which then refuse requests that need an app
    // id (global shortcuts, notifications). The platform layer declares the id through the portals' Registry interface before the first portal
    // call; the portal accepts it only when a matching .desktop file exists, so an AppImage run directly (the APPIMAGE variable names it)
    // lets the platform layer write a hidden entry. The default id is not a valid one and is never declared.
    private static void DeclarePortalApp(DBusConnection bus, AppOptions options)
    {
        if (!IsPortalAppId(options.AppId))
        {
            return;
        }

        bus.PortalAppId = options.AppId;
        bus.PortalAppName = options.Title;
        bus.PortalCreateDesktopEntry = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("APPIMAGE"));
    }

    // Reverse DNS as the desktop entry specification names it: at least two dot-separated elements of letters, digits, '-' and '_', none starting with a digit.
    internal static bool IsPortalAppId(string id)
    {
        if (id.Length is 0 or > 255)
        {
            return false;
        }

        var parts = id.Split('.');
        if (parts.Length < 2)
        {
            return false;
        }

        foreach (var part in parts)
        {
            if (part.Length == 0 || char.IsAsciiDigit(part[0]) || !part.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            {
                return false;
            }
        }

        return true;
    }

    // Windows starts a packaged app with a toast's arguments when the user presses one of its buttons and the app is not running. The click is
    // delivered once the host is stepping, so a handler attached after this returns still sees it.
    private static AppHost WithLaunch(AppHost host, IReadOnlyList<string> arguments)
    {
        if (WindowsDesktop.TryParseToastActivation(arguments, out var id, out var action))
        {
            host.Post(() => host.Shell.RunLaunchedNotificationAction(id, action));
        }

        return host;
    }

    // A second launch of a single-instance app means the user wants the app: bring its main window forward, un-minimized and focused, using
    // the token the launcher gave that launch (without one, window systems may refuse and only flag the window).
    private void HandleActivation(ActivationRequest request)
    {
        HandleSecondLaunch(request.Arguments, request);
    }

    internal void HandleSecondLaunch(IReadOnlyList<string> arguments, ActivationRequest? request)
    {
        LastActivationFailure = null;
        if (_options.ActivateOnSecondLaunch && !_disposed)
        {
            var window = DefaultWindow;
            if (!window.IsClosed)
            {
                try
                {
                    window.Window.Activate(request?.ActivationToken);
                }
                catch (PlatformException ex)
                {
                    LastActivationFailure = ex;
                    ActivationFailed?.Invoke(ex);
                }
            }
        }

        if (request is not null)
        {
            // Links in the launch become UrlOpened events on the next turn of the loop.
            _app.PostActivation(request);
            Activated?.Invoke(request);
        }

        LaunchedAgain?.Invoke(arguments);
        if (WindowsDesktop.TryParseToastActivation(arguments, out var toastId, out var toastAction))
        {
            Shell.RunLaunchedNotificationAction(toastId, toastAction);
        }
    }

    private AppWindow Register(Window window, Rendering.PageScreen screen, bool isMain, AppWindow? parent)
    {
        var aw = new AppWindow(this, window, screen, isMain, parent);
        screen.Clipboard = new PlatformDataClipboard(_app.Clipboard);
        _windows.Add(aw);
        _byId[window.Id] = aw;
        _ax?.Attach(aw);
        NoteAccessibilityChange();
        return aw;
    }

    private void RunPosted()
    {
        // Work posted while this runs waits for the next turn, so a callback that posts again cannot starve the loop.
        for (var n = _posted.Count; n > 0 && !_disposed && _posted.TryDequeue(out var work); n--)
        {
            try
            {
                work();
            }
            catch (Exception ex) when (UnhandledException is not null && ex is not OutOfMemoryException)
            {
                if (!OfferUiException(ex, UnhandledExceptionSource.UiThread))
                {
                    throw;
                }
            }
        }
    }

    private void EnsurePages()
    {
        foreach (var w in _windows.ToArray())
        {
            w.EnsurePage();
        }
    }

    private int WaitUntilPageNeedsAFrame()
    {
        var now = Now;
        var next = double.PositiveInfinity;
        foreach (var w in _windows)
        {
            next = Math.Min(next, w.NextWake(now));
        }

        if (double.IsPositiveInfinity(next))
        {
            return IdleSleepMilliseconds;
        }

        return (int)Math.Clamp(Math.Ceiling(next - now), 1, IdleSleepMilliseconds);
    }

    private void Route(in PlatformEvent e)
    {
        if (RouteIntegration(e))
        {
            return;
        }

        switch (e.Kind)
        {
            case EventKind.QuitRequested:
                _quit = true;
                return;
            case EventKind.AppearanceChanged:
                FollowAppearance(raise: true);
                return;
            case EventKind.PopupDismissed:
                // The window system already closed the popup; Reap tells whoever owns it.
                return;
        }

        if (_menu is { IsOpen: true } menu && menu.Intercept(e))
        {
            return;
        }

        if (_byId.TryGetValue(e.WindowId, out var window))
        {
            window.Handle(e);
        }
    }
}
