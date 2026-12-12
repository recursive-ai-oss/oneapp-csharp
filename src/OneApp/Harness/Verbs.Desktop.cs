using OnePlatform.Shell;

namespace OneApp.Harness;

// Verbs for the parts of the desktop the page does not contain: the application menu bar, a native file dialog, a global hotkey. They exist where
// the desktop has them (macOS today) and answer `unavailable` elsewhere.
internal sealed partial class Verbs
{
    private MacDesktop NativeShell() =>
        OperatingSystem.IsMacOS() && _host.Shell.MacOrNull is { } mac
            ? mac
            : throw new HarnessException("unavailable", "This desktop has no native menu bar, file dialog or hotkey service driven by this verb.");

    private Verb MenuBar => new("menu_bar",
        "The application's menu bar (macOS, Windows, Linux). With no 'path' it returns every menu and item as JSON: title, enabled, checked, key equivalent, plus where the tray item is (visible, window frame) when the app has one. With 'path' (titles joined by ' > ', such as 'Shell Demo > Quit Shell Demo'; 'tray > Show window' goes into the tray item's menu) it chooses that item as a click would, running its action.",
        Schema(Props(Prop("path", "string", "Titles from the bar down to the item, joined by ' > '."),
            OneOf("global_menu", "Headless apps: stand in for the desktop's global menu program: 'up' shows the menus in it, 'down' takes it away (the app's own strip should then come back).", "up", "down"))), true,
        a =>
        {
            if (a.String("global_menu") is { } global)
            {
                if (!_host.Shell.IsSimulated)
                {
                    throw new HarnessException("unavailable", "global_menu only stands in for a desktop in a headless app; a real desktop has its own.");
                }

                _host.Shell.SimulateMenuHost(global == "up");
            }

            if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || _host.Shell.IsSimulated)
            {
                return WindowsMenuBar(a.String("path"));
            }

            var mac = NativeShell();
            using var o = new JsonOut();
            o.Writer.WriteStartObject();
            if (a.String("path") is { } path)
            {
                var chosen = mac.ChooseMenuItem(path.Split(" > ", StringSplitOptions.TrimEntries));
                if (chosen is null)
                {
                    throw new HarnessException("no_match", $"No enabled menu item at '{path}'.");
                }

                Settle();
                o.Writer.WriteString("chosen", chosen);
            }
            else
            {
                o.Writer.WritePropertyName("menus");
                o.Writer.WriteRawValue(mac.DescribeMenuBar());
                if (mac.DescribeStatusItem() is { } tray)
                {
                    o.Writer.WritePropertyName("tray");
                    o.Writer.WriteRawValue(tray);
                }
            }

            o.Writer.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb NativeDialog => new("native_dialog",
        "The native file dialog the app opened: 'status' says whether one is open; 'cancel' presses its Cancel button and 'accept' its Open or Save button (macOS). "
        + "In a headless app the dialogs are stand-ins: 'status' lists each pending dialog (kind, title, folder, filters, multiple, suggested name), 'accept' answers one with 'paths', 'cancel' answers it as a user's cancel.",
        Schema(Props(OneOf("action", "What to do (default status).", "status", "cancel", "accept"),
            Prop("paths", "array", "Headless apps: with 'accept', the paths the user picks (one for a folder or a save dialog; several only if the dialog allows more than one).", ",\"items\":{\"type\":\"string\"}"),
            Prop("index", "integer", "Headless apps: which pending dialog to answer, oldest first (default 0).", ",\"minimum\":0"))), true,
        a =>
        {
            if (_host.Shell.IsSimulated)
            {
                return SimulatedDialogVerb(a);
            }

            var mac = NativeShell();
            var action = a.Choice("action", "status", "cancel", "accept") ?? "status";
            var open = mac.IsPanelOpen;
            if (action != "status")
            {
                if (!mac.EndPanel(action == "accept"))
                {
                    throw new HarnessException("no_match", "No file dialog is open.");
                }

                Settle();
                _host.Step(50);
                Settle();
            }

            using var o = new JsonOut();
            o.Writer.WriteStartObject();
            o.Writer.WriteBoolean("open", open);
            o.Writer.WriteBoolean("openNow", mac.IsPanelOpen);
            o.Writer.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb PressHotkey => new("press_hotkey",
        "Sends the system's own 'hotkey pressed' event for a hotkey the app bound with Shell.BindHotkeysAsync (macOS; Windows and headless apps call the handler directly), so the registration and the app's handler run without a keyboard.",
        Schema(Prop("id", "string", "The Hotkey id."), "\"id\""), true,
        a =>
        {
            if (OperatingSystem.IsWindows() || _host.Shell.IsSimulated)
            {
                var hid = a.RequiredString("id");
                if (!_host.Shell.PressHotkeyById(hid))
                {
                    throw new HarnessException("no_match", $"No hotkey '{hid}' is bound.");
                }

                _host.Step(50);
                Settle();
                using var w = new JsonOut();
                w.Writer.WriteStartObject();
                w.Writer.WriteBoolean("pressed", true);
                w.Writer.WriteEndObject();
                return new VerbResult(w.Finish());
            }

            var mac = NativeShell();
            var id = a.RequiredString("id");
            if (!mac.PressHotkey(id))
            {
                throw new HarnessException("no_match", $"No hotkey '{id}' is bound.");
            }

            _host.Step(50);
            Settle();
            using var o = new JsonOut();
            o.Writer.WriteStartObject();
            o.Writer.WriteBoolean("pressed", true);
            o.Writer.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb Notifications => new("notifications",
        "The notifications a headless app showed through Shell.NotifyAsync (stand-ins; nothing reaches a desktop). With no 'action' or 'list' it returns them as JSON: id, title, body, icon, whether the notification itself is clickable, and the button labels. "
        + "'click' presses the notification itself ('button' absent) or its button by index or label, running the app's callback and raising AppShell.NotificationActivated; 'close' dismisses it.",
        Schema(Props(OneOf("action", "What to do (default list).", "list", "click", "close"),
            Prop("id", "string", "The notification's id (AppNotification.Id, or the generated n1, n2…). Default: the newest."),
            Prop("button", "string", "For 'click': the button's index (0 is the first) or its label."))), true,
        a =>
        {
            var shell = _host.Shell;
            if (!shell.IsSimulated)
            {
                throw new HarnessException("unavailable", "Notifications are listed only for a headless app, whose shell is a stand-in. This app shows them on the desktop.");
            }

            var action = a.Choice("action", "list", "click", "close") ?? "list";
            var all = shell.Simulation.Notifications;
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            if (action != "list")
            {
                var id = a.String("id") ?? (all.Count > 0 ? all[^1].Id : null) ?? throw new HarnessException("no_match", "No notification is showing.");
                var n = all.FirstOrDefault(x => x.Id == id) ?? throw new HarnessException("no_match", $"No notification '{id}' is showing.");
                if (action == "close")
                {
                    shell.Simulation.Close(id);
                }
                else
                {
                    var button = a.String("button");
                    string press;
                    if (button is null)
                    {
                        press = n.HasClick ? "default" : throw new HarnessException("no_match", $"Notification '{id}' has no click action; give 'button'.");
                    }
                    else
                    {
                        var index = int.TryParse(button, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var i) && i < n.Buttons.Count ? i : n.Buttons.ToList().IndexOf(button);
                        press = index >= 0 ? "button" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) : throw new HarnessException("no_match", $"Notification '{id}' has no button '{button}'.");
                    }

                    // The same path a click from the desktop takes: the notification's callbacks run, then NotificationActivated.
                    shell.RunNotificationAction(id, press);
                    w.WriteString("pressed", press);
                }

                w.WriteString("id", id);
                _host.Step(50);
                Settle();
            }

            w.WriteStartArray("notifications");
            foreach (var n in shell.Simulation.Notifications)
            {
                w.WriteStartObject();
                w.WriteString("id", n.Id);
                w.WriteString("title", n.Title);
                w.WriteString("body", n.Body);
                w.WriteString("icon", n.Icon);
                w.WriteBoolean("clickable", n.HasClick);
                w.WriteStartArray("buttons");
                foreach (var b in n.Buttons)
                {
                    w.WriteStringValue(b);
                }

                w.WriteEndArray();
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb OpenedUrls => new("opened_urls",
        "The addresses the app asked to open (AppHost.OpenUrl, and links followed in a page), when a headless app's stand-ins or AppOptions.UrlOpener received them rather than the desktop: {\"urls\": [...]}, oldest first. 'clear' empties the list.",
        Schema(Props(Prop("clear", "boolean", "Empty the list after reading it."))), true,
        a =>
        {
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteStartArray("urls");
            foreach (var u in _host.OpenedUrls)
            {
                w.WriteStringValue(u);
            }

            w.WriteEndArray();
            w.WriteEndObject();
            if (a.Bool("clear") == true)
            {
                _host.ClearOpenedUrls();
            }

            return new VerbResult(o.Finish());
        });

    private Verb SecretGet => new("secret_get",
        "Whether a secret is stored under a service and account, and its length in bytes: {\"present\": bool, \"length\": n}. The value is never returned. A headless app on stand-ins keeps secrets in memory; otherwise this asks the system's secret store, which may prompt to unlock.",
        Schema(Props(Prop("service", "string", "The service the secret was stored under."), Prop("account", "string", "The account the secret was stored under.")), "\"service\",\"account\""), true,
        a =>
        {
            (bool present, int length) peek;
            try
            {
                peek = _host.Shell.PeekSecret(a.RequiredString("service"), a.RequiredString("account"));
            }
            catch (ArgumentException ex)
            {
                throw HarnessException.Invalid(ex.Message);
            }
            catch (Exception ex) when (ex is ShellUnavailableException or SecretStoreException or TimeoutException)
            {
                throw new HarnessException("unavailable", ex.Message);
            }

            using var o = new JsonOut();
            o.Writer.WriteStartObject();
            o.Writer.WriteBoolean("present", peek.present);
            o.Writer.WriteNumber("length", peek.length);
            o.Writer.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb OpenedFiles => new("opened_files",
        "The open and reveal requests the app made (AppShell.OpenPathAsync, RevealPathAsync, file: addresses given to AppHost.OpenUrl) that a headless app's stand-ins received instead of the desktop: {\"requests\": [{\"action\": \"open\"|\"reveal\", \"path\": full path}]}, oldest first. Nothing is launched. 'clear' empties the list.",
        Schema(Props(Prop("clear", "boolean", "Empty the list after reading it."))), true,
        a =>
        {
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteStartArray("requests");
            var requests = _host.Shell.Simulation.FileRequests;
            foreach (var r in requests)
            {
                w.WriteStartObject();
                w.WriteString("action", r.Action);
                w.WriteString("path", r.Path);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
            if (a.Bool("clear") == true)
            {
                _host.Shell.Simulation.ClearFileRequests();
            }

            return new VerbResult(o.Finish());
        });

    private VerbResult SimulatedDialogVerb(HarnessArgs a)
    {
        var action = a.Choice("action", "status", "cancel", "accept") ?? "status";
        var dialogs = _host.Shell.Simulation.Dialogs;
        if (action != "status")
        {
            var index = a.Int("index", 0, int.MaxValue) ?? 0;
            if (index >= dialogs.Count)
            {
                throw new HarnessException("no_match", dialogs.Count == 0 ? "No file dialog is open." : $"Only {dialogs.Count} file dialog(s) are open; 'index' {index} is out of range.");
            }

            var dialog = dialogs[index];
            if (action == "cancel")
            {
                dialog.Complete(null);
            }
            else
            {
                var paths = a.StringList("paths") ?? throw HarnessException.Invalid("'native_dialog' with 'accept' needs 'paths' (an array of local paths).");
                var count = dialog.Kind == SimulatedDialogKind.OpenFiles && dialog.Options.Multiple ? int.MaxValue : 1;
                if (paths.Count == 0 || paths.Count > count)
                {
                    throw HarnessException.Invalid($"This dialog takes {(count == 1 ? "exactly one path" : "at least one path")}; 'paths' has {paths.Count}.");
                }

                foreach (var path in paths)
                {
                    var ok = dialog.Kind switch
                    {
                        SimulatedDialogKind.OpenFiles => File.Exists(path),
                        SimulatedDialogKind.OpenFolder => Directory.Exists(path),
                        _ => Path.GetDirectoryName(Path.GetFullPath(path)) is { } dir && Directory.Exists(dir),
                    };
                    if (!ok)
                    {
                        // A real dialog only returns what exists (or, saving, a place that exists), so a typo is the test's mistake, not an answer.
                        throw HarnessException.Invalid($"'{path}' is not {(dialog.Kind == SimulatedDialogKind.OpenFolder ? "an existing folder" : dialog.Kind == SimulatedDialogKind.Save ? "in an existing folder" : "an existing file")}.");
                    }
                }

                dialog.Complete([.. paths.Select(Path.GetFullPath)]);
            }

            _host.Step(50);
            Settle();
            dialogs = _host.Shell.Simulation.Dialogs;
        }

        using var o = new JsonOut();
        var w = o.Writer;
        w.WriteStartObject();
        w.WriteBoolean("open", dialogs.Count > 0);
        w.WriteStartArray("dialogs");
        foreach (var d in dialogs)
        {
            w.WriteStartObject();
            w.WriteString("kind", d.Kind switch { SimulatedDialogKind.OpenFiles => "open-files", SimulatedDialogKind.OpenFolder => "open-folder", _ => "save" });
            w.WriteString("title", d.Options.Title);
            w.WriteString("folder", d.Options.Folder);
            w.WriteString("suggestedName", d.Options.SuggestedName);
            w.WriteBoolean("multiple", d.Options.Multiple);
            w.WriteStartArray("filters");
            foreach (var (name, globs) in d.Options.Filters)
            {
                w.WriteStartObject();
                w.WriteString("name", name);
                w.WriteStartArray("globs");
                foreach (var g in globs)
                {
                    w.WriteStringValue(g);
                }

                w.WriteEndArray();
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
        return new VerbResult(o.Finish());
    }

    // Windows keeps the real menu bar in the window; the harness answers from the menus the app set and runs an item's callback the way a
    // click on it would (the hotkey verb likewise calls the app's handler: the system's own registration is exercised by real key presses).
    private VerbResult WindowsMenuBar(string? path)
    {
        using var o = new JsonOut();
        var w = o.Writer;
        w.WriteStartObject();
        w.WriteBoolean("shown", _host.Shell.IsMenuBarShown);
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS())
        {
            w.WriteString("global_menu", _host.Shell.GlobalMenu.IsAvailable ? "up" : _host.Shell.GlobalMenu.Reason.ToString());
        }

        if (path is not null)
        {
            var parts = path.Split(" > ", StringSplitOptions.TrimEntries);
            if (parts.Length > 1 && parts[0] == "tray")
            {
                var chosenTray = _host.Shell.ChooseTrayItem(parts[1..].Select(Label).ToArray());
                if (chosenTray is null)
                {
                    throw new HarnessException("no_match", $"No enabled menu item at '{path}'.");
                }

                _host.Step(50);
                Settle();
                w.WriteString("chosen", path);
                w.WriteEndObject();
                return new VerbResult(o.Finish());
            }

            var menu = _host.Shell.MenuBarModel.FirstOrDefault(m => Label(m.Title) == parts[0]);
            var item = parts.Length == 2 ? menu?.Menu.Items.FirstOrDefault(i => Label(i.Label) == parts[1]) : null;
            if (item is null || !item.Enabled || item.Click is null)
            {
                throw new HarnessException("no_match", $"No enabled menu item at '{path}'.");
            }

            item.Click();
            _host.Step(50);
            Settle();
            w.WriteString("chosen", path);
        }
        else
        {
            w.WriteStartArray("menus");
            foreach (var m in _host.Shell.MenuBarModel)
            {
                w.WriteStartObject();
                w.WriteString("title", Label(m.Title));
                w.WriteStartArray("items");
                foreach (var i in m.Menu.Items)
                {
                    w.WriteStartObject();
                    w.WriteString("title", Label(i.Label));
                    w.WriteBoolean("enabled", i.Enabled && i.Click is not null);
                    w.WriteBoolean("checked", i.Checked == true);
                    if (i.Shortcut is { } key)
                    {
                        w.WriteString("key", key);
                    }

                    w.WriteEndObject();
                }

                w.WriteEndArray();
                w.WriteEndObject();
            }

            w.WriteEndArray();
            if (_host.Shell.Tray is { IsDisposed: false } tray)
            {
                // Same shape as the macOS status item: visible, the item's screen rectangle (null while the shell keeps it in the overflow flyout), the menu.
                var bounds = _host.Shell.TrayBounds();
                w.WriteStartObject("tray");
                w.WriteBoolean("visible", bounds is not null || _host.Shell.IsSimulated);
                if (bounds is { } b)
                {
                    w.WriteStartArray("frame");
                    w.WriteNumberValue(b.X);
                    w.WriteNumberValue(b.Y);
                    w.WriteNumberValue(b.Width);
                    w.WriteNumberValue(b.Height);
                    w.WriteEndArray();
                }
                else
                {
                    w.WriteNull("frame");
                }

                w.WritePropertyName("items");
                WriteTrayItems(w, tray.Menu);
                w.WriteEndObject();
            }
            else if (_host.Shell.TrayWasShown)
            {
                // The item was removed: say so, as the macOS answer does, instead of leaving the key out.
                w.WriteStartObject("tray");
                w.WriteBoolean("visible", false);
                w.WriteNull("frame");
                w.WriteStartArray("items");
                w.WriteEndArray();
                w.WriteEndObject();
            }
        }

        w.WriteEndObject();
        return new VerbResult(o.Finish());
    }

    private static void WriteTrayItems(System.Text.Json.Utf8JsonWriter w, IReadOnlyList<TrayMenuItem> items)
    {
        w.WriteStartArray();
        foreach (var i in items.Where(i => i.IsSeparator || i.Visible))
        {
            w.WriteStartObject();
            w.WriteBoolean("separator", i.IsSeparator);
            if (!i.IsSeparator)
            {
                w.WriteString("title", Label(i.Label));
                w.WriteBoolean("enabled", i.Enabled && (i.Click is not null || i.Children.Count > 0));
                if (i.Shortcut is { } key)
                {
                    w.WriteString("key", key);
                }

                w.WriteBoolean("checked", i.Checked == true);

                if (i.Children.Count > 0)
                {
                    w.WritePropertyName("items");
                    WriteTrayItems(w, i.Children);
                }
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    // Titles are matched without the & that marks a mnemonic letter.
    private static string Label(string text) => text.Replace("&&", "\0", StringComparison.Ordinal).Replace("&", "", StringComparison.Ordinal).Replace("\0", "&", StringComparison.Ordinal);
}
