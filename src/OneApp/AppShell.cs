using OnePlatform;
using OnePlatform.DBus;
using OnePlatform.Shell;

namespace OneApp;

/// <summary>A desktop notification: a title, a body and buttons whose clicks come back as callbacks.</summary>
public sealed class AppNotification
{
    /// <summary>Creates a notification.</summary>
    /// <param name="title">The headline.</param>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    public AppNotification(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        Title = title;
    }

    /// <summary>The headline.</summary>
    public string Title { get; }

    /// <summary>The text under the headline.</summary>
    public string Body { get; init; } = "";

    /// <summary>A themed icon name from the icon theme (such as <c>dialog-information</c>), or null.</summary>
    public string? Icon { get; init; }

    /// <summary>
    /// Names the notification: showing another with the same id replaces it, and <see cref="AppShell.CloseNotificationAsync"/> closes it.
    /// Null picks a fresh id.
    /// </summary>
    public string? Id { get; init; }

    /// <summary>Runs on the UI thread when the user clicks the notification itself.</summary>
    public Action? Clicked { get; init; }

    /// <summary>Buttons under the text, each with the callback that runs on the UI thread when it is clicked.</summary>
    public IReadOnlyList<(string Label, Action Click)> Buttons { get; init; } = [];

    /// <summary>
    /// Whether the system shows the notification while this app is in front. macOS and iOS ask the app at that moment; false keeps it out of sight
    /// then. It does not postpone anything: a notification shown while the app is away appears either way. Linux and Windows show a notification
    /// whatever the app is doing and ignore this. The default is true.
    /// </summary>
    public bool ShowWhileAppInFront { get; init; } = true;
}

/// <summary>A menu of the application's menu bar: its title and what is under it.</summary>
/// <param name="Title">The name shown in the bar.</param>
/// <param name="Menu">The items under it.</param>
public sealed record MenuBarMenu(string Title, Menu Menu);

/// <summary>What a file or folder dialog starts with.</summary>
public sealed class FileDialogOptions
{
    /// <summary>The dialog's title; null uses the system's.</summary>
    public string? Title { get; init; }

    /// <summary>The folder the dialog opens in, as a local path; null lets the system choose.</summary>
    public string? Folder { get; init; }

    /// <summary>For saving: the name suggested in the file name field.</summary>
    public string? SuggestedName { get; init; }

    /// <summary>For opening: whether more than one file may be picked.</summary>
    public bool Multiple { get; init; }

    /// <summary>The kinds of file offered: each a name and glob patterns such as <c>*.png</c>. Empty offers all files.</summary>
    public IReadOnlyList<(string Name, IReadOnlyList<string> Globs)> Filters { get; init; } = [];

    /// <summary>The window the dialog belongs to, so the system can keep it on top; null for the app's main window. macOS shows the dialog as its own window and ignores it.</summary>
    public AppWindow? Parent { get; init; }

    /// <summary>
    /// For <see cref="AppShell.PickFilesAsync"/>, <see cref="AppShell.PickFolderAsync"/> and <see cref="AppShell.PickSaveFileAsync"/> on Android: keeps the app's access
    /// to the picked item across restarts where the document provider allows it, until <see cref="AppShell.ForgetAsync(AppFile)"/>. Android limits an app to a few
    /// hundred such grants. Ignored elsewhere (iOS keeps a security-scoped bookmark itself; desktops have paths).
    /// </summary>
    public bool Persist { get; init; }
}

/// <summary>A global keyboard shortcut: pressed anywhere on the desktop, it runs a callback in the app.</summary>
public sealed class Hotkey
{
    /// <summary>Creates a shortcut.</summary>
    /// <param name="id">A stable name for the shortcut, which the system uses to remember the user's choice of keys.</param>
    /// <param name="description">What it does, shown by the system when it asks the user to confirm or change the keys.</param>
    /// <param name="pressed">Runs on the UI thread when the shortcut is pressed.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public Hotkey(string id, string description, Action pressed)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(pressed);
        Id = id;
        Description = description;
        Pressed = pressed;
    }

    /// <summary>The stable name.</summary>
    public string Id { get; }

    /// <summary>What it does.</summary>
    public string Description { get; }

    /// <summary>Runs on the UI thread when the shortcut is pressed.</summary>
    public Action Pressed { get; }

    /// <summary>
    /// Runs on the UI thread when the keys are let go, for a key held down (push to talk). The GlobalShortcuts portal reports it as
    /// <c>Deactivated</c>. Windows reports presses only, so the platform polls the main key and calls this within about 15 ms of the release. macOS reports presses only and does not poll, so there it never runs. Null for none.
    /// </summary>
    public Action? Released { get; init; }

    /// <summary>
    /// The keys the app would like, in the portal's shortcut syntax (<c>CTRL+ALT+m</c>). The user can choose others on Linux. macOS has no
    /// chooser, so there it is required, and <c>CTRL</c> is the Control key, <c>ALT</c> Option and <c>META</c>/<c>CMD</c> Command.
    /// </summary>
    public string? PreferredTrigger { get; init; }
}

/// <summary>
/// The desktop services an app uses beyond its windows: notifications, file and folder dialogs, a tray icon, global hotkeys, screenshots. They
/// ride on the session bus and the desktop portals on Linux, AppKit on macOS and the Win32 shell on Windows. Every method that needs a service the session does not have throws
/// <see cref="ShellUnavailableException"/> (through the returned task) naming the service. On Linux a missing portal, notification server or tray host is a
/// <see cref="PortalUnavailableException"/> that says what to install, and a missing session bus is a plain <see cref="ShellUnavailableException"/>; nothing is skipped silently.
/// When the app runs headless the stand-ins answer instead (<see cref="IsSimulated"/>).
/// </summary>
/// <remarks>
/// Methods are called on the UI thread, and their tasks and callbacks complete on it, as long as the app keeps stepping its
/// <see cref="AppHost"/>. Reach it through <see cref="AppHost.Shell"/>.
/// <para>
/// Every <c>…Async</c> method takes a <see cref="CancellationToken"/> as its last parameter. Cancelling it completes the returned task as
/// canceled (<see cref="OperationCanceledException"/>) on the UI thread, and where the service allows it the request itself is withdrawn:
/// the portal requests (file dialogs, screenshot, shortcut binding) are closed through the portal's <c>Request.Close</c>, so the dialog goes away.
/// Where the operating system offers no way to stop the work (AppKit's and Windows' own file dialogs and region picker, notifications already handed to
/// the notification service, a tray item already created, a hotkey registration already made) the operation is not undone: the dialog stays until the user
/// closes it and its answer is dropped, a notification stays shown (use <see cref="CloseNotificationAsync"/>), and a tray item that was created after the
/// cancellation is removed again. A token that is already canceled throws before anything starts.
/// </para>
/// </remarks>
public sealed partial class AppShell : IDisposable
{
    private readonly AppHost _host;
    private readonly Dictionary<string, Action> _notificationActions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Action> _hotkeys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Action> _releases = new(StringComparer.Ordinal);
    private MacDesktop? _mac;
    private WindowsDesktop? _win;
    private IReadOnlyList<MenuBarMenu> _menuBar = [];
    private NotificationService? _notifications;
    private MobileShell? _mobile;
    private GlobalShortcutsSession? _shortcuts;
    private int _nextNotification;
    private bool _disposed;
    private SimulatedShell? _simulated;

    internal AppShell(AppHost host) => _host = host;

    /// <summary>
    /// True when this shell runs on stand-ins instead of the desktop: nothing is shown, and a test answers through the harness
    /// (<see cref="AppOptions.DesktopServices"/>). Notifications are recorded, the tray menu exists as a model, and file dialogs wait for an
    /// answer. Global shortcuts are accepted and can be pressed through the harness; screenshots throw <see cref="ShellUnavailableException"/>.
    /// </summary>
    public bool IsSimulated => _host.Options.DesktopServices switch
    {
        DesktopServicesMode.Simulated => true,
        DesktopServicesMode.Real => false,
        _ => _host.Platform.Backend == PlatformBackendKind.Headless && _host.Options.SessionBusAddress is null,
    };

    // The session bus, or the typed error a missing one deserves: a desktop with no bus has no portals or tray either.
    private DBusConnection SessionBus
    {
        get
        {
            try
            {
                return _host.Bus;
            }
            catch (DBusException ex) when (ex is not DBusServiceUnavailableException)
            {
                throw new ShellUnavailableException("Desktop services",
                    "a D-Bus session bus (DBUS_SESSION_BUS_ADDRESS is unset or unreachable), which the portals, notifications and tray ride on. Run inside a desktop session, or run the app headless to use the harness stand-ins", ex);
            }
        }
    }

    internal SimulatedShell Simulation => _simulated ??= new SimulatedShell();

    /// <summary>The tray item made by the last <see cref="ShowTrayAsync"/> and not yet disposed, or null. Dispose it to remove the item.</summary>
    public TrayHandle? Tray { get; private set; }

    // True once the app has shown a tray item, so the harness can report a removed one as hidden rather than as never made.
    internal bool TrayWasShown { get; private set; }

    /// <summary>
    /// True where every desktop has a menu bar the app fills (macOS, and Windows, where it sits at the top of the window); false on Linux, where
    /// only some desktops draw one. Use <see cref="IsMenuBarShown"/> to ask whether the menus are showing now.
    /// </summary>
    public static bool HasMenuBar => OperatingSystem.IsMacOS() || OperatingSystem.IsWindows();

    /// <summary>
    /// True where this app's notifications can carry buttons: Linux, macOS, and on Windows an app with a package identity (an MSIX or a sparse
    /// package; see <see cref="WindowsDesktop.HasPackageIdentity"/>). An unpackaged Windows app's notification with <see cref="AppNotification.Buttons"/>
    /// fails with <see cref="ShellUnavailableException"/>; use <see cref="AppNotification.Clicked"/> instead.
    /// </summary>
    public static bool NotificationButtons => !OperatingSystem.IsWindows() || WindowsDesktop.HasPackageIdentity;

    /// <summary>True when the app runs on Android or iOS, where the desktop shell services (tray, global hotkeys, file portals, screenshots) do not exist and fail with <see cref="ShellUnavailableException"/>.</summary>
    public static bool OnPhone => OnePlatform.RunningOn.Phone;

    private static bool OnMac => OperatingSystem.IsMacOS();

    private static bool OnWindows => OperatingSystem.IsWindows();

    private WindowsDesktop Windows => _win ??= CreateWindows();

    // The Win32 shell reports through Post as well, so every callback here runs on the UI thread.
    private WindowsDesktop CreateWindows()
    {
        var win = new WindowsDesktop(_host.Post);
        win.ActionInvoked += RunNotificationAction;
        win.Activated += RunHotkey;
        win.Deactivated += RunRelease;
        return win;
    }

    private MacDesktop Mac => _mac ??= CreateMac();

    // AppKit's callbacks reach the app through Post, so notification answers and hotkey presses run on the UI thread like every callback here.
    private MacDesktop CreateMac()
    {
        var mac = new MacDesktop(_host.Post);
        mac.ActionInvoked += RunNotificationAction;
        mac.Activated += RunHotkey;
        return mac;
    }

    /// <summary>
    /// Raised on the UI thread when the user clicks a notification or one of its buttons: the notification's id and the action, which is
    /// <c>default</c> for the notification itself and <c>button0</c>, <c>button1</c>… for <see cref="AppNotification.Buttons"/> in order. The
    /// callbacks on <see cref="AppNotification"/> run first. On Windows the click can arrive in a newly started process (Windows starts the app with the
    /// toast's arguments), so an app that was closed when the user clicked gets this event once its host is up, with no callback to run: give notifications
    /// an <see cref="AppNotification.Id"/> of your own to tell them apart then. A click is delivered once, whichever way Windows reported it.
    /// </summary>
    public event Action<string, string>? NotificationActivated;

    // Windows can report one click twice: to the running process through the toast's event, and as the launch arguments of a second process
    // that hands over to it. The pair is delivered once; a second report of the same pair from the other route inside this window is dropped.
    private const long SameClickMilliseconds = 5000;
    private (string Id, string Action, long Tick, bool Launch)? _lastClick;

    internal void RunNotificationAction(string id, string action) => DeliverAction(id, action, launch: false);

    // A toast click that reached the app as launch arguments: this process's own, or a second launch handed over to it.
    internal void RunLaunchedNotificationAction(string id, string action) => DeliverAction(id, action, launch: true);

    private void DeliverAction(string id, string action, bool launch)
    {
        var now = Environment.TickCount64;
        if (_lastClick is { } last && last.Id == id && last.Action == action && last.Launch != launch && now - last.Tick < SameClickMilliseconds)
        {
            _lastClick = null;
            return;
        }

        _lastClick = (id, action, now, launch);
        if (_notificationActions.TryGetValue(id + "\n" + action, out var click))
        {
            click();
        }

        NotificationActivated?.Invoke(id, action);
    }

    private void RunHotkey(string id, ulong timestamp)
    {
        if (_hotkeys.TryGetValue(id, out var pressed))
        {
            pressed();
        }
    }

    private void RunRelease(string id, ulong timestamp)
    {
        if (_releases.TryGetValue(id, out var released))
        {
            released();
        }
    }

    /// <summary>Shows a notification.</summary>
    /// <param name="notification">What to show.</param>
    /// <param name="cancellationToken">Stops waiting for the service. A notification the service already accepted stays shown.</param>
    /// <returns>A task that completes once the notification service has accepted it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="notification"/> is null.</exception>
    /// <exception cref="PortalUnavailableException">Neither the notification portal nor a notification server is on the session bus.</exception>
    /// <exception cref="ShellUnavailableException">There is no session bus.</exception>
    /// <exception cref="DBusException">The session bus is missing or the service refused.</exception>
    /// <exception cref="OnePlatform.Shell.NotificationsDisabledException">On Windows, notifications are turned off for this packaged app; <c>Setting</c> says which switch.</exception>
    /// <exception cref="OnePlatform.Shell.NotificationPermissionException">On Android and iOS, the user refused (or had refused) the permission to show notifications; <c>Status</c> says which.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task NotifyAsync(AppNotification notification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);
        return OnUi<int>(async ct =>
        {
            var id = notification.Id ?? "n" + (++_nextNotification).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var buttons = new List<NotificationButton>();
            foreach (var key in _notificationActions.Keys.Where(k => k.StartsWith(id + "\n", StringComparison.Ordinal)).ToArray())
            {
                _notificationActions.Remove(key);
            }

            if (notification.Clicked is { } clicked)
            {
                _notificationActions[id + "\ndefault"] = clicked;
            }

            for (var i = 0; i < notification.Buttons.Count; i++)
            {
                var action = "button" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                buttons.Add(new NotificationButton(notification.Buttons[i].Label, action));
                _notificationActions[id + "\n" + action] = notification.Buttons[i].Click;
            }

            var shown = new DesktopNotification
            {
                Id = id,
                Title = notification.Title,
                Body = notification.Body,
                IconName = notification.Icon,
                DefaultAction = notification.Clicked is null ? null : "default",
                Buttons = buttons,
                ShowWhileAppInFront = notification.ShowWhileAppInFront,
            };
            if (IsSimulated)
            {
                Simulation.Show(new SimulatedNotification(id, notification.Title, notification.Body, notification.Icon, notification.Clicked is not null,
                    [.. notification.Buttons.Select(b => b.Label)]));
            }
            else if (OnPhone)
            {
                await Mobile.ShowAsync(shown, ct).ConfigureAwait(false);
            }
            else if (OnMac)
            {
                await Mac.ShowAsync(shown).ConfigureAwait(false);
            }
            else if (OnWindows)
            {
                await Windows.ShowAsync(shown).ConfigureAwait(false);
            }
            else
            {
                await (await EnsureNotificationsAsync().ConfigureAwait(false)).ShowAsync(shown).ConfigureAwait(false);
            }

            return 0;
        }, cancellationToken, needsUi: OnPhone);
    }

    /// <summary>Closes a notification shown with <see cref="AppNotification.Id"/> set.</summary>
    /// <param name="id">The notification's id.</param>
    /// <param name="cancellationToken">Stops waiting for the service; a close request already sent is not taken back.</param>
    /// <returns>A task that completes when it is closed.</returns>
    /// <exception cref="PortalUnavailableException">No notification service is on the session bus.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task CloseNotificationAsync(string id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        return OnUi<int>(async _ =>
        {
            if (IsSimulated)
            {
                Simulation.Close(id);
                return 0;
            }

            if (OnPhone)
            {
                await Mobile.CloseAsync(id).ConfigureAwait(false);
                return 0;
            }

            if (OnMac)
            {
                await Mac.CloseAsync(id).ConfigureAwait(false);
                return 0;
            }

            if (OnWindows)
            {
                await Windows.CloseAsync(id).ConfigureAwait(false);
                return 0;
            }

            var service = await EnsureNotificationsAsync().ConfigureAwait(false);
            await service.CloseAsync(id).ConfigureAwait(false);
            return 0;
        }, cancellationToken, needsUi: OnPhone);
    }

    /// <summary>Asks the user to pick one or more files.</summary>
    /// <param name="options">The dialog's starting point; null for the defaults.</param>
    /// <param name="cancellationToken">Closes the dialog where the portal can (Linux); AppKit's and Windows' own dialogs stay until the user closes them, and their answer is dropped.</param>
    /// <returns>The chosen paths, or an empty list when the user cancelled.</returns>
    /// <exception cref="PortalUnavailableException">The FileChooser portal is not on the session bus.</exception>
    /// <exception cref="ShellUnavailableException">On a phone, the system picker could not be shown. Phones answer with copies in the app's cache folder; <see cref="PickFilesAsync"/> reads the picked files in place.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled. A user who closes the dialog is not an error: see the return value.</exception>
    public Task<IReadOnlyList<string>> OpenFilesAsync(FileDialogOptions? options = null, CancellationToken cancellationToken = default) =>
        OnPhone ? PhoneOpenPathsAsync(options, cancellationToken) : OnUi<IReadOnlyList<string>>(async ct => IsSimulated ? await Simulation.AskAsync(SimulatedDialogKind.OpenFiles, options ?? new(), ct).ConfigureAwait(false) ?? []
            : OnMac ? Paths(await Mac.OpenFileAsync(Chooser(options)).ConfigureAwait(false))
            : OnWindows ? Paths(await Windows.OpenFileAsync(Chooser(options)).ConfigureAwait(false))
            : Paths(await new FileChooserPortal(SessionBus).OpenFileAsync(Chooser(options), ct).ConfigureAwait(false)), cancellationToken, needsUi: true);

    /// <summary>Asks the user to pick a folder.</summary>
    /// <param name="options">The dialog's starting point; null for the defaults.</param>
    /// <param name="cancellationToken">Closes the dialog where the portal can (Linux); AppKit's and Windows' own dialogs stay until the user closes them, and their answer is dropped.</param>
    /// <returns>The chosen path, or null when the user cancelled.</returns>
    /// <exception cref="PortalUnavailableException">The FileChooser portal is not on the session bus.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled. A user who closes the dialog is not an error: see the return value.</exception>
    public Task<string?> OpenFolderAsync(FileDialogOptions? options = null, CancellationToken cancellationToken = default) =>
        OnPhone ? PhoneNoPath<string?>(nameof(OpenFolderAsync), nameof(PickFolderAsync)) : OnUi<string?>(async ct => IsSimulated ? SimulatedShell.First(await Simulation.AskAsync(SimulatedDialogKind.OpenFolder, options ?? new(), ct).ConfigureAwait(false)) : (OnMac ? Paths(await Mac.OpenFolderAsync(Chooser(options)).ConfigureAwait(false))
            : OnWindows ? Paths(await Windows.OpenFolderAsync(Chooser(options)).ConfigureAwait(false))
            : Paths(await new FileChooserPortal(SessionBus).OpenFolderAsync(Chooser(options), ct).ConfigureAwait(false))).FirstOrDefault(), cancellationToken, needsUi: true);

    /// <summary>Asks the user where to save a file.</summary>
    /// <param name="options">The dialog's starting point; null for the defaults.</param>
    /// <param name="cancellationToken">Closes the dialog where the portal can (Linux); AppKit's and Windows' own dialogs stay until the user closes them, and their answer is dropped.</param>
    /// <returns>The chosen path, or null when the user cancelled.</returns>
    /// <exception cref="PortalUnavailableException">The FileChooser portal is not on the session bus.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled. A user who closes the dialog is not an error: see the return value.</exception>
    public Task<string?> SaveFileAsync(FileDialogOptions? options = null, CancellationToken cancellationToken = default) =>
        OnPhone ? PhoneNoPath<string?>(nameof(SaveFileAsync), nameof(PickSaveFileAsync)) : OnUi<string?>(async ct => IsSimulated ? SimulatedShell.First(await Simulation.AskAsync(SimulatedDialogKind.Save, options ?? new(), ct).ConfigureAwait(false)) : (OnMac ? Paths(await Mac.SaveFileAsync(Chooser(options)).ConfigureAwait(false))
            : OnWindows ? Paths(await Windows.SaveFileAsync(Chooser(options)).ConfigureAwait(false))
            : Paths(await new FileChooserPortal(SessionBus).SaveFileAsync(Chooser(options), ct).ConfigureAwait(false))).FirstOrDefault(), cancellationToken, needsUi: true);

    /// <summary>Puts an icon with a menu in the system tray. Picking an item runs its callback on the UI thread. An icon shown before is removed first.</summary>
    /// <param name="title">The tooltip title.</param>
    /// <param name="iconName">A themed icon name from the icon theme (on Linux, used only when the app has no icon of its own or the theme has the name: the app's icon from <see cref="AppOptions.Icon"/> or <c>OneAppIcon</c> is published as pixels); on macOS a path to an image file, a name <c>NSImage</c> knows, or else the app's own icon; on Windows a path to an .ico or .png file, or else the app's own icon.</param>
    /// <param name="menu">The menu shown when the icon is clicked.</param>
    /// <param name="cancellationToken">Stops waiting. An item created after the cancellation is removed again.</param>
    /// <returns>The item, also available as <see cref="Tray"/>. Keep it to change the menu or icon, and dispose it to remove the item.</returns>
    /// <exception cref="PortalUnavailableException">No StatusNotifierWatcher (a tray) is on the session bus.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task<TrayHandle> ShowTrayAsync(string title, string iconName, IReadOnlyList<TrayMenuItem> menu, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(iconName);
        ArgumentNullException.ThrowIfNull(menu);
        return OnUi<TrayHandle>(
            async _ =>
            {
                Tray?.Dispose();
                Tray = null;
                TrayHandle handle;
                if (IsSimulated)
                {
                    handle = new TrayHandle(this, (_, _, _) => new SimulatedShell.NoopTray(), null, title, iconName, menu);
                }
                else if (OnMac)
                {
                    handle = new TrayHandle(this, (t, i, m) => Mac.ShowStatusItem(t, i, m), null, title, iconName, menu);
                }
                else if (OnWindows)
                {
                    // The shell wants an .ico or .png file; any other name means the application's own icon.
                    handle = new TrayHandle(this, (t, i, m) => Windows.ShowTrayIcon(t, File.Exists(i) ? i : null, m), null, title, iconName, menu);
                }
                else
                {
                    // The app's own pictures are published as pixels; the themed name goes along only when the theme has it, because a host that
                    // cannot find a name may draw nothing instead of falling back to the pixels.
                    var icon = _host.Icon is { } pictures
                        ? await TrayIcon.CreateAsync(SessionBus, _host.Options.AppId, title, pictures, AppIcon.IsInstalled(iconName) ? iconName : null).ConfigureAwait(false)
                        : await TrayIcon.CreateAsync(SessionBus, _host.Options.AppId, title, iconName).ConfigureAwait(false);
                    icon.SetMenu(menu);
                    handle = new TrayHandle(this, null, icon, title, iconName, menu);
                }

                TrayWasShown = true;
                return Tray = handle;
            },
            cancellationToken,
            discard: h => h.Dispose());
    }

    /// <summary>
    /// Registers global shortcuts through the desktop's GlobalShortcuts portal. The user may be asked to confirm the keys, and may have chosen
    /// others; the returned shortcuts say what is bound.
    /// </summary>
    /// <param name="hotkeys">The shortcuts.</param>
    /// <param name="cancellationToken">Closes the portal's confirmation where it can (Linux). A binding the system already made stays until the app exits.</param>
    /// <returns>The shortcuts as the system bound them, with <see cref="GlobalShortcut.TriggerDescription"/> set.</returns>
    /// <exception cref="PortalUnavailableException">The GlobalShortcuts portal is not on the session bus.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task<IReadOnlyList<GlobalShortcut>> BindHotkeysAsync(IReadOnlyList<Hotkey> hotkeys, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hotkeys);
        return OnUi<IReadOnlyList<GlobalShortcut>>(async ct =>
        {
            var request = new List<GlobalShortcut>();
            foreach (var h in hotkeys)
            {
                _hotkeys[h.Id] = h.Pressed;
                if (h.Released is { } released)
                {
                    _releases[h.Id] = released;
                }
                else
                {
                    _releases.Remove(h.Id);
                }

                request.Add(new GlobalShortcut { Id = h.Id, Description = h.Description, PreferredTrigger = h.PreferredTrigger });
            }

            if (IsSimulated)
            {
                return [.. request.Select(r => new GlobalShortcut { Id = r.Id, Description = r.Description, PreferredTrigger = r.PreferredTrigger, TriggerDescription = r.PreferredTrigger ?? "" })];
            }

            if (OnMac)
            {
                return await Mac.BindAsync(request).ConfigureAwait(false);
            }

            if (OnWindows)
            {
                return await Windows.BindAsync(request).ConfigureAwait(false);
            }

            if (_shortcuts is null)
            {
                var session = await GlobalShortcutsSession.CreateAsync(SessionBus, ct).ConfigureAwait(false);
                session.Activated += RunHotkey;
                session.Deactivated += RunRelease;
                _shortcuts = session;
            }

            return await _shortcuts.BindAsync(request, PortalParentOf(_host.MainWindow), ct).ConfigureAwait(false);
        }, cancellationToken);
    }

    /// <summary>Takes a screenshot of the desktop through the Screenshot portal. On Windows there is no such portal: the interactive form lets the user drag a region, and the other captures only the app's own main window.</summary>
    /// <param name="interactive">True lets the user choose the area; false captures at once.</param>
    /// <param name="cancellationToken">Closes the portal's request (Linux). Windows' region picker stays until the user finishes it and its image is dropped.</param>
    /// <returns>The image's local path, or null when the user cancelled.</returns>
    /// <exception cref="PortalUnavailableException">The Screenshot portal is not on the session bus.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task<string?> TakeScreenshotAsync(bool interactive = false, CancellationToken cancellationToken = default) =>
        OnUi<string?>(async ct =>
        {
            if (IsSimulated)
            {
                throw new ShellUnavailableException("Screenshots", "a desktop session; this app runs headless, so there is no screen to capture. Capture the app's own window with the harness 'capture' verb");
            }

            if (OnMac)
            {
                throw new ShellUnavailableException("Screenshots", "macOS lets an app capture the screen only with the user's Screen Recording permission (System Settings, Privacy & Security), which the app cannot grant itself");
            }

            if (OnWindows)
            {
                // Windows has no portal that hands over the desktop. The user's own region pick copies pixels only after they choose it, and
                // the unattended form captures only this app's own main window, so no other program's pixels are ever read.
                var image = interactive
                    ? await Windows.CaptureRegionAsync().ConfigureAwait(false)
                    : Windows.CaptureWindow(_host.MainWindow.Window);
                if (image is null)
                {
                    return null;
                }

                var file = Path.Combine(Path.GetTempPath(), "screenshot-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture) + ".png");
                await File.WriteAllBytesAsync(file, image.ToPng(), ct).ConfigureAwait(false);
                return file;
            }

            var uri = await new ScreenshotPortal(SessionBus).TakeAsync(interactive, PortalParentOf(_host.MainWindow), ct).ConfigureAwait(false);
            return uri is null ? null : new Uri(uri).LocalPath;
        }, cancellationToken);

    /// <summary>
    /// Sets the application's menus in the menu bar, after the application menu the system keeps (About, Hide, Quit). Items run their callbacks
    /// on the UI thread; a shortcut such as <c>Ctrl+S</c> uses Command on macOS. Calling it again replaces the menus.
    /// </summary>
    /// <param name="menus">The menus, left to right: a title and the items under it. A <see cref="MenuItem"/> without a callback shows greyed out.</param>
    /// <exception cref="ArgumentNullException"><paramref name="menus"/> is null.</exception>
    /// <remarks>
    /// On Linux the menus go to the desktop's global menu (KDE Plasma's Global Menu widget or titlebar button) while one is running, and the call
    /// never fails for lack of one: <see cref="IsMenuBarShown"/> says whether the menus are showing, and <see cref="MenuBarShownChanged"/> when that
    /// changes, so the app can draw its own strip in the page only while they are not. Item labels, check marks and enabled state follow a later call.
    /// A headless app keeps the menus as a model on every system and never reaches the real menu bar.
    /// </remarks>
    public void SetMenuBar(IReadOnlyList<MenuBarMenu> menus)
    {
        ArgumentNullException.ThrowIfNull(menus);
        _menuBar = [.. menus];
        if (!OnMac && !OnWindows)
        {
            SetLinuxMenuBar();
            return;
        }

        if (IsSimulated)
        {
            // A headless app has no system menu bar to give the menus to; the model above is what the harness lists and drives.
            return;
        }

        var native = Natives();
        if (OnWindows)
        {
            Windows.SetMenuBar(_host.MainWindow.Window, native);
            return;
        }

        Mac.SetMenuBar(native);
    }

    internal void Forget(TrayHandle handle)
    {
        if (ReferenceEquals(Tray, handle))
        {
            Tray = null;
        }
    }

    internal MacDesktop? MacOrNull => OnMac ? Mac : null;

    internal WindowsDesktop? WindowsOrNull => OnWindows ? Windows : null;

    // The menus last given to SetMenuBar and the hotkeys last bound, for the harness.
    internal IReadOnlyList<MenuBarMenu> MenuBarModel => _menuBar;

    // The tray item's screen rectangle on Windows, or null when no item is shown or the shell keeps it in the overflow flyout.
    internal (int X, int Y, int Width, int Height)? TrayBounds() => OnWindows && Tray is not null ? Windows.GetTrayBounds() : null;

    // Runs the tray menu item at a label path without opening the menu (Windows); the item's label, or null when no enabled item is there.
    internal string? ChooseTrayItem(IReadOnlyList<string> path) =>
        Tray is null || path.Count == 0 ? null
        : IsSimulated ? SimulatedShell.ChooseTrayItem(Tray.Menu, path)
        : OnWindows ? Windows.ChooseTrayItem(path) : null;

    internal bool PressHotkeyById(string id)
    {
        if (!_hotkeys.TryGetValue(id, out var pressed))
        {
            return false;
        }

        pressed();
        return true;
    }

    private static TrayMenuItem Native(MenuItem i) =>
        new() { Label = i.Label, Enabled = i.Enabled, Checked = i.Checked, Shortcut = i.Shortcut, Click = i.Click, IsSeparator = i.IsSeparator };

    /// <summary>Removes the tray icon, closes the shortcut session and the notification service.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DisposeGlobalMenu();
        Tray?.Dispose();
        _mac?.Dispose();
        _win?.Dispose();
        _shortcuts?.Dispose();
        _notifications?.Dispose();
        _mobile?.Dispose();
        _push?.Dispose();
        _print?.Dispose();
    }

    private async Task<NotificationService> EnsureNotificationsAsync()
    {
        if (_notifications is { } existing)
        {
            return existing;
        }

        var service = await NotificationService.CreateAsync(SessionBus, _host.Options.Title).ConfigureAwait(false);
        service.ActionInvoked += (id, action) =>
        {
            if (_notificationActions.TryGetValue(id + "\n" + action, out var click))
            {
                click();
            }
        };
        return _notifications = service;
    }

    // The handle a portal or system dialog takes to stay on top of a window (Window.GetPortalParent). The Wayland export talks to the compositor, so
    // it is asked on the UI thread only; a call from another thread gets a dialog with no parent, which every system accepts.
    private string PortalParentOf(AppWindow? parent) =>
        !OnPhone && (parent ?? _host.MainWindow) is { IsClosed: false } window && !IsSimulated && _host.IsOnUiThread ? window.Window.GetPortalParent() : "";

    private static List<string> Paths(FileChooserResult r) => r.Cancelled ? [] : [.. r.Paths];

    // "image/*" and "video/*" when every pattern is an extension of one of those families (what an accept="image/*" input expands to); none otherwise.
    private static List<string> MediaFamilies(IReadOnlyList<string> globs)
    {
        var families = new List<string>();
        foreach (var glob in globs)
        {
            if (!glob.StartsWith("*.", StringComparison.Ordinal) || glob.Length < 3)
            {
                return [];
            }

            var type = OneApp.Rendering.MediaTypes.Of("x" + glob[1..]);
            var family = type.StartsWith("image/", StringComparison.Ordinal) ? "image/*" : type.StartsWith("video/", StringComparison.Ordinal) ? "video/*" : null;
            if (family is null)
            {
                return [];
            }

            if (!families.Contains(family))
            {
                families.Add(family);
            }
        }

        return families;
    }

    private FileChooserOptions Chooser(FileDialogOptions? o)
    {
        o ??= new FileDialogOptions();
        var filters = new List<FileFilter>();
        foreach (var (name, globs) in o.Filters)
        {
            // A phone's photo picker takes image and video families, not a list of extensions, so a filter made only of those is given as the families.
            var families = OnPhone ? MediaFamilies(globs) : [];
            filters.Add(families.Count > 0 ? new FileFilter { Name = name, Globs = [], MimeTypes = families } : new FileFilter { Name = name, Globs = globs });
        }

        if (OnPhone && filters.Count > 1)
        {
            // A phone's picker takes one set of types and has no filter menu, so an "All files" choice beside the real filter would lift the restriction.
            filters.RemoveAll(f => f.Globs.Contains("*"));
        }

        return new FileChooserOptions
        {
            Title = o.Title,
            Multiple = o.Multiple,
            CurrentFolder = o.Folder,
            CurrentName = o.SuggestedName,
            Filters = filters,
            ParentWindow = PortalParentOf(o.Parent),
        };
    }

    // Runs the service call and hands the result back on the UI thread, whatever thread the bus completed it on, so callers can await it
    // and go on touching windows. Cancelling completes the task at once; `discard` undoes a result that arrives after that.
    private Task<T> OnUi<T>(Func<CancellationToken, Task<T>> call, CancellationToken cancellationToken, Action<T>? discard = null, bool needsUi = false, [System.Runtime.CompilerServices.CallerMemberName] string? caller = null)
    {
        if (OnPhone && caller is not null and not ("NotifyAsync" or "CloseNotificationAsync"))
        {
            // A phone has none of these desktop services; the portals and tray protocols they would use are not there.
            return Task.FromException<T>(new ShellUnavailableException(caller.Replace("Async", "", StringComparison.Ordinal),
                "a desktop; this service does not exist on a phone or tablet, so ask the user in the page instead"));
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<T>(cancellationToken);
        }

        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if ((OnWindows || OnMac || needsUi) && !_host.IsOnUiThread)
        {
            // The Win32 and Cocoa services create windows and hooks on the calling thread, so a caller on a thread that never pumps would bind
            // a hotkey nothing delivers. Start the call on the UI thread instead; the result still comes back there.
            if (cancellationToken.CanBeCanceled)
            {
                cancellationToken.Register(() => _host.Post(() => done.TrySetCanceled(cancellationToken)));
            }

            _host.Post(() => Start(call, discard, done, cancellationToken));
            return done.Task;
        }

        Start(call, discard, done, cancellationToken);
        return done.Task;
    }

    private void Start<T>(Func<CancellationToken, Task<T>> call, Action<T>? discard, TaskCompletionSource<T> done, CancellationToken cancellationToken)
    {
        if (done.Task.IsCompleted)
        {
            return;
        }

        Task<T> task;
        try
        {
            task = call(cancellationToken);
        }
        catch (Exception ex)
        {
            done.TrySetException(ex);
            return;
        }

        var registration = cancellationToken.CanBeCanceled
            ? cancellationToken.Register(() => _host.Post(() => done.TrySetCanceled(cancellationToken)))
            : default;
        task.ContinueWith(
            t => _host.Post(() =>
            {
                registration.Dispose();
                if (t.IsFaulted)
                {
                    done.TrySetException(t.Exception!.InnerExceptions);
                }
                else if (t.IsCanceled)
                {
                    done.TrySetCanceled(cancellationToken);
                }
                else if (!done.TrySetResult(t.Result))
                {
                    discard?.Invoke(t.Result);
                }
            }),
            TaskScheduler.Default);
    }
}

/// <summary>
/// A tray item the app made with <see cref="AppShell.ShowTrayAsync"/>. Keep it to change the item's menu or icon, and dispose it to remove the
/// item from the tray. Call its members on the UI thread.
/// </summary>
public sealed class TrayHandle : IDisposable
{
    private readonly AppShell _shell;
    private readonly Func<string, string, IReadOnlyList<TrayMenuItem>, IDisposable>? _show;
    private IDisposable? _native;
    private readonly string _title;
    private string _iconName;
    private IReadOnlyList<TrayMenuItem> _menu;
    private bool _disposed;

    internal TrayHandle(AppShell shell, Func<string, string, IReadOnlyList<TrayMenuItem>, IDisposable>? show, TrayIcon? icon, string title, string iconName, IReadOnlyList<TrayMenuItem> menu)
    {
        _shell = shell;
        _show = show;
        Icon = icon;
        _title = title;
        _iconName = iconName;
        _menu = menu;
        _native = show?.Invoke(title, iconName, menu);
    }

    /// <summary>The StatusNotifier item behind this handle on Linux, for its click events and tooltip; null on other desktops.</summary>
    public TrayIcon? Icon { get; }

    /// <summary>True once <see cref="Dispose"/> has removed the item.</summary>
    public bool IsDisposed => _disposed;

    // The menu last given, for the harness.
    internal IReadOnlyList<TrayMenuItem> Menu => _menu;

    /// <summary>Replaces the menu shown when the icon is clicked. On macOS and Windows the item is removed and shown again with the new menu.</summary>
    /// <param name="menu">The new menu.</param>
    /// <exception cref="ArgumentNullException"><paramref name="menu"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">The item was removed.</exception>
    public void SetMenu(IReadOnlyList<TrayMenuItem> menu)
    {
        ArgumentNullException.ThrowIfNull(menu);
        ObjectDisposedException.ThrowIf(_disposed, this);
        _menu = menu;
        if (Icon is { } icon)
        {
            icon.SetMenu(menu);
            return;
        }

        Reshow();
    }

    /// <summary>Replaces the icon. The name means what it means for <see cref="AppShell.ShowTrayAsync"/>. On macOS and Windows the item is removed and shown again.</summary>
    /// <param name="iconName">The new icon.</param>
    /// <exception cref="ArgumentNullException"><paramref name="iconName"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">The item was removed.</exception>
    public void SetIcon(string iconName)
    {
        ArgumentNullException.ThrowIfNull(iconName);
        ObjectDisposedException.ThrowIf(_disposed, this);
        _iconName = iconName;
        if (Icon is { } icon)
        {
            icon.SetIcon(iconName);
            return;
        }

        Reshow();
    }

    /// <summary>Removes the item from the tray. Safe to call more than once.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        (_native ?? Icon)?.Dispose();
        _native = null;
        _shell.Forget(this);
    }

    private void Reshow()
    {
        _native?.Dispose();
        _native = _show!(_title, _iconName, _menu);
    }
}
