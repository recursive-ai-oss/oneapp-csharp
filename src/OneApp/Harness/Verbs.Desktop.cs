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
        "The application's menu bar (macOS). With no 'path' it returns every menu and item as JSON: title, enabled, checked, key equivalent, plus where the tray item is (visible, window frame) when the app has one. With 'path' (titles joined by ' > ', such as 'Shell Demo > Quit Shell Demo'; 'tray > Show window' goes into the tray item's menu) it chooses that item as a click would, running its action.",
        Schema(Prop("path", "string", "Titles from the bar down to the item, joined by ' > '.")), true,
        a =>
        {
            if (OperatingSystem.IsWindows())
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
        "The native file dialog the app opened (macOS): 'status' says whether one is open; 'cancel' presses its Cancel button and 'accept' its Open or Save button.",
        Schema(OneOf("action", "What to do (default status).", "status", "cancel", "accept")), true,
        a =>
        {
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
        "Sends the system's own 'hotkey pressed' event for a hotkey the app bound with Shell.BindHotkeysAsync (macOS), so the registration and the app's handler run without a keyboard.",
        Schema(Prop("id", "string", "The Hotkey id."), "\"id\""), true,
        a =>
        {
            if (OperatingSystem.IsWindows())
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

    // Windows keeps the real menu bar in the window; the harness answers from the menus the app set and runs an item's callback the way a
    // click on it would (the hotkey verb likewise calls the app's handler: the system's own registration is exercised by real key presses).
    private VerbResult WindowsMenuBar(string? path)
    {
        using var o = new JsonOut();
        var w = o.Writer;
        w.WriteStartObject();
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
                w.WriteBoolean("visible", bounds is not null);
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

                if (i.Checked == true)
                {
                    w.WriteBoolean("checked", true);
                }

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
