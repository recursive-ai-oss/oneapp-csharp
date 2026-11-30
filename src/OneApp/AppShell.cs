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

    /// <summary>The window the dialog belongs to, so the system can keep it on top; null for none.</summary>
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

    /// <summary>The keys the app would like, in the portal's shortcut syntax (<c>CTRL+ALT+m</c>). The user can choose others.</summary>
    public string? PreferredTrigger { get; init; }
}

/// <summary>
/// The desktop services an app uses beyond its windows: notifications, file and folder dialogs, a tray icon, global hotkeys, screenshots. They
/// ride on the session bus and the desktop portals. Every method that needs a service the session does not have throws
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
    private NotificationService? _notifications;
    private GlobalShortcutsSession? _shortcuts;
    private int _nextNotification;
    private bool _disposed;

    internal AppShell(AppHost host) => _host = host;

    /// <summary>The tray icon made by <see cref="ShowTrayAsync"/>, or null.</summary>
    public TrayIcon? Tray { get; private set; }

    /// <summary>Shows a notification.</summary>
    /// <param name="notification">What to show.</param>
    /// <returns>A task that completes once the notification service has accepted it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="notification"/> is null.</exception>
    /// <exception cref="DBusServiceUnavailableException">Neither the notification portal nor a notification server is on the session bus.</exception>
    /// <exception cref="DBusException">The session bus is missing or the service refused.</exception>
    public Task NotifyAsync(AppNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        return OnUi<int>(async () =>
        {
            var service = await EnsureNotificationsAsync().ConfigureAwait(false);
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

            await service.ShowAsync(new DesktopNotification
            {
                Id = id,
                Title = notification.Title,
                Body = notification.Body,
                IconName = notification.Icon,
                DefaultAction = notification.Clicked is null ? null : "default",
                Buttons = buttons,
            }).ConfigureAwait(false);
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
        OnUi<IReadOnlyList<string>>(async () => Paths(await new FileChooserPortal(_host.Bus).OpenFileAsync(Chooser(options)).ConfigureAwait(false)));

    /// <summary>Asks the user to pick a folder.</summary>
    /// <param name="options">The dialog's starting point; null for the defaults.</param>
    /// <returns>The chosen path, or null when the user cancelled.</returns>
    /// <exception cref="DBusServiceUnavailableException">The FileChooser portal is not on the session bus.</exception>
    public Task<string?> OpenFolderAsync(FileDialogOptions? options = null) =>
        OnUi<string?>(async () => Paths(await new FileChooserPortal(_host.Bus).OpenFolderAsync(Chooser(options)).ConfigureAwait(false)).FirstOrDefault());

    /// <summary>Asks the user where to save a file.</summary>
    /// <param name="options">The dialog's starting point; null for the defaults.</param>
    /// <returns>The chosen path, or null when the user cancelled.</returns>
    /// <exception cref="DBusServiceUnavailableException">The FileChooser portal is not on the session bus.</exception>
    public Task<string?> SaveFileAsync(FileDialogOptions? options = null) =>
        OnUi<string?>(async () => Paths(await new FileChooserPortal(_host.Bus).SaveFileAsync(Chooser(options)).ConfigureAwait(false)).FirstOrDefault());

    /// <summary>Puts an icon with a menu in the system tray. Picking an item runs its callback on the UI thread.</summary>
    /// <param name="title">The tooltip title.</param>
    /// <param name="iconName">A themed icon name from the icon theme.</param>
    /// <param name="menu">The menu shown when the icon is clicked.</param>
    /// <returns>The icon, also available as <see cref="Tray"/>; dispose it to remove it.</returns>
    /// <exception cref="DBusServiceUnavailableException">No StatusNotifierWatcher (a tray) is on the session bus.</exception>
    public Task<TrayIcon> ShowTrayAsync(string title, string iconName, IReadOnlyList<TrayMenuItem> menu)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(iconName);
        ArgumentNullException.ThrowIfNull(menu);
        return OnUi<TrayIcon>(async () =>
        {
            Tray?.Dispose();
            var icon = await TrayIcon.CreateAsync(_host.Bus, _host.Options.AppId, title, iconName).ConfigureAwait(false);
            icon.SetMenu(menu);
            Tray = icon;
            return icon;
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
            if (_shortcuts is null)
            {
                var session = await GlobalShortcutsSession.CreateAsync(_host.Bus).ConfigureAwait(false);
                session.Activated += (id, _) =>
                {
                    if (_hotkeys.TryGetValue(id, out var pressed))
                    {
                        pressed();
                    }
                };
                _shortcuts = session;
            }

            var request = new List<GlobalShortcut>();
            foreach (var h in hotkeys)
            {
                _hotkeys[h.Id] = h.Pressed;
                request.Add(new GlobalShortcut { Id = h.Id, Description = h.Description, PreferredTrigger = h.PreferredTrigger });
            }

            return await _shortcuts.BindAsync(request).ConfigureAwait(false);
        });
    }

    /// <summary>Takes a screenshot of the desktop through the Screenshot portal.</summary>
    /// <param name="interactive">True lets the user choose the area; false captures at once.</param>
    /// <returns>The image's local path, or null when the user cancelled.</returns>
    /// <exception cref="DBusServiceUnavailableException">The Screenshot portal is not on the session bus.</exception>
    public Task<string?> TakeScreenshotAsync(bool interactive = false) =>
        OnUi<string?>(async () =>
        {
            var uri = await new ScreenshotPortal(_host.Bus).TakeAsync(interactive).ConfigureAwait(false);
            return uri is null ? null : new Uri(uri).LocalPath;
        });

    /// <summary>Removes the tray icon, closes the shortcut session and the notification service.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Tray?.Dispose();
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
