using System.Diagnostics;
using OneApp;
using OnePlatform;
using OnePlatform.DBus;
using OnePlatform.Shell;
using MenuBarMenu = OneApp.MenuBarMenu;
using OneRender.Interaction;
using OneRender.Tree;

/// <summary>The demo app: the main page's buttons and what each does with the shell.</summary>
internal sealed class Demo
{
    public const string AppId = "org.recursiveai.ShellDemo";

    private readonly Dictionary<string, string> _status = new()
    {
        ["tray"] = "Tray: starting",
        ["hotkey"] = "Hotkey: starting",
        ["notice"] = "Notification: none sent",
        ["file"] = "File: none chosen",
        ["folder"] = "Folder: none chosen",
        ["save"] = "Save: none chosen",
        ["url"] = "Link: none opened",
        ["tray-pick"] = "Tray menu: nothing picked",
        ["shot"] = "Screenshot: none taken",
        ["menu"] = "Menu: nothing picked",
        ["dialog"] = "Dialog: closed",
        ["overlay"] = "Overlay: off",
        ["keep"] = "Keep on top: off",
        ["launches"] = "Second launches: 0",
    };

    private AppHost? _host;
    private Menu? _bar;
    private AppWindow? _dialog;
    private AppWindow? _overlay;
    private string? _keepUnavailable;
    private int _launches;
    private int _hotkeyPresses;
    private int _notices;

    public static string MainHtml => Page("""
        <div class="strip" id="strip"><button id="strip-demo" class="menu">Demo</button></div>
        <h1>Shell Demo</h1>
        <p class="sub">Windows, menus and desktop services of a OneApp app.</p>
        <div class="row">
          <button id="open-dialog">Open dialog</button>
          <button id="toggle-overlay">Toggle overlay</button>
          <button id="menu-btn">Context menu</button>
        </div>
        <div class="row">
          <button id="notify">Notify</button>
          <button id="notify-quiet">Notify (not while in front)</button>
          <button id="open-file">Open file…</button>
          <button id="open-folder">Open folder…</button>
          <button id="save-file">Save file…</button>
          <button id="open-url">Open link</button>
          <button id="screenshot">Screenshot</button>
          <button id="keep-above">Keep on top</button>
        </div>
        <div class="status" id="s-dialog">&nbsp;</div>
        <div class="status" id="s-overlay">&nbsp;</div>
        <div class="status" id="s-menu">&nbsp;</div>
        <div class="status" id="s-notice">&nbsp;</div>
        <div class="status" id="s-file">&nbsp;</div>
        <div class="status" id="s-folder">&nbsp;</div>
        <div class="status" id="s-save">&nbsp;</div>
        <div class="status" id="s-url">&nbsp;</div>
        <div class="status" id="s-tray-pick">&nbsp;</div>
        <div class="status" id="s-shot">&nbsp;</div>
        <div class="status" id="s-tray">&nbsp;</div>
        <div class="status" id="s-hotkey">&nbsp;</div>
        <div class="status" id="s-keep">&nbsp;</div>
        <div class="status" id="s-launches">&nbsp;</div>
        """);

    private static string Page(string body) => $$"""
        <!doctype html><html><head><style>
        html, body { margin: 0; height: 100%; }
        body { background: #fafafa; color: #09090b; font-family: sans-serif; font-size: 14px; padding: 24px; box-sizing: border-box; }
        h1 { margin: 0 0 4px; font-size: 24px; font-weight: 700; }
        .strip { margin: -24px -24px 16px; padding: 4px 8px; background: #f4f4f5; border-bottom: 1px solid #e4e4e7; }
        .strip .menu { height: 28px; padding: 0 10px; background: transparent; color: #09090b; font-weight: 400; }
        .strip .menu:hover { background: #e4e4e7; }
        .sub { margin: 0 0 16px; color: #71717a; }
        .row { margin-bottom: 8px; display: flex; flex-wrap: wrap; gap: 8px; }
        button { height: 36px; padding: 0 16px; border: 0; border-radius: 6px; background: #18181b; color: #fafafa; font-size: 14px; font-weight: 500; white-space: nowrap; }
        button:hover { background: #3f3f46; }
        .status { margin-top: 6px; color: #3f3f46; }
        </style></head><body>{{body}}</body></html>
        """;

    private const string DialogHtml = """
        <!doctype html><html><head><style>
        html, body { margin: 0; height: 100%; }
        body { background: #ffffff; color: #09090b; font-family: sans-serif; font-size: 14px; padding: 24px; box-sizing: border-box; }
        h2 { margin: 0 0 6px; font-size: 18px; }
        p { margin: 0 0 20px; color: #71717a; }
        button { height: 36px; padding: 0 16px; border: 0; border-radius: 6px; background: #18181b; color: #fafafa; font-size: 14px; }
        </style></head><body><h2 id="title">A dialog</h2><p>It belongs to the main window and closes on its own.</p><button id="ok">OK</button></body></html>
        """;

    private const string OverlayHtml = """
        <!doctype html><html><head><style>
        html, body { margin: 0; height: 100%; }
        body { background: #18181b; color: #fafafa; font-family: sans-serif; font-size: 14px; display: flex; align-items: center; justify-content: center; border-radius: 8px; }
        </style></head><body><span id="label">Overlay: always on top</span></body></html>
        """;

    public void Start(AppHost host)
    {
        _host = host;
        host.LaunchedAgain += _ =>
        {
            _launches++;
            Set("launches", $"Second launches: {_launches}" + (host.LastActivationFailure is { } why ? " (could not raise the window: " + why.Message + ")" : ""));
        };
        MenuBar();
        _keepUnavailable = host.MainWindow.CanKeepAbove ? null : "Keep on top: not available here (it needs KWin on Wayland, or a window manager on X11)";
        host.MainWindow.KeepAboveFailed += ex => Set("keep", "Keep on top unavailable: " + ex.Message);
        ShowKeepAbove();
        if (_keepUnavailable is null && host.MainWindow.KeepAbove)
        {
            Set("keep", "Keep on top: on");
        }

        _ = Tray();
        // SHELLDEMO_HOTKEY=0 leaves the shortcut unbound, for a check of the other services on a desktop that opens its shortcut settings for every bind.
        if (Environment.GetEnvironmentVariable("SHELLDEMO_HOTKEY") != "0")
        {
            _ = Hotkey();
        }
    }

    // The menus go to the system's menu bar where there is one: macOS, Windows, and a Linux desktop running a global menu. Where there is none the
    // page draws a strip with the same menus, and hides it while the global menu is up.
    private void MenuBar()
    {
        _bar = new Menu(
            new MenuItem("Open dialog", OpenDialog) { Shortcut = "Ctrl+D" },
            new MenuItem("Toggle overlay", ToggleOverlay) { Shortcut = "Ctrl+Shift+O" },
            MenuItem.Separator(),
            new MenuItem("Notify", () => _ = Notify()),
            new MenuItem("Open file…", () => _ = OpenFile()) { Shortcut = "Ctrl+O" });
        _host!.Shell.SetMenuBar([new MenuBarMenu("Demo", _bar)]);
        _host.Shell.MenuBarShownChanged += ShowStrip;
        ShowStrip();
    }

    private void ShowStrip()
    {
        if (_host?.MainWindow is { IsClosed: false, Page: { } page } && page.FindElement("strip") is { IsNull: false } strip)
        {
            page.SetAttribute(strip, "style", _host.Shell.IsMenuBarShown ? "display: none" : "");
            _host.MainWindow.Invalidate();
        }
    }

    // Registers the page's listeners; runs again whenever the page is made anew, so it also puts the status lines back.
    public void Wire(InteractivePage page)
    {
        foreach (var (key, text) in _status)
        {
            var el = page.FindElement("s-" + key);
            if (!el.IsNull)
            {
                page.SetTextContent(el, text);
            }
        }

        On(page, "strip-demo", () =>
        {
            var b = _host!.MainWindow.BoundsOf("strip-demo") ?? (8, 4, 60, 28);
            _host.ShowMenu(_host.MainWindow, _bar!, (int)b.X, (int)(b.Y + b.H));
        });
        page.SetAttribute(page.FindElement("strip"), "style", _host!.Shell.IsMenuBarShown ? "display: none" : "");
        On(page, "open-dialog", OpenDialog);
        On(page, "toggle-overlay", ToggleOverlay);
        On(page, "menu-btn", () => ShowMenu(true));
        On(page, "notify", () => _ = Notify());
        On(page, "notify-quiet", () => _ = Notify(showInFront: false));
        On(page, "open-file", () => _ = OpenFile());
        On(page, "open-folder", () => _ = OpenFolder());
        On(page, "save-file", () => _ = SaveFile());
        On(page, "open-url", OpenLink);
        On(page, "screenshot", () => _ = Screenshot());
        On(page, "keep-above", ToggleKeepAbove);
        if (_keepUnavailable is not null)
        {
            page.SetAttribute(page.FindElement("keep-above"), "disabled", "");
            page.SetTextContent(page.FindElement("s-keep"), _keepUnavailable);
        }
    }

    public int SelfCheck(AppOptions options)
    {
        using var host = AppHost.Create(options);
        _host = host;
        host.Step(0);
        OpenDialog();
        ToggleOverlay();
        host.Step(0);
        var windows = host.Windows.Count;
        _dialog!.Close();
        host.Step(0);
        host.MainWindow.KeepAbove = true;
        var kept = host.MainWindow.KeepAbove;
        host.MainWindow.KeepAbove = false;
        var ok = windows == 3 && host.Windows.Count == 2 && !host.IsClosed && kept && !host.MainWindow.KeepAbove;
        Console.WriteLine($"{(ok ? "ok" : "FAILED")}: windows {windows} then {host.Windows.Count}");
        return ok ? 0 : 1;
    }

    private static void On(InteractivePage page, string id, Action click) =>
        page.Events.AddEventListener(EventTarget.Of(page.FindElement(id)), "click", _ => click());

    private void Set(string key, string text)
    {
        _status[key] = text;
        // SHELLDEMO_LOG names a file that gets every status change, for checking the app from outside its window.
        if (Environment.GetEnvironmentVariable("SHELLDEMO_LOG") is { Length: > 0 } log)
        {
            File.AppendAllText(log, $"{DateTime.UtcNow:HH:mm:ss.fff} {key}: {text}\n");
        }

        if (_host?.MainWindow is { IsClosed: false, Page: { } page })
        {
            var el = page.FindElement("s-" + key);
            if (!el.IsNull)
            {
                page.SetTextContent(el, text);
                _host.MainWindow.Invalidate();
            }
        }
    }

    // The toggle is dimmed, with the reason on the status line, where the window system cannot keep a window on top.
    private void ShowKeepAbove()
    {
        if (_host?.MainWindow is { IsClosed: false, Page: { } page } && _keepUnavailable is not null)
        {
            page.SetAttribute(page.FindElement("keep-above"), "disabled", "");
            Set("keep", _keepUnavailable);
        }
    }

    private void ToggleKeepAbove()
    {
        var main = _host!.MainWindow;
        if (_keepUnavailable is not null)
        {
            return;
        }

        try
        {
            main.KeepAbove = !main.KeepAbove;
            Set("keep", main.KeepAbove ? "Keep on top: on" : "Keep on top: off");
        }
        catch (KeepAboveUnavailableException ex)
        {
            Set("keep", "Keep on top unavailable: " + ex.Message);
        }
    }

    private void OpenDialog()
    {
        if (_dialog is { IsClosed: false })
        {
            return;
        }

        var host = _host!;
        _dialog = host.OpenWindow(new AppWindowOptions(DialogHtml)
        {
            Title = "Shell Demo dialog",
            Width = 360,
            Height = 200,
            MinWidth = 300,
            MinHeight = 160,
            Parent = host.MainWindow,
            Setup = page => On(page, "ok", () => _dialog?.Close()),
        });
        _dialog.Closed += () => Set("dialog", "Dialog: closed");
        Set("dialog", "Dialog: open");
    }

    private void ToggleOverlay()
    {
        var host = _host!;
        if (_overlay is { IsClosed: false })
        {
            _overlay.Close();
            Set("overlay", "Overlay: off");
            return;
        }

        try
        {
            _overlay = host.OpenWindow(new AppWindowOptions(OverlayHtml)
            {
                Title = "Shell Demo overlay",
                Width = 260,
                Height = 56,
                Overlay = new OverlayOptions { Layer = OverlayLayer.Overlay, Anchors = OverlayAnchors.Top | OverlayAnchors.Right, MarginTop = 24, MarginRight = 24, Namespace = "shelldemo" },
            });
            Set("overlay", "Overlay: on");
        }
        catch (OverlayUnavailableException ex)
        {
            Set("overlay", "Overlay unavailable: " + ex.Message);
        }
    }

    private void ShowMenu(bool fromButton)
    {
        var host = _host!;
        var main = host.MainWindow;
        var b = main.BoundsOf("menu-btn") ?? (20, 20, 100, 36);
        host.ShowMenu(
            main,
            new Menu(
                new MenuItem("Copy", () => Set("menu", "Menu: Copy")) { Shortcut = "Ctrl+C" },
                new MenuItem("Paste", () => Set("menu", "Menu: Paste")) { Shortcut = "Ctrl+V" },
                new MenuItem("Pinned", () => Set("menu", "Menu: Pinned")) { Checked = true },
                MenuItem.Separator(),
                new MenuItem("Disabled item") { Enabled = false },
                new MenuItem("Open dialog", OpenDialog)),
            (int)b.X,
            (int)(b.Y + b.H));
    }

    private async Task Notify(bool showInFront = true)
    {
        try
        {
            var n = ++_notices;
            await _host!.Shell.NotifyAsync(new AppNotification("Shell Demo")
            {
                Body = showInFront ? $"Notification number {n}" : $"Quiet notification number {n}",
                ShowWhileAppInFront = showInFront,
                Icon = AppId,
                Clicked = () => Set("notice", "Notification: clicked"),
                // A Windows toast from an app without a package identity can only be clicked as a whole.
                Buttons = AppShell.NotificationButtons ? [("Reply", () => Set("notice", "Notification: Reply"))] : [],
            });
            Set("notice", $"Notification: sent {n}");
        }
        catch (Exception ex)
        {
            Set("notice", "Notification unavailable: " + ex.Message);
        }
    }

    private async Task OpenFile()
    {
        try
        {
            var files = await _host!.Shell.OpenFilesAsync(new FileDialogOptions { Title = "Open a file" });
            Set("file", files.Count == 0 ? "File: cancelled" : "File: " + files[0]);
        }
        catch (Exception ex)
        {
            Set("file", "File dialog unavailable: " + ex.Message);
        }
    }

    private async Task OpenFolder()
    {
        try
        {
            var folder = await _host!.Shell.OpenFolderAsync(new FileDialogOptions { Title = "Open a folder" });
            Set("folder", folder is null ? "Folder: cancelled" : "Folder: " + folder);
        }
        catch (Exception ex)
        {
            Set("folder", "Folder dialog unavailable: " + ex.Message);
        }
    }

    private async Task SaveFile()
    {
        try
        {
            var path = await _host!.Shell.SaveFileAsync(new FileDialogOptions { Title = "Save a file", SuggestedName = "shell-demo.txt" });
            Set("save", path is null ? "Save: cancelled" : "Save: " + path);
        }
        catch (Exception ex)
        {
            Set("save", "Save dialog unavailable: " + ex.Message);
        }
    }

    // The address comes from SHELLDEMO_URL so a check can point it at a server that is not there.
    private void OpenLink()
    {
        var url = Environment.GetEnvironmentVariable("SHELLDEMO_URL") is { Length: > 0 } u ? u : "https://example.org/";
        var started = Stopwatch.StartNew();
        try
        {
            _host!.OpenUrl(url);
            Set("url", $"Link: asked for {url} ({started.ElapsedMilliseconds} ms)");
        }
        catch (Exception ex)
        {
            Set("url", $"Link unavailable after {started.ElapsedMilliseconds} ms: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private async Task Screenshot()
    {
        try
        {
            // SHELLDEMO_SHOT=interactive asks the desktop's own screenshot dialog instead of a silent capture, for desktops that offer only that.
            var path = await _host!.Shell.TakeScreenshotAsync(Environment.GetEnvironmentVariable("SHELLDEMO_SHOT") == "interactive");
            Set("shot", path is null ? "Screenshot: cancelled" : "Screenshot: " + path);
        }
        catch (Exception ex)
        {
            Set("shot", "Screenshot unavailable: " + ex.Message);
        }
    }

    private async Task Tray()
    {
        try
        {
            await _host!.Shell.ShowTrayAsync("Shell Demo", AppId,
            [
                new TrayMenuItem { Label = "Show window", Click = () => _host.MainWindow.Window.Restore() },
                new TrayMenuItem { Label = "Open dialog", Click = OpenDialog },
                new TrayMenuItem { Label = "Say hello", Click = () => Set("tray-pick", "Tray menu: Say hello") },
                TrayMenuItem.Separator(),
                new TrayMenuItem { Label = "Quit", Click = () => _host.Quit() },
            ]);
            Set("tray", "Tray: shown");
        }
        catch (Exception ex)
        {
            Set("tray", "Tray unavailable: " + ex.Message);
        }
    }

    private async Task Hotkey()
    {
        try
        {
            var bound = await _host!.Shell.BindHotkeysAsync(
            [
                new Hotkey("toggle-overlay", "Show or hide the overlay", () =>
                {
                    _hotkeyPresses++;
                    Set("hotkey", $"Hotkey: pressed {_hotkeyPresses}");
                    ToggleOverlay();
                }) { PreferredTrigger = "CTRL+ALT+d" },
            ]);
            Set("hotkey", "Hotkey: bound to " + (bound.Count > 0 ? bound[0].TriggerDescription ?? "?" : "nothing"));
        }
        catch (Exception ex)
        {
            Set("hotkey", "Hotkey unavailable: " + ex.Message);
        }
    }
}
