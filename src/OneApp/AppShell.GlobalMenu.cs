using OnePlatform.DBus;
using OnePlatform.Shell;

namespace OneApp;

public sealed partial class AppShell
{
    private const string RegistrarName = "com.canonical.AppMenu.Registrar";

    private LinuxMenuBar? _globalMenu;
    private IDisposable? _registrarWatch;
    private bool _menuShown;
    private bool _simulatedMenuHost;
    private GlobalMenuStatus _globalMenuStatus = new(false, GlobalMenuReason.NoMenuHost, "No menu bar has been set.");

    /// <summary>
    /// True while the app's <see cref="SetMenuBar"/> menus are in a menu bar the user can see: always on macOS and Windows, and on Linux only
    /// while a program that draws global menus (KDE Plasma's Global Menu widget or titlebar button) is running and the window can tell it where
    /// the menu is. Where it is false the app shows its own menu strip in the page (<see cref="AppHost.ShowMenu"/> opens each title's menu),
    /// and it should hide that strip when this turns true. Read it on the UI thread.
    /// </summary>
    public bool IsMenuBarShown => OnMac || OnWindows || _menuShown;

    /// <summary>Why the Linux global menu is not showing the menus, or says it is. On other desktops, or before <see cref="SetMenuBar"/>, it reports no menu host.</summary>
    public GlobalMenuStatus GlobalMenu => _globalMenuStatus;

    /// <summary>
    /// Raised on the UI thread when <see cref="IsMenuBarShown"/> changes: a global menu program started or went away (the panel's widget was
    /// removed, or the session's menu service restarted). An app with its own menu strip shows or hides it here.
    /// </summary>
    public event Action? MenuBarShownChanged;

    // Linux: remembers the menus and puts them in the global menu when one is there. Never throws for lack of one: the app keeps its strip.
    private void SetLinuxMenuBar()
    {
        EnsureRegistrarWatch();
        RefreshGlobalMenu(rebuild: false);
    }

    private void EnsureRegistrarWatch()
    {
        if (_registrarWatch is not null || IsSimulated)
        {
            return;
        }

        try
        {
            // The owner of the registrar name coming or going is the only signal that a menu host appeared or left.
            _registrarWatch = SessionBus.Subscribe(
                new DBusMatchRule { Sender = "org.freedesktop.DBus", Interface = "org.freedesktop.DBus", Member = "NameOwnerChanged", Arg0 = RegistrarName },
                _ => RefreshGlobalMenu(rebuild: true));
        }
        catch (Exception ex) when (ex is ShellUnavailableException or DBusException)
        {
            // No session bus: there is no global menu either.
        }
    }

    // Probes the desktop and brings the global menu in line: created when a host is there, updated in place when only the menus changed,
    // dropped when the host left. `rebuild` recreates it, since a new host has to be told about the window again.
    private void RefreshGlobalMenu(bool rebuild)
    {
        if (_disposed || OnMac || OnWindows)
        {
            return;
        }

        if (IsSimulated)
        {
            Apply(_simulatedMenuHost, _simulatedMenuHost ? new(true, GlobalMenuReason.None, "") : new(false, GlobalMenuReason.NoMenuHost, "The stand-in desktop has no global menu program."));
            return;
        }

        try
        {
            var bus = SessionBus;
            var window = _host.MainWindow.Window;
            var status = LinuxMenuBar.Probe(bus, window);
            if (rebuild || !status.IsAvailable)
            {
                _globalMenu?.Dispose();
                _globalMenu = null;
            }

            if (status.IsAvailable)
            {
                var native = Natives();
                if (_globalMenu is null)
                {
                    _globalMenu = LinuxMenuBar.Create(bus, window, native);
                }
                else
                {
                    _globalMenu.SetMenus(native);
                }
            }

            Apply(_globalMenu is not null, status);
        }
        catch (Exception ex) when (ex is ShellUnavailableException or DBusException)
        {
            _globalMenu?.Dispose();
            _globalMenu = null;
            Apply(false, new(false, GlobalMenuReason.NoMenuHost, ex.Message));
        }
    }

    private void Apply(bool shown, GlobalMenuStatus status)
    {
        _globalMenuStatus = status;
        if (shown != _menuShown)
        {
            _menuShown = shown;
            MenuBarShownChanged?.Invoke();
        }
    }

    private List<NativeMenu> Natives() =>
        _menuBar.Select(m => new NativeMenu(m.Title, [.. m.Menu.Items.Select(Native)])).ToList();

    // The harness stands in for the desktop's menu program on a headless app: up shows the menus in a global menu, down takes it away.
    internal void SimulateMenuHost(bool up)
    {
        _simulatedMenuHost = up;
        RefreshGlobalMenu(rebuild: false);
    }

    private void DisposeGlobalMenu()
    {
        _registrarWatch?.Dispose();
        _registrarWatch = null;
        _globalMenu?.Dispose();
        _globalMenu = null;
    }
}
