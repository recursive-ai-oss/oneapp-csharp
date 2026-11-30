using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using OnePlatform.Shell;

namespace OneApp.Cocoa;

/// <summary>One entry of a native menu, whichever of the app's menu models it came from.</summary>
internal sealed record NativeMenuItem(string Label, bool Enabled, bool? Checked, string? Shortcut, Action? Click, bool Separator, IReadOnlyList<NativeMenuItem> Children);

/// <summary>
/// The macOS side of <see cref="AppShell"/>, written against Apple's documented APIs: NSMenu for the menu bar and the tray's menu, NSStatusItem
/// for the tray, NSOpenPanel and NSSavePanel for file dialogs, UserNotifications for notifications, Carbon's RegisterEventHotKey for global
/// hotkeys (the one hotkey API that needs no privacy permission). Every method runs on the UI thread, which is the process's main thread.
/// </summary>
internal sealed unsafe partial class MacShell : IDisposable
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";

    private static MacShell? s_current;

    private readonly AppHost _host;
    private readonly Dictionary<nint, Action> _actions = [];
    private readonly List<nint> _barTags = [];
    private readonly Dictionary<string, Action> _notificationActions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, nint> _categories = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, (Action Pressed, nint Ref)> _hotkeys = [];
    private readonly nint _app;
    private nint _target;
    private nint _nextTag = 1;
    private nint _center;
    private nint _hotkeyHandler;
    private uint _nextHotkey = 1;
    private nint _panel;
    private bool _disposed;

    public MacShell(AppHost host)
    {
        if (!Objc.IsSupported)
        {
            throw new PlatformNotSupportedException("The macOS desktop services need Apple silicon macOS.");
        }

        _host = host;
        Objc.LoadFrameworks();
        s_current = this;
        _app = Objc.Send(Objc.Class("NSApplication"), "sharedApplication");
        _target = Objc.Send(Objc.Send(Class(), "alloc"), "init");
        NameApplicationMenu();
    }

    // The platform layer builds the application menu with the process's file name ("Quit shelldemo"). Inside a bundle the menu should carry the
    // name the app is known by (CFBundleName, which Finder and the Dock show), so titles and the bar read "Quit Shell Demo".
    private void NameApplicationMenu()
    {
        using var pool = new Pool();
        var main = Objc.Send(_app, "mainMenu");
        var processName = Objc.ToManaged(Objc.Send(Objc.Send(Objc.Class("NSProcessInfo"), "processInfo"), "processName"));
        var bundleName = Objc.ToManaged(Objc.Obj(Objc.Send(Objc.Class("NSBundle"), "mainBundle"), Objc.Sel("objectForInfoDictionaryKey:"), Objc.NSString("CFBundleName")));
        if (main == 0 || bundleName.Length == 0 || Objc.Int(main, Objc.Sel("numberOfItems")) < 1)
        {
            return;
        }

        var appItem = Objc.Obj(main, Objc.Sel("itemAtIndex:"), (nint)0);
        Objc.Void(appItem, Objc.Sel("setTitle:"), Objc.NSString(bundleName));
        var sub = Objc.Send(appItem, "submenu");
        if (sub == 0)
        {
            return;
        }

        var n = (int)Objc.Int(sub, Objc.Sel("numberOfItems"));
        for (var i = 0; i < n; i++)
        {
            var item = Objc.Obj(sub, Objc.Sel("itemAtIndex:"), (nint)i);
            var title = Objc.ToManaged(Objc.Send(item, "title"));
            if (processName.Length > 0 && title.EndsWith(" " + processName, StringComparison.Ordinal))
            {
                Objc.Void(item, Objc.Sel("setTitle:"), Objc.NSString(title[..^processName.Length] + bundleName));
            }
        }
    }

    private static nint Class() => Objc.DefineClass(
        "OneAppShellTarget",
        [
            ("oneappAction:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&MenuAction, "v@:@"),
            ("userNotificationCenter:willPresentNotification:withCompletionHandler:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, void>)&WillPresent, "v@:@@@"),
            ("userNotificationCenter:didReceiveNotificationResponse:withCompletionHandler:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, void>)&DidReceive, "v@:@@@"),
        ]);

    // ---- menus --------------------------------------------------------------------------------------------------------------------

    /// <summary>Replaces every menu after the application's own with the given ones.</summary>
    public void SetMenuBar(IReadOnlyList<(string Title, IReadOnlyList<NativeMenuItem> Items)> menus)
    {
        using var pool = new Pool();
        var main = Objc.Send(_app, "mainMenu");
        if (main == 0)
        {
            throw new ShellUnavailableException("Menu bar", "the application has no main menu to add to");
        }

        foreach (var tag in _barTags)
        {
            _actions.Remove(tag);
        }

        _barTags.Clear();
        while (Objc.Int(main, Objc.Sel("numberOfItems")) > 1)
        {
            Objc.Void(main, Objc.Sel("removeItemAtIndex:"), (nint)1);
        }

        foreach (var (title, items) in menus)
        {
            var item = Objc.Obj(Objc.Send(Objc.Class("NSMenuItem"), "alloc"), Objc.Sel("initWithTitle:action:keyEquivalent:"), Objc.NSString(title), (nint)0, Objc.NSString(""));
            var submenu = BuildMenu(title, items, _barTags);
            Objc.Void(item, Objc.Sel("setSubmenu:"), submenu);
            Objc.Void(main, Objc.Sel("addItem:"), item);
            Objc.objc_release(submenu);
            Objc.objc_release(item);
        }
    }

    /// <summary>The menu bar as JSON: each menu's title and items with their enabled and checked state and key equivalents.</summary>
    public string DescribeMenuBar()
    {
        using var pool = new Pool();
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            WriteMenu(w, Objc.Send(_app, "mainMenu"));
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static void WriteMenu(Utf8JsonWriter w, nint menu)
    {
        w.WriteStartArray();
        if (menu != 0)
        {
            var n = (int)Objc.Int(menu, Objc.Sel("numberOfItems"));
            for (var i = 0; i < n; i++)
            {
                var item = Objc.Obj(menu, Objc.Sel("itemAtIndex:"), (nint)i);
                w.WriteStartObject();
                var separator = Objc.Bool(item, Objc.Sel("isSeparatorItem"));
                w.WriteBoolean("separator", separator);
                if (!separator)
                {
                    w.WriteString("title", Objc.ToManaged(Objc.Send(item, "title")));
                    w.WriteBoolean("enabled", Objc.Bool(item, Objc.Sel("isEnabled")));
                    var key = Objc.ToManaged(Objc.Send(item, "keyEquivalent"));
                    if (key.Length > 0)
                    {
                        w.WriteString("key", key);
                    }

                    if (Objc.Int(item, Objc.Sel("state")) == 1)
                    {
                        w.WriteBoolean("checked", true);
                    }

                    if (Objc.Send(item, "submenu") is var sub and not 0)
                    {
                        w.WritePropertyName("items");
                        WriteMenu(w, sub);
                    }
                }

                w.WriteEndObject();
            }
        }

        w.WriteEndArray();
    }

    /// <summary>
    /// Chooses a menu item by the titles leading to it, as a click would (its action runs, the menu does not need to open). A path that starts
    /// with <c>tray</c> goes into the tray item's menu.
    /// </summary>
    /// <returns>The item's title, or null when no enabled item has that path.</returns>
    public string? ChooseMenuItem(IReadOnlyList<string> path)
    {
        using var pool = new Pool();
        var menu = Objc.Send(_app, "mainMenu");
        var start = 0;
        if (path.Count > 1 && path[0] == "tray" && _status != 0)
        {
            // "tray > Quit" picks from the tray item's menu.
            menu = Objc.Send(_status, "menu");
            start = 1;
        }

        for (var depth = start; depth < path.Count && menu != 0; depth++)
        {
            var n = (int)Objc.Int(menu, Objc.Sel("numberOfItems"));
            var found = -1;
            for (var i = 0; i < n && found < 0; i++)
            {
                var item = Objc.Obj(menu, Objc.Sel("itemAtIndex:"), (nint)i);
                if (!Objc.Bool(item, Objc.Sel("isSeparatorItem")) && string.Equals(Objc.ToManaged(Objc.Send(item, "title")), path[depth], StringComparison.Ordinal))
                {
                    found = i;
                }
            }

            if (found < 0)
            {
                return null;
            }

            var chosen = Objc.Obj(menu, Objc.Sel("itemAtIndex:"), (nint)found);
            if (depth == path.Count - 1)
            {
                if (!Objc.Bool(chosen, Objc.Sel("isEnabled")))
                {
                    return null;
                }

                Objc.Void(menu, Objc.Sel("performActionForItemAtIndex:"), (nint)found);
                return path[depth];
            }

            menu = Objc.Send(chosen, "submenu");
        }

        return null;
    }

    private nint BuildMenu(string title, IReadOnlyList<NativeMenuItem> items, List<nint> tags)
    {
        var menu = Objc.Obj(Objc.Send(Objc.Class("NSMenu"), "alloc"), Objc.Sel("initWithTitle:"), Objc.NSString(title));
        Objc.Void(menu, Objc.Sel("setAutoenablesItems:"), (byte)0);
        foreach (var it in items)
        {
            if (it.Separator)
            {
                Objc.Void(menu, Objc.Sel("addItem:"), Objc.Send(Objc.Class("NSMenuItem"), "separatorItem"));
                continue;
            }

            var (key, mask) = MacShortcut.ParseKeyEquivalent(it.Shortcut);
            var hasAction = it.Click is not null;
            var item = Objc.Obj(Objc.Send(Objc.Class("NSMenuItem"), "alloc"), Objc.Sel("initWithTitle:action:keyEquivalent:"), Objc.NSString(it.Label), hasAction ? Objc.Sel("oneappAction:") : 0, Objc.NSString(key));
            if (hasAction)
            {
                var tag = _nextTag++;
                _actions[tag] = it.Click!;
                tags.Add(tag);
                Objc.Void(item, Objc.Sel("setTarget:"), _target);
                Objc.Void(item, Objc.Sel("setTag:"), tag);
            }

            if (mask != 0)
            {
                Objc.Void(item, Objc.Sel("setKeyEquivalentModifierMask:"), (nuint)mask);
            }

            Objc.Void(item, Objc.Sel("setEnabled:"), (byte)(it.Enabled ? 1 : 0));
            Objc.Void(item, Objc.Sel("setState:"), (nint)(it.Checked == true ? 1 : 0));
            if (it.Children.Count > 0)
            {
                var sub = BuildMenu(it.Label, it.Children, tags);
                Objc.Void(item, Objc.Sel("setSubmenu:"), sub);
                Objc.objc_release(sub);
            }

            Objc.Void(menu, Objc.Sel("addItem:"), item);
            Objc.objc_release(item);
        }

        return menu;
    }

    [UnmanagedCallersOnly]
    private static void MenuAction(nint self, nint sel, nint sender)
    {
        try
        {
            var shell = s_current;
            var tag = Objc.Int(sender, Objc.Sel("tag"));
            if (shell is not null && shell._actions.TryGetValue(tag, out var click))
            {
                shell._host.Post(click);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("oneapp: menu action failed: " + ex.Message);
        }
    }

    // ---- tray ---------------------------------------------------------------------------------------------------------------------

    /// <summary>Puts an item in the system menu bar's status area.</summary>
    public IDisposable ShowTray(string title, string icon, IReadOnlyList<NativeMenuItem> menu)
    {
        using var pool = new Pool();
        var bar = Objc.Send(Objc.Class("NSStatusBar"), "systemStatusBar");
        var item = Objc.objc_retain(Objc.Obj(bar, Objc.Sel("statusItemWithLength:"), -1.0));
        var button = Objc.Send(item, "button");
        nint img = 0;
        if (File.Exists(icon))
        {
            img = Objc.Obj(Objc.Send(Objc.Class("NSImage"), "alloc"), Objc.Sel("initWithContentsOfFile:"), Objc.NSString(Path.GetFullPath(icon)));
        }

        if (img == 0)
        {
            img = Objc.Obj(Objc.Class("NSImage"), Objc.Sel("imageNamed:"), Objc.NSString(icon));
        }

        if (img == 0)
        {
            img = Objc.Send(_app, "applicationIconImage");
        }

        if (img != 0)
        {
            // The status area is 22 points high; an image drawn larger would be cut off.
            var copy = Objc.Send(img, "copy");
            Objc.Void(copy, Objc.Sel("setSize:"), new CGSize { Width = 18, Height = 18 });
            Objc.Void(button, Objc.Sel("setImage:"), copy);
            Objc.objc_release(copy);
        }
        else
        {
            Objc.Void(button, Objc.Sel("setTitle:"), Objc.NSString(title));
        }

        Objc.Void(button, Objc.Sel("setToolTip:"), Objc.NSString(title));
        var tags = new List<nint>();
        var nsMenu = BuildMenu(title, menu, tags);
        Objc.Void(item, Objc.Sel("setMenu:"), nsMenu);
        Objc.objc_release(nsMenu);
        _status = item;
        return new StatusItem(this, bar, item, tags);
    }

    private nint _status;

    /// <summary>Where the tray item sits, as JSON: whether the system shows it and the frame of its window in screen points.</summary>
    public string? DescribeTray()
    {
        if (_status == 0)
        {
            return null;
        }

        using var pool = new Pool();
        var window = Objc.Send(Objc.Send(_status, "button"), "window");
        var frame = window == 0 ? default : Objc.Ret<CGRect>(window, Objc.Sel("frame"));
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteBoolean("visible", Objc.Bool(_status, Objc.Sel("isVisible")));
            w.WriteBoolean("hasWindow", window != 0);
            w.WriteStartArray("frame");
            w.WriteNumberValue(frame.X);
            w.WriteNumberValue(frame.Y);
            w.WriteNumberValue(frame.Width);
            w.WriteNumberValue(frame.Height);
            w.WriteEndArray();
            w.WritePropertyName("items");
            WriteMenu(w, Objc.Send(_status, "menu"));
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private sealed class StatusItem(MacShell owner, nint bar, nint item, List<nint> tags) : IDisposable
    {
        private bool _removed;

        public void Dispose()
        {
            if (_removed)
            {
                return;
            }

            _removed = true;
            using var pool = new Pool();
            owner._status = 0;
            Objc.Void(bar, Objc.Sel("removeStatusItem:"), item);
            Objc.objc_release(item);
            foreach (var tag in tags)
            {
                owner._actions.Remove(tag);
            }
        }
    }

    // ---- file dialogs -------------------------------------------------------------------------------------------------------------

    public Task<IReadOnlyList<string>> OpenAsync(FileDialogOptions? options, bool folder) =>
        RunPanel(options, save: false, folder);

    public Task<IReadOnlyList<string>> SaveAsync(FileDialogOptions? options) => RunPanel(options, save: true, folder: false);

    private Task<IReadOnlyList<string>> RunPanel(FileDialogOptions? options, bool save, bool folder)
    {
        options ??= new FileDialogOptions();
        using var pool = new Pool();
        if (_panel != 0)
        {
            throw new InvalidOperationException("A file dialog is already open.");
        }

        var panel = Objc.objc_retain(Objc.Send(Objc.Class(save ? "NSSavePanel" : "NSOpenPanel"), save ? "savePanel" : "openPanel"));
        if (options.Title is { } title)
        {
            Objc.Void(panel, Objc.Sel("setMessage:"), Objc.NSString(title));
        }

        if (options.Folder is { Length: > 0 } dir)
        {
            Objc.Void(panel, Objc.Sel("setDirectoryURL:"), Objc.NSUrl(dir));
        }

        if (save)
        {
            if (options.SuggestedName is { } name)
            {
                Objc.Void(panel, Objc.Sel("setNameFieldStringValue:"), Objc.NSString(name));
            }
        }
        else
        {
            Objc.Void(panel, Objc.Sel("setCanChooseFiles:"), (byte)(folder ? 0 : 1));
            Objc.Void(panel, Objc.Sel("setCanChooseDirectories:"), (byte)(folder ? 1 : 0));
            Objc.Void(panel, Objc.Sel("setAllowsMultipleSelection:"), (byte)(options.Multiple ? 1 : 0));
        }

        var types = ContentTypes(options.Filters);
        if (types != 0)
        {
            Objc.Void(panel, Objc.Sel("setAllowedContentTypes:"), types);
        }

        var done = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _panel = panel;
        var block = Block1(response =>
        {
            // NSModalResponseOK is 1; anything else is the user cancelling.
            var paths = new List<string>();
            if (response == 1)
            {
                if (save)
                {
                    paths.Add(Objc.ToManaged(Objc.Send(Objc.Send(panel, "URL"), "path")));
                }
                else
                {
                    var urls = Objc.Send(panel, "URLs");
                    var n = (int)Objc.Int(urls, Objc.Sel("count"));
                    for (var i = 0; i < n; i++)
                    {
                        paths.Add(Objc.ToManaged(Objc.Send(Objc.Obj(urls, Objc.Sel("objectAtIndex:"), (nint)i), "path")));
                    }
                }
            }

            _panel = 0;
            Objc.objc_release(panel);
            done.SetResult(paths);
        });
        Objc.Void(panel, Objc.Sel("beginWithCompletionHandler:"), block);
        return done.Task;
    }

    // An NSArray of UTType for the simple "*.ext" patterns the options carry.
    private static nint ContentTypes(IReadOnlyList<(string Name, IReadOnlyList<string> Globs)> filters)
    {
        var typeClass = Objc.Class("UTType");
        var list = new List<nint>();
        foreach (var (_, globs) in filters)
        {
            foreach (var glob in globs)
            {
                if (glob.Length < 3 || !glob.StartsWith("*.", StringComparison.Ordinal) || glob.AsSpan(2).IndexOfAny("*?[]") >= 0)
                {
                    throw new ArgumentException($"The pattern '{glob}' cannot be a macOS file filter: use patterns of the form *.ext.", nameof(filters));
                }

                var type = typeClass == 0 ? 0 : Objc.Obj(typeClass, Objc.Sel("typeWithFilenameExtension:"), Objc.NSString(glob[2..]));
                if (type != 0)
                {
                    list.Add(type);
                }
            }
        }

        return list.Count == 0 ? 0 : NSArray(list);
    }

    private static nint NSArray(List<nint> items)
    {
        var buffer = new nint[Math.Max(items.Count, 1)];
        items.CopyTo(buffer);
        fixed (nint* p = buffer)
        {
            return Objc.Obj(Objc.Class("NSArray"), Objc.Sel("arrayWithObjects:count:"), (nint)p, (nuint)items.Count);
        }
    }

    /// <summary>True while a file dialog is open.</summary>
    public bool DialogOpen => _panel != 0;

    /// <summary>Ends the open file dialog as its Cancel (or OK) button would.</summary>
    /// <returns>False when no dialog is open.</returns>
    public bool EndDialog(bool accept)
    {
        if (_panel == 0)
        {
            return false;
        }

        using var pool = new Pool();
        Objc.Void(_panel, Objc.Sel(accept ? "ok:" : "cancel:"), (nint)0);
        return true;
    }

    // ---- notifications ------------------------------------------------------------------------------------------------------------

    public Task NotifyAsync(AppNotification notification, string id)
    {
        using var pool = new Pool();
        var center = Center();
        foreach (var key in _notificationActions.Keys.Where(k => k.StartsWith(id + "\n", StringComparison.Ordinal)).ToArray())
        {
            _notificationActions.Remove(key);
        }

        var category = "";
        if (notification.Buttons.Count > 0)
        {
            category = "oneapp." + id;
            var actions = new List<nint>();
            for (var i = 0; i < notification.Buttons.Count; i++)
            {
                var action = "button" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                actions.Add(Objc.Obj(Objc.Class("UNNotificationAction"), Objc.Sel("actionWithIdentifier:title:options:"), Objc.NSString(action), Objc.NSString(notification.Buttons[i].Label), (nuint)0));
                _notificationActions[id + "\n" + action] = notification.Buttons[i].Click;
            }

            var cat = Objc.Obj(Objc.Class("UNNotificationCategory"), Objc.Sel("categoryWithIdentifier:actions:intentIdentifiers:options:"), Objc.NSString(category), NSArray(actions), NSArray([]), (nuint)0);
            if (_categories.Remove(category, out var old))
            {
                Objc.objc_release(old);
            }

            _categories[category] = Objc.objc_retain(cat);
            Objc.Void(center, Objc.Sel("setNotificationCategories:"), Objc.Obj(Objc.Class("NSSet"), Objc.Sel("setWithArray:"), NSArray([.. _categories.Values])));
        }

        if (notification.Clicked is { } clicked)
        {
            _notificationActions[id + "\ndefault"] = clicked;
        }

        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void Add()
        {
            using var inner = new Pool();
            var content = Objc.Send(Objc.Send(Objc.Class("UNMutableNotificationContent"), "alloc"), "init");
            Objc.Void(content, Objc.Sel("setTitle:"), Objc.NSString(notification.Title));
            Objc.Void(content, Objc.Sel("setBody:"), Objc.NSString(notification.Body));
            if (category.Length > 0)
            {
                Objc.Void(content, Objc.Sel("setCategoryIdentifier:"), Objc.NSString(category));
            }

            var request = Objc.Obj(Objc.Class("UNNotificationRequest"), Objc.Sel("requestWithIdentifier:content:trigger:"), Objc.NSString(id), content, (nint)0);
            Objc.objc_release(content);
            Objc.Void(center, Objc.Sel("addNotificationRequest:withCompletionHandler:"), Block1(error =>
            {
                if (error != 0)
                {
                    done.SetException(new ShellUnavailableException("Notifications", "the system refused the notification: " + Objc.ToManaged(Objc.Send(error, "localizedDescription"))));
                }
                else
                {
                    done.SetResult();
                }
            }));
        }

        // The status is read before asking: a user who has said no is not asked again, and the answer names where to change it.
        Objc.Void(center, Objc.Sel("getNotificationSettingsWithCompletionHandler:"), Block1(settings =>
        {
            try
            {
                var status = Objc.Int(settings, Objc.Sel("authorizationStatus"));
                if (status == 1)
                {
                    done.SetException(Denied("macOS reports notifications for this app as denied"));
                }
                else if (status == 0)
                {
                    // Alert | Sound: the system shows its permission prompt to the user; the app never answers it.
                    Objc.Void(center, Objc.Sel("requestAuthorizationWithOptions:completionHandler:"), (nuint)6, Block2((granted, error) =>
                    {
                        if ((granted & 0xff) == 0)
                        {
                            var why = error == 0 ? "the request for permission was not granted" : "the system answered the request for permission with '" + Objc.ToManaged(Objc.Send(error, "localizedDescription")) + "'";
                            done.SetException(Denied(why));
                        }
                        else
                        {
                            _host.Post(Add);
                        }
                    }));
                }
                else
                {
                    _host.Post(Add);
                }
            }
            catch (Exception ex)
            {
                done.TrySetException(ex);
            }
        }));
        return done.Task;
    }

    public void CloseNotification(string id)
    {
        using var pool = new Pool();
        var center = Center();
        var ids = NSArray([Objc.NSString(id)]);
        Objc.Void(center, Objc.Sel("removeDeliveredNotificationsWithIdentifiers:"), ids);
        Objc.Void(center, Objc.Sel("removePendingNotificationRequestsWithIdentifiers:"), ids);
    }

    private static ShellUnavailableException Denied(string how) =>
        new("Notifications", how + ": the user has to allow them in System Settings, Notifications, which the app cannot do for them");

    // The notification center throws an Objective-C exception, which would end the process, for a program that is not in an app bundle.
    private nint Center()
    {
        if (_center != 0)
        {
            return _center;
        }

        var bundleId = Objc.ToManaged(Objc.Send(Objc.Send(Objc.Class("NSBundle"), "mainBundle"), "bundleIdentifier"));
        if (bundleId.Length == 0 || Objc.Class("UNUserNotificationCenter") == 0)
        {
            throw new ShellUnavailableException("Notifications", "the program is not running from an app bundle with a bundle identifier (build one with 'oneapp install')");
        }

        _center = Objc.objc_retain(Objc.Send(Objc.Class("UNUserNotificationCenter"), "currentNotificationCenter"));
        Objc.Void(_center, Objc.Sel("setDelegate:"), _target);
        return _center;
    }

    [UnmanagedCallersOnly]
    private static void WillPresent(nint self, nint sel, nint center, nint notification, nint handler)
    {
        // Banner | List: a notification shows even while the app is in front, which is what a person who just asked for it expects.
        Objc.CallBlock(handler, (1 << 4) | (1 << 3));
    }

    [UnmanagedCallersOnly]
    private static void DidReceive(nint self, nint sel, nint center, nint response, nint handler)
    {
        try
        {
            var shell = s_current;
            if (shell is not null)
            {
                var action = Objc.ToManaged(Objc.Send(response, "actionIdentifier"));
                var id = Objc.ToManaged(Objc.Send(Objc.Send(Objc.Send(response, "notification"), "request"), "identifier"));
                if (action == "com.apple.UNNotificationDefaultActionIdentifier")
                {
                    action = "default";
                }

                if (shell._notificationActions.TryGetValue(id + "\n" + action, out var click))
                {
                    shell._host.Post(click);
                }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("oneapp: notification response failed: " + ex.Message);
        }
        finally
        {
            Objc.CallBlock(handler, 0);
        }
    }

    // ---- global hotkeys -----------------------------------------------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    private struct EventTypeSpec
    {
        public uint EventClass;
        public uint EventKind;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventHotKeyId
    {
        public uint Signature;
        public uint Id;
    }

    private const uint HotKeySignature = 0x6F6E6170; // 'onap'

    [LibraryImport(Carbon)]
    private static partial nint GetApplicationEventTarget();

    [LibraryImport(Carbon, EntryPoint = "InstallEventHandler")]
    private static partial int InstallEventHandler(nint target, nint handler, nuint count, EventTypeSpec* types, nint userData, nint* handlerRef);

    [LibraryImport(Carbon)]
    private static partial int RegisterEventHotKey(uint keyCode, uint modifiers, EventHotKeyId id, nint target, uint options, nint* hotKeyRef);

    [LibraryImport(Carbon)]
    private static partial int UnregisterEventHotKey(nint hotKeyRef);

    [LibraryImport(Carbon)]
    private static partial int GetEventParameter(nint evt, uint name, uint type, nint actualType, nuint size, nint actualSize, EventHotKeyId* data);

    [LibraryImport(Carbon)]
    private static partial int CreateEvent(nint allocator, uint eventClass, uint eventKind, double when, uint attributes, nint* evt);

    [LibraryImport(Carbon)]
    private static partial int SetEventParameter(nint evt, uint name, uint type, nuint size, EventHotKeyId* data);

    [LibraryImport(Carbon)]
    private static partial void ReleaseEvent(nint evt);

    [LibraryImport(Carbon)]
    private static partial int SendEventToEventTarget(nint evt, nint target);

    /// <summary>Registers one hotkey with the keys in its <see cref="Hotkey.PreferredTrigger"/> (portal syntax, such as <c>CTRL+ALT+d</c>).</summary>
    /// <returns>The shortcut as bound, with the trigger spelled the way macOS shows it.</returns>
    public GlobalShortcut Bind(Hotkey hotkey)
    {
        if (hotkey.PreferredTrigger is not { Length: > 0 } trigger)
        {
            throw new ShellUnavailableException("Global hotkeys", $"macOS has no shortcut chooser, so '{hotkey.Id}' needs a PreferredTrigger such as CTRL+ALT+d");
        }

        var (code, modifiers, shown) = MacShortcut.ParseHotkey(trigger);
        EnsureHotkeyHandler();
        if (_hotkeyIds.Remove(hotkey.Id, out var previous) && _hotkeys.Remove(previous, out var old))
        {
            // Binding an id again replaces its keys.
            _ = UnregisterEventHotKey(old.Ref);
        }

        var id = _nextHotkey++;
        nint reference = 0;
        var status = RegisterEventHotKey(code, modifiers, new EventHotKeyId { Signature = HotKeySignature, Id = id }, GetApplicationEventTarget(), 0, &reference);
        if (status == -9878)
        {
            throw new ShellUnavailableException("Global hotkeys", $"another application already uses {shown}");
        }

        if (status != 0)
        {
            throw new ShellUnavailableException("Global hotkeys", $"the system refused {shown} (error {status})");
        }

        _hotkeys[id] = (hotkey.Pressed, reference);
        _hotkeyIds[hotkey.Id] = id;
        return new GlobalShortcut { Id = hotkey.Id, Description = hotkey.Description, PreferredTrigger = trigger, TriggerDescription = shown };
    }

    private readonly Dictionary<string, uint> _hotkeyIds = new(StringComparer.Ordinal);

    private void EnsureHotkeyHandler()
    {
        if (_hotkeyHandler != 0)
        {
            return;
        }

        var spec = new EventTypeSpec { EventClass = 0x6B657962 /* 'keyb' */, EventKind = 5 /* kEventHotKeyPressed */ };
        nint handler = 0;
        var status = InstallEventHandler(GetApplicationEventTarget(), (nint)(delegate* unmanaged<nint, nint, nint, int>)&HotKeyPressed, 1, &spec, 0, &handler);
        if (status != 0)
        {
            throw new ShellUnavailableException("Global hotkeys", $"the system would not take the event handler (error {status})");
        }

        _hotkeyHandler = handler;
    }

    [UnmanagedCallersOnly]
    private static int HotKeyPressed(nint next, nint evt, nint userData)
    {
        try
        {
            EventHotKeyId id = default;
            // kEventParamDirectObject '----' of type 'hkid'.
            if (GetEventParameter(evt, 0x2D2D2D2D, 0x686B6964, 0, (nuint)sizeof(EventHotKeyId), 0, &id) == 0 && id.Signature == HotKeySignature)
            {
                var shell = s_current;
                if (shell is not null && shell._hotkeys.TryGetValue(id.Id, out var h))
                {
                    shell._host.Post(h.Pressed);
                }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("oneapp: hotkey failed: " + ex.Message);
        }

        return 0;
    }

    /// <summary>Sends the system event a pressed hotkey produces to the app, so the registration and handler are exercised without a keyboard.</summary>
    /// <returns>False when no hotkey has that id.</returns>
    public bool PressHotkey(string id)
    {
        if (!_hotkeyIds.TryGetValue(id, out var number))
        {
            return false;
        }

        nint evt = 0;
        var data = new EventHotKeyId { Signature = HotKeySignature, Id = number };
        if (CreateEvent(0, 0x6B657962, 5, 0, 0, &evt) != 0 || SetEventParameter(evt, 0x2D2D2D2D, 0x686B6964, (nuint)sizeof(EventHotKeyId), &data) != 0)
        {
            return false;
        }

        var status = SendEventToEventTarget(evt, GetApplicationEventTarget());
        ReleaseEvent(evt);
        return status == 0;
    }

    // ---- blocks -------------------------------------------------------------------------------------------------------------------

    private static nint Block1(Action<nint> handler) =>
        Objc.MakeBlock((nint)(delegate* unmanaged<nint, nint, void>)&Invoke1, GCHandle.ToIntPtr(GCHandle.Alloc(handler)));

    private static nint Block2(Action<nint, nint> handler) =>
        Objc.MakeBlock((nint)(delegate* unmanaged<nint, nint, nint, void>)&Invoke2, GCHandle.ToIntPtr(GCHandle.Alloc(handler)));

    [UnmanagedCallersOnly]
    private static void Invoke1(nint block, nint a)
    {
        try
        {
            ((Action<nint>)GCHandle.FromIntPtr(Objc.BlockContext(block)).Target!)(a);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("oneapp: completion handler failed: " + ex.Message);
        }
    }

    [UnmanagedCallersOnly]
    private static void Invoke2(nint block, nint a, nint b)
    {
        try
        {
            ((Action<nint, nint>)GCHandle.FromIntPtr(Objc.BlockContext(block)).Target!)(a, b);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("oneapp: completion handler failed: " + ex.Message);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var (_, (_, reference)) in _hotkeys)
        {
            _ = UnregisterEventHotKey(reference);
        }

        _hotkeys.Clear();
        if (s_current == this)
        {
            s_current = null;
        }
    }
}
