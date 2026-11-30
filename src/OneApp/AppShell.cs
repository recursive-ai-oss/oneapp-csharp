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

    /// <summary>The window the dialog belongs to, so the system can keep it on top; null for none. macOS shows the dialog as its own window and ignores it.</summary>
    public AppWindow? Parent { get; init; }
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
/// <see cref="DBusServiceUnavailableException"/> (through the returned task) naming the service; nothing is skipped silently.
/// </summary>
/// <remarks>
/// Methods are called on the UI thread, and their tasks and callbacks complete on it, as long as the app keeps stepping its
/// <see cref="AppHost"/>. Reach it through <see cref="AppHost.Shell"/>.
/// </remarks>
public sealed class AppShell : IDisposable
{
    private readonly AppHost _host;
    private readonly Dictionary<string, Action> _notificationActions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Action> _hotkeys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Action> _releases = new(StringComparer.Ordinal);
    private MacDesktop? _mac;
    private WindowsDesktop? _win;
    private IReadOnlyList<MenuBarMenu> _menuBar = [];
    private NotificationService? _notifications;
    private GlobalShortcutsSession? _shortcuts;
    private int _nextNotification;
    private bool _disposed;

    internal AppShell(AppHost host) => _host = host;

    /// <summary>The tray icon made by <see cref="ShowTrayAsync"/> on a desktop with a StatusNotifier tray (Linux), or null.</summary>
    public TrayIcon? Tray { get; private set; }

    /// <summary>The tray item made by <see cref="ShowTrayAsync"/> on any desktop, or null. Dispose it to remove the item.</summary>
    public IDisposable? TrayHandle { get; private set; }

    /// <summary>True where the desktop has a menu bar the app fills (macOS, and Windows, where it sits at the top of the window); false elsewhere, where <see cref="SetMenuBar"/> throws.</summary>
    public static bool HasMenuBar => OperatingSystem.IsMacOS() || OperatingSystem.IsWindows();

    /// <summary>
    /// True where a notification can carry buttons (Linux and macOS). Windows shows a balloon toast that can only be clicked as a whole, so a
    /// notification with <see cref="AppNotification.Buttons"/> fails there with <see cref="ShellUnavailableException"/>; use
    /// <see cref="AppNotification.Clicked"/> instead.
    /// </summary>
    public static bool NotificationButtons => !OperatingSystem.IsWindows();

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

    private void RunNotificationAction(string id, string action)
    {
        if (_notificationActions.TryGetValue(id + "\n" + action, out var click))
        {
            click();
        }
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
    /// <returns>A task that completes once the notification service has accepted it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="notification"/> is null.</exception>
    /// <exception cref="DBusServiceUnavailableException">Neither the notification portal nor a notification server is on the session bus.</exception>
    /// <exception cref="DBusException">The session bus is missing or the service refused.</exception>
    /// <exception cref="OnePlatform.Shell.NotificationsDisabledException">On Windows, notifications are turned off for this packaged app; <c>Setting</c> says which switch.</exception>
    public Task NotifyAsync(AppNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        return OnUi<int>(async () =>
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
            };
            if (OnMac)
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
        });
    }

    /// <summary>Closes a notification shown with <see cref="AppNotification.Id"/> set.</summary>
    /// <param name="id">The notification's id.</param>
    /// <returns>A task that completes when it is closed.</returns>
    /// <exception cref="DBusServiceUnavailableException">No notification service is on the session bus.</exception>
    public Task CloseNotificationAsync(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return OnUi<int>(async () =>
        {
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
        });
    }

    /// <summary>Asks the user to pick one or more files.</summary>
    /// <param name="options">The dialog's starting point; null for the defaults.</param>
    /// <returns>The chosen paths, or an empty list when the user cancelled.</returns>
    /// <exception cref="DBusServiceUnavailableException">The FileChooser portal is not on the session bus.</exception>
    public Task<IReadOnlyList<string>> OpenFilesAsync(FileDialogOptions? options = null) =>
        OnUi<IReadOnlyList<string>>(async () => OnMac ? Paths(await Mac.OpenFileAsync(Chooser(options)).ConfigureAwait(false))
            : OnWindows ? Paths(await Windows.OpenFileAsync(Chooser(options)).ConfigureAwait(false))
            : Paths(await new FileChooserPortal(_host.Bus).OpenFileAsync(Chooser(options)).ConfigureAwait(false)));

    /// <summary>Asks the user to pick a folder.</summary>
    /// <param name="options">The dialog's starting point; null for the defaults.</param>
    /// <returns>The chosen path, or null when the user cancelled.</returns>
    /// <exception cref="DBusServiceUnavailableException">The FileChooser portal is not on the session bus.</exception>
    public Task<string?> OpenFolderAsync(FileDialogOptions? options = null) =>
        OnUi<string?>(async () => (OnMac ? Paths(await Mac.OpenFolderAsync(Chooser(options)).ConfigureAwait(false))
            : OnWindows ? Paths(await Windows.OpenFolderAsync(Chooser(options)).ConfigureAwait(false))
            : Paths(await new FileChooserPortal(_host.Bus).OpenFolderAsync(Chooser(options)).ConfigureAwait(false))).FirstOrDefault());

    /// <summary>Asks the user where to save a file.</summary>
    /// <param name="options">The dialog's starting point; null for the defaults.</param>
    /// <returns>The chosen path, or null when the user cancelled.</returns>
    /// <exception cref="DBusServiceUnavailableException">The FileChooser portal is not on the session bus.</exception>
    public Task<string?> SaveFileAsync(FileDialogOptions? options = null) =>
        OnUi<string?>(async () => (OnMac ? Paths(await Mac.SaveFileAsync(Chooser(options)).ConfigureAwait(false))
            : OnWindows ? Paths(await Windows.SaveFileAsync(Chooser(options)).ConfigureAwait(false))
            : Paths(await new FileChooserPortal(_host.Bus).SaveFileAsync(Chooser(options)).ConfigureAwait(false))).FirstOrDefault());

    /// <summary>Puts an icon with a menu in the system tray. Picking an item runs its callback on the UI thread.</summary>
    /// <param name="title">The tooltip title.</param>
    /// <param name="iconName">A themed icon name from the icon theme; on macOS a path to an image file, a name <c>NSImage</c> knows, or else the app's own icon.</param>
    /// <param name="menu">The menu shown when the icon is clicked.</param>
    /// <returns>The item, also available as <see cref="TrayHandle"/>; dispose it to remove it. On Linux it is the <see cref="TrayIcon"/>, also in <see cref="Tray"/>.</returns>
    /// <exception cref="DBusServiceUnavailableException">No StatusNotifierWatcher (a tray) is on the session bus.</exception>
    public Task<IDisposable> ShowTrayAsync(string title, string iconName, IReadOnlyList<TrayMenuItem> menu)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(iconName);
        ArgumentNullException.ThrowIfNull(menu);
        return OnUi<IDisposable>(async () =>
        {
            TrayHandle?.Dispose();
            Tray = null;
            if (OnMac)
            {
                return TrayHandle = Mac.ShowStatusItem(title, iconName, menu);
            }

            if (OnWindows)
            {
                // The shell wants an .ico or .png file; any other name means the application's own icon.
                return TrayHandle = Windows.ShowTrayIcon(title, File.Exists(iconName) ? iconName : null, menu);
            }

            var icon = await TrayIcon.CreateAsync(_host.Bus, _host.Options.AppId, title, iconName).ConfigureAwait(false);
            icon.SetMenu(menu);
            Tray = icon;
            return TrayHandle = icon;
        });
    }

    /// <summary>
    /// Registers global shortcuts through the desktop's GlobalShortcuts portal. The user may be asked to confirm the keys, and may have chosen
    /// others; the returned shortcuts say what is bound.
    /// </summary>
    /// <param name="hotkeys">The shortcuts.</param>
    /// <returns>The shortcuts as the system bound them, with <see cref="GlobalShortcut.TriggerDescription"/> set.</returns>
    /// <exception cref="DBusServiceUnavailableException">The GlobalShortcuts portal is not on the session bus.</exception>
    public Task<IReadOnlyList<GlobalShortcut>> BindHotkeysAsync(IReadOnlyList<Hotkey> hotkeys)
    {
        ArgumentNullException.ThrowIfNull(hotkeys);
        return OnUi<IReadOnlyList<GlobalShortcut>>(async () =>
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
                var session = await GlobalShortcutsSession.CreateAsync(_host.Bus).ConfigureAwait(false);
                session.Activated += RunHotkey;
                session.Deactivated += RunRelease;
                _shortcuts = session;
            }

            return await _shortcuts.BindAsync(request).ConfigureAwait(false);
        });
    }

    /// <summary>Takes a screenshot of the desktop through the Screenshot portal. On Windows there is no such portal: the interactive form lets the user drag a region, and the other captures only the app's own main window.</summary>
    /// <param name="interactive">True lets the user choose the area; false captures at once.</param>
    /// <returns>The image's local path, or null when the user cancelled.</returns>
    /// <exception cref="DBusServiceUnavailableException">The Screenshot portal is not on the session bus.</exception>
    public Task<string?> TakeScreenshotAsync(bool interactive = false) =>
        OnUi<string?>(async () =>
        {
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
                await File.WriteAllBytesAsync(file, image.ToPng()).ConfigureAwait(false);
                return file;
            }

            var uri = await new ScreenshotPortal(_host.Bus).TakeAsync(interactive).ConfigureAwait(false);
            return uri is null ? null : new Uri(uri).LocalPath;
        });

    /// <summary>
    /// Sets the application's menus in the menu bar, after the application menu the system keeps (About, Hide, Quit). Items run their callbacks
    /// on the UI thread; a shortcut such as <c>Ctrl+S</c> uses Command on macOS. Calling it again replaces the menus.
    /// </summary>
    /// <param name="menus">The menus, left to right: a title and the items under it. A <see cref="MenuItem"/> without a callback shows greyed out.</param>
    /// <exception cref="ArgumentNullException"><paramref name="menus"/> is null.</exception>
    /// <exception cref="ShellUnavailableException">The desktop has no menu bar the app fills (see <see cref="HasMenuBar"/>).</exception>
    public void SetMenuBar(IReadOnlyList<MenuBarMenu> menus)
    {
        ArgumentNullException.ThrowIfNull(menus);
        if (!OnMac && !OnWindows)
        {
            throw new ShellUnavailableException("Menu bar", "this desktop has no application menu bar; use AppHost.ShowMenu for menus inside the window");
        }

        _menuBar = [.. menus];
        var native = menus.Select(m => new OnePlatform.Shell.NativeMenu(m.Title, [.. m.Menu.Items.Select(Native)])).ToList();
        if (OnWindows)
        {
            Windows.SetMenuBar(_host.MainWindow.Window, native);
            return;
        }

        Mac.SetMenuBar(native);
    }

    internal MacDesktop? MacOrNull => OnMac ? Mac : null;

    internal WindowsDesktop? WindowsOrNull => OnWindows ? Windows : null;

    // The menus last given to SetMenuBar and the hotkeys last bound, for the harness.
    internal IReadOnlyList<MenuBarMenu> MenuBarModel => _menuBar;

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
        TrayHandle?.Dispose();
        _mac?.Dispose();
        _win?.Dispose();
        _shortcuts?.Dispose();
        _notifications?.Dispose();
    }

    private async Task<NotificationService> EnsureNotificationsAsync()
    {
        if (_notifications is { } existing)
        {
            return existing;
        }

        var service = await NotificationService.CreateAsync(_host.Bus, _host.Options.Title).ConfigureAwait(false);
        service.ActionInvoked += (id, action) =>
        {
            if (_notificationActions.TryGetValue(id + "\n" + action, out var click))
            {
                click();
            }
        };
        return _notifications = service;
    }

    private static List<string> Paths(FileChooserResult r) => r.Cancelled ? [] : [.. r.Paths];

    private static FileChooserOptions Chooser(FileDialogOptions? o)
    {
        o ??= new FileDialogOptions();
        var filters = new List<FileFilter>();
        foreach (var (name, globs) in o.Filters)
        {
            filters.Add(new FileFilter { Name = name, Globs = globs });
        }

        return new FileChooserOptions
        {
            Title = o.Title,
            Multiple = o.Multiple,
            CurrentFolder = o.Folder,
            CurrentName = o.SuggestedName,
            Filters = filters,
            ParentWindow = OperatingSystem.IsWindows() && o.Parent is { IsClosed: false } parent ? "win32:" + parent.Window.NativeHandle.Window.ToString("x", System.Globalization.CultureInfo.InvariantCulture) : "",
        };
    }

    // Runs the service call and hands the result back on the UI thread, whatever thread the bus completed it on, so callers can await it
    // and go on touching windows.
    private Task<T> OnUi<T>(Func<Task<T>> call)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<T> task;
        try
        {
            task = call();
        }
        catch (Exception ex)
        {
            done.SetException(ex);
            return done.Task;
        }

        task.ContinueWith(
            t => _host.Post(() =>
            {
                if (t.IsFaulted)
                {
                    done.SetException(t.Exception!.InnerExceptions);
                }
                else if (t.IsCanceled)
                {
                    done.SetCanceled();
                }
                else
                {
                    done.SetResult(t.Result);
                }
            }),
            TaskScheduler.Default);
        return done.Task;
    }
}
