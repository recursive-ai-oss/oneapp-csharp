using OnePlatform;
using OnePlatform.Shell;
using EventKind = OnePlatform.PlatformEventKind;
using PlatformUrlSchemes = OnePlatform.Shell.UrlSchemes;

namespace OneApp;

// How the app meets the rest of the system: links that open it, the foreground and background, permissions, and starting at login.
public sealed partial class AppHost
{
    private AutostartState _simulatedAutostart = AutostartState.Disabled;
    private readonly Dictionary<PermissionKind, PermissionStatus> _simulatedPermissions = [];

    /// <summary>
    /// Raised on the UI thread for each link that opened the app with one of <see cref="AppOptions.UrlSchemes"/>: the link on the command line at
    /// launch, one handed over by a later launch of a single-instance app, one the system delivered to the running app (macOS, iOS, Android), and
    /// <c>url_open</c> from the harness. On Android it is also raised for an <c>http:</c> or <c>https:</c> link the system delivers (an intent filter
    /// of the app's own manifest); such a link does not go to the <see cref="Router"/>, and since any app can send one with any address, check its
    /// host before acting. A link given at launch is delivered once the host first runs, so a handler attached right after
    /// <see cref="Create"/> sees it. The text comes from outside the app: parse it with <see cref="Uri.TryCreate(string?, UriKind, out Uri?)"/> and
    /// check what it asks for before acting.
    /// </summary>
    public event Action<string>? UrlOpened;

    /// <summary>
    /// Raised on the UI thread for each document the system hands the app: a file chosen with Open with, double-clicked, or dropped on the app's icon, on
    /// the command line at launch or handed over by a later launch of a single-instance app (both only with <see cref="AppOptions.OpenDocuments"/>), one the
    /// system delivered to the running app (macOS, iOS, Android), and <c>document_open</c> from the harness. A document given at launch is delivered once the
    /// host first runs, so a handler attached right after <see cref="Create"/> sees it. The app owns the document and disposes it when it has read it.
    /// The name and contents come from outside the app: check them before acting.
    /// </summary>
    public event Action<OpenedDocument>? DocumentOpened;

    /// <summary>
    /// Raised on the UI thread when the app moves between the foreground and the background (<see cref="AppLifecycleState.Paused"/> and
    /// <see cref="AppLifecycleState.Resumed"/>: Android and iOS), when the system wants memory back (<see cref="AppLifecycleState.LowMemory"/>: drop
    /// caches you can rebuild), and when the user is logging out or shutting down (<see cref="AppLifecycleState.SessionEnding"/>: save state; the
    /// system will not wait long). Desktop systems raise only the last.
    /// </summary>
    public event Action<AppLifecycleState>? LifecycleChanged;

    /// <summary>
    /// Raised on the UI thread when the person asks for the app while it is already running: a click on its Dock icon on macOS. The argument is
    /// whether a window was on screen. When none was, and <see cref="AppOptions.ShowWindowOnReopen"/> is true (the default), the host has already
    /// shown the window that was hidden last, as Mac apps do; a menu-bar app turns that option off and decides here. Never raised on other systems.
    /// </summary>
    public event Action<bool>? Reopened;

    /// <summary>
    /// Whether the app is in the foreground: false between a <see cref="AppLifecycleState.Paused"/> and the next
    /// <see cref="AppLifecycleState.Resumed"/>. Always true on a desktop.
    /// </summary>
    public bool IsInForeground { get; private set; } = true;

    /// <summary>The schemes the app declared in <see cref="AppOptions.UrlSchemes"/>.</summary>
    public IReadOnlyList<string> UrlSchemes => _options.UrlSchemes;

    // A link is the app's when its scheme is one the app declared; web, file and mail schemes are not an app's to declare.
    private bool IsAppLink(string link)
    {
        var colon = link.IndexOf(':', StringComparison.Ordinal);
        if (colon < 1)
        {
            return false;
        }

        var scheme = link[..colon];
        return OnePlatform.Shell.UrlSchemes.IsValidScheme(scheme) && _options.UrlSchemes.Contains(scheme, StringComparer.OrdinalIgnoreCase);
    }

    // Whether the system hands the app web links it asked for itself: an Android intent filter in the app's own manifest. Tests set it.
    internal bool DeliversWebLinks { get; set; } = OnePlatform.RunningOn.Android;

    private static bool IsWebLink(string link) =>
        link.StartsWith("http:", StringComparison.OrdinalIgnoreCase) || link.StartsWith("https:", StringComparison.OrdinalIgnoreCase);

    // Links and lifecycle changes arrive as platform events; this is the one place they become the app's events.
    private bool RouteIntegration(in PlatformEvent e)
    {
        if (RoutePower(e))
        {
            return true;
        }

        switch (e.Kind)
        {
            case EventKind.DisplaysChanged:
                RecheckDisplays();
                return true;
            case EventKind.UrlOpened:
                // Every way a link arrives ends here, and only some of them were filtered on the way: the system's own delivery and a hand-over
                // over D-Bus pass on whatever they are given.
                if (e.Text is { Length: > 0 } link)
                {
                    if (IsAppLink(link))
                    {
                        Router?.Open(link);
                        UrlOpened?.Invoke(link);
                    }
                    else if (DeliversWebLinks && IsWebLink(link))
                    {
                        // An app's own https intent filter (verified app links) has no other way in. Any app can send the same intent with any
                        // address, so the link is the app's to check and never goes to the router by itself.
                        UrlOpened?.Invoke(link);
                    }
                }

                return true;
            case EventKind.DocumentOpened:
                if (e.Document is { } document)
                {
                    if (DocumentOpened is { } handler)
                    {
                        handler(document);
                    }
                    else
                    {
                        // Nobody is listening: do not hold a granted address open for nothing.
                        document.Dispose();
                    }
                }

                return true;
            case EventKind.AppReopened:
                ReopenApp(e.Focused);
                return true;
            case EventKind.AppLifecycle:
                if (e.Lifecycle == AppLifecycleState.Paused)
                {
                    IsInForeground = false;
                    // A backgrounded app may be ended for memory: leave only what it needs to come back.
                    foreach (var w in _windows)
                    {
                        w.Screen.TrimNow();
                    }
                }
                else if (e.Lifecycle == AppLifecycleState.Resumed)
                {
                    IsInForeground = true;
                }

                LifecycleChanged?.Invoke(e.Lifecycle);
                // Windows still need to see it: a window drawing for a background app stops.
                return false;
            default:
                return false;
        }
    }

    /// <summary>
    /// Raised on the UI thread when a system dialog a page asked for cannot open, because the page's own API (<c>&lt;input type=file&gt;</c>, <c>&lt;input type=color&gt;</c>)
    /// has no way to carry an exception. The page sees the dialog cancelled; this carries the typed reason, usually an
    /// <see cref="OnePlatform.Shell.PortalUnavailableException"/> whose message names the portal to install or restart. Show it to the person (a toast, a banner).
    /// Calls the app makes itself (<see cref="AppHost.Shell"/>, <see cref="AppWindow.PrintAsync"/>) throw the same exceptions to the caller instead.
    /// </summary>
    public event Action<Exception>? ServiceUnavailable;

    internal void ReportServiceFailure(Exception e)
    {
        if (e is OperationCanceledException)
        {
            return;
        }

        ServiceUnavailable?.Invoke(e);
    }

    internal void ReopenApp(bool hadVisibleWindow)
    {
        if (!hadVisibleWindow && _options.ShowWindowOnReopen)
        {
            // The last window opened is the one a person is most likely to want back; AppKit un-minimizes by itself, only hidden windows need us.
            for (var i = _windows.Count - 1; i >= 0; i--)
            {
                var w = _windows[i];
                if (!w.IsClosed && !w.IsVisible)
                {
                    w.Show();
                    break;
                }
            }
        }

        Reopened?.Invoke(hadVisibleWindow);
    }

    /// <summary>
    /// Delivers a link to <see cref="UrlOpened"/> as the system would, from any thread. For tests, and for an app that learns of links by its own
    /// route (a socket, a file watcher).
    /// </summary>
    /// <param name="url">The link; its scheme must be one of <see cref="AppOptions.UrlSchemes"/>.</param>
    /// <returns>False when the text was dropped: empty, over <see cref="PlatformApp.MaxUrlLength"/>, with a control character, or without one of the app's schemes.</returns>
    public bool PostUrl(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        return IsAppLink(url) && _app.PostUrl(url);
    }

    /// <summary>
    /// Makes this system send links of <see cref="AppOptions.UrlSchemes"/> to the program that is running: a desktop file and the default
    /// handler on Linux, the per-user registry on Windows. An installed app gets this from its installer (<c>oneapp install</c>, the packages), so
    /// call it only for a program that is run in place. It does nothing for a scheme already registered to this app.
    /// </summary>
    /// <exception cref="ShellUnavailableException">The system has no per-user scheme registry the library can write (macOS and the phones declare schemes in the app's manifest).</exception>
    /// <remarks>Call it on the UI thread.</remarks>
    public void RegisterUrlSchemes()
    {
        if (!PlatformUrlSchemes.CanRegister)
        {
            throw new ShellUnavailableException("URL schemes", "this system takes a program's schemes from the app's manifest (Info.plist or AndroidManifest.xml), written when the app is packaged");
        }

        foreach (var scheme in _options.UrlSchemes)
        {
            PlatformUrlSchemes.Register(SchemeRegistration(scheme, Environment.ProcessPath, FirstArgument()));
        }
    }

    /// <summary>Takes back what <see cref="RegisterUrlSchemes"/> wrote. A scheme this app did not register is left alone.</summary>
    /// <exception cref="ShellUnavailableException">As for <see cref="RegisterUrlSchemes"/>.</exception>
    public void UnregisterUrlSchemes()
    {
        if (!PlatformUrlSchemes.CanRegister)
        {
            throw new ShellUnavailableException("URL schemes", "this system takes a program's schemes from the app's manifest (Info.plist or AndroidManifest.xml), written when the app is packaged");
        }

        foreach (var scheme in _options.UrlSchemes)
        {
            PlatformUrlSchemes.Unregister(scheme, _options.AppId);
        }
    }

    /// <summary>
    /// Delivers a file to <see cref="DocumentOpened"/> as the system would, from any thread. For tests, and for an app that learns of files by its own route.
    /// </summary>
    /// <param name="pathOrUri">A path or a <c>file:</c> address of a file that exists.</param>
    /// <returns>False when the text was dropped: not an existing file, or not a path or a <c>file:</c> address.</returns>
    public bool PostDocument(string pathOrUri) => _app.PostDocument(pathOrUri);

    /// <summary>Whether this system can write file-type associations for a program run in place (<see cref="RegisterDocumentTypes"/>): Linux and Windows.</summary>
    public static bool CanRegisterDocumentTypes => DocumentTypes.CanRegister;

    /// <summary>
    /// Makes this system offer the program that is running for <see cref="AppOptions.DocumentTypes"/>: a desktop entry and shared-mime-info types on Linux,
    /// per-user file associations on Windows. An installed app gets this from its package (<c>oneapp install</c>), so call it only for a program run in place.
    /// Also turns on nothing else: set <see cref="AppOptions.OpenDocuments"/> so the files reach <see cref="DocumentOpened"/>.
    /// </summary>
    /// <exception cref="ShellUnavailableException">The system has no per-user file-association store the library can write (macOS and the phones declare types in the app's manifest).</exception>
    /// <remarks>Call it on the UI thread.</remarks>
    public void RegisterDocumentTypes()
    {
        RequireDocumentTypes();
        DocumentTypes.Register(DocumentRegistration(Environment.ProcessPath, FirstArgument()));
    }

    private static string? FirstArgument() => Environment.GetCommandLineArgs() is { Length: > 0 } line ? line[0] : null;

    // What opens a link or a file starts this program: run as `dotnet App.dll`, that takes the assembly too, not the host alone.
    internal UrlSchemeRegistration SchemeRegistration(string scheme, string? processPath, string? firstCommandLineArgument)
    {
        var (executable, arguments) = AutostartCommand(processPath, firstCommandLineArgument, []);
        return new UrlSchemeRegistration { Scheme = scheme, AppId = _options.AppId, Name = _options.DisplayName ?? _options.Title, Executable = executable, Arguments = arguments };
    }

    internal DocumentTypeRegistration DocumentRegistration(string? processPath, string? firstCommandLineArgument)
    {
        var (executable, arguments) = AutostartCommand(processPath, firstCommandLineArgument, []);
        return new DocumentTypeRegistration
        {
            AppId = _options.AppId,
            Name = _options.DisplayName ?? _options.Title,
            Types = [.. _options.DocumentTypes.Select(t => t.Extension.StartsWith('.') ? t : t with { Extension = "." + t.Extension })],
            Executable = executable,
            Arguments = arguments,
        };
    }

    /// <summary>Takes back what <see cref="RegisterDocumentTypes"/> wrote.</summary>
    /// <exception cref="ShellUnavailableException">As for <see cref="RegisterDocumentTypes"/>.</exception>
    public void UnregisterDocumentTypes()
    {
        RequireDocumentTypes();
        DocumentTypes.Unregister(_options.AppId);
    }

    private static void RequireDocumentTypes()
    {
        if (!DocumentTypes.CanRegister)
        {
            throw new ShellUnavailableException("file types", "this system takes a program's file types from the app's manifest (Info.plist or AndroidManifest.xml), written when the app is packaged");
        }
    }

    /// <summary>Whether the system keeps a list of recently opened files the app can add to (<see cref="AddRecentDocument"/>): Linux, Windows and macOS.</summary>
    public static bool CanTrackRecentDocuments => RecentDocuments.IsSupported;

    /// <summary>Adds a file to the system's recent-documents list, under the app's name; does nothing where there is no such list.</summary>
    /// <param name="path">An absolute path of an existing file.</param>
    /// <param name="mimeType">The file's media type, when known.</param>
    public void AddRecentDocument(string path, string? mimeType = null)
    {
        if (!Shell.IsSimulated && RecentDocuments.IsSupported)
        {
            RecentDocuments.Add(path, mimeType, _options.DisplayName ?? _options.Title);
        }
    }

    /// <summary>Removes this program's entries from the system's recent-documents list, never another program's.</summary>
    public void ClearRecentDocuments()
    {
        if (!Shell.IsSimulated && RecentDocuments.IsSupported)
        {
            RecentDocuments.Clear(_options.DisplayName ?? _options.Title);
        }
    }

    /// <summary>Whether the system can start the app at login (not Android, iOS or the browser). A headless app on stand-ins answers true.</summary>
    public bool CanAutostart => Shell.IsSimulated || Autostart.IsSupported;

    /// <summary>
    /// Starts the app when the user logs in, under <see cref="AppOptions.AppId"/>: an autostart entry on Linux, a <c>Run</c> value on Windows, a login
    /// item or launch agent on macOS. Calling it again replaces the entry. In a headless app (see <see cref="AppOptions.DesktopServices"/>) nothing
    /// is written; the state is only remembered, so a test never changes the machine it runs on.
    /// </summary>
    /// <param name="arguments">Arguments the login launch passes, for example <c>--background</c>.</param>
    /// <param name="cancellation">Cancels waiting for the system (the Background portal can ask the user).</param>
    /// <exception cref="ShellUnavailableException">This system cannot do it, or refused.</exception>
    public async Task EnableAutostartAsync(IReadOnlyList<string>? arguments = null, CancellationToken cancellation = default)
    {
        if (Shell.IsSimulated)
        {
            _simulatedAutostart = AutostartState.Enabled;
            return;
        }

        var (executable, login) = AutostartCommand(Environment.ProcessPath, FirstArgument(), arguments ?? []);
        await Autostart.EnableAsync(new AutostartOptions { AppId = _options.AppId, Name = _options.DisplayName ?? _options.Title, Executable = executable, Arguments = login }, cancellation).ConfigureAwait(false);
    }

    /// <summary>
    /// The program and arguments a login launch runs. An app started as <c>dotnet app.dll</c> (a development run) has the <c>dotnet</c> host as its own
    /// process, so an entry naming only that would start a bare host at login: the entry runs the host with the same assembly, then the caller's
    /// arguments. Every other app (an apphost, a NativeAOT binary, an AppImage) is its own program: no executable is named and the system layer uses it.
    /// </summary>
    /// <param name="processPath">The path of this process's executable.</param>
    /// <param name="firstCommandLineArgument">The first word of the command line: the assembly's file when a <c>dotnet</c> host runs it.</param>
    /// <param name="arguments">The arguments the caller wants at login.</param>
    internal static (string? Executable, IReadOnlyList<string> Arguments) AutostartCommand(string? processPath, string? firstCommandLineArgument, IReadOnlyList<string> arguments)
    {
        if (processPath is { Length: > 0 }
            && string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase)
            && firstCommandLineArgument is { Length: > 0 }
            && firstCommandLineArgument.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            return (processPath, [Path.GetFullPath(firstCommandLineArgument), .. arguments]);
        }

        return (null, arguments);
    }

    /// <summary>Stops the app starting at login. Nothing happens when it did not. A headless app only forgets the remembered state.</summary>
    /// <param name="cancellation">Cancels waiting for the system.</param>
    /// <exception cref="ShellUnavailableException">This system cannot do it, or refused.</exception>
    public async Task DisableAutostartAsync(CancellationToken cancellation = default)
    {
        if (Shell.IsSimulated)
        {
            _simulatedAutostart = AutostartState.Disabled;
            return;
        }

        await Autostart.DisableAsync(_options.AppId, cancellation).ConfigureAwait(false);
    }

    /// <summary>Whether the app starts at login. <see cref="AutostartState.Unknown"/> where the system cannot say; never throws for that.</summary>
    /// <returns>The state.</returns>
    public AutostartState GetAutostartState() => Shell.IsSimulated ? _simulatedAutostart : Autostart.Query(_options.AppId);

    /// <summary>
    /// What the system says about a permission, without asking: <see cref="PermissionStatus.NotDetermined"/> until the user was asked on Android and
    /// iOS, <see cref="PermissionStatus.Unavailable"/> where there is nothing to ask for, <see cref="PermissionStatus.Granted"/> on desktops that
    /// have no gate. On Android and iOS the app's manifest must declare it (the <c>OneAppPermissionUsage</c> items of the project do).
    /// </summary>
    /// <param name="permission">The capability.</param>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>The status.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="permission"/> is not a defined value.</exception>
    public Task<PermissionStatus> GetPermissionStatusAsync(PermissionKind permission, CancellationToken cancellation = default) =>
        Shell.IsSimulated ? Task.FromResult(SimulatedPermission(permission)) : _app.GetPermissionStatusAsync(permission, cancellation);

    /// <summary>
    /// Shows the system's prompt for a permission when the user was not asked yet and the system allows a prompt, and returns the answer. A
    /// prompt needs a window in the foreground; the call completes when the user answers. Windows cannot prompt an unpackaged app: it returns the
    /// standing answer of the privacy switch.
    /// </summary>
    /// <param name="permission">The capability.</param>
    /// <param name="cancellation">Cancels the wait; the prompt stays on screen.</param>
    /// <returns>What the user (or the system's standing answer) decided.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="permission"/> is not a defined value.</exception>
    public Task<PermissionStatus> RequestPermissionAsync(PermissionKind permission, CancellationToken cancellation = default)
    {
        // A stand-in has no one to ask: it answers what the harness set (permission verb), Granted by default.
        return Shell.IsSimulated ? Task.FromResult(SimulatedPermission(permission)) : _app.RequestPermissionAsync(permission, cancellation);
    }

    private PermissionStatus SimulatedPermission(PermissionKind permission)
    {
        if (!Enum.IsDefined(permission))
        {
            throw new ArgumentOutOfRangeException(nameof(permission));
        }

        return _simulatedPermissions.TryGetValue(permission, out var s) ? s : PermissionStatus.Granted;
    }

    // For the harness: the system reports a lifecycle change.
    internal void SimulateLifecycle(AppLifecycleState state) => Route(new PlatformEvent { Kind = EventKind.AppLifecycle, Lifecycle = state });

    // For the harness: what a stand-in answers for a permission.
    internal void SetSimulatedPermission(PermissionKind permission, PermissionStatus status) => _simulatedPermissions[permission] = status;
}
