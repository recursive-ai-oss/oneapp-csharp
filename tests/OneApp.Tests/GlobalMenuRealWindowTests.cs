using OnePlatform;
using OnePlatform.DBus;
using OnePlatform.Shell;

namespace OneApp.Tests;

/// <summary>
/// The Linux global menu with a real window: a Wayland window in a nested KWin or an X11 window on an Xvfb, both owned by the run (the
/// script that starts them sets <c>ONEAPP_REAL_WINDOW</c> and <c>ONEAPP_MENU_BACKEND</c> to <c>Wayland</c> or <c>X11</c>). A stand-in for the
/// program that draws global menus owns <c>com.canonical.AppMenu.Registrar</c> on a private bus, and a second client does what a panel does with
/// the address the window carries: reads the layout and activates an item.
/// </summary>
public sealed class GlobalMenuRealWindowTests : IClassFixture<PrivateBus>
{
    private const string Registrar = "com.canonical.AppMenu.Registrar";
    private const string Menu = "com.canonical.dbusmenu";
    private const string Html = "<title>Global menu</title><style>body{margin:0;font:16px sans-serif;padding:24px}</style><h1>Global menu</h1><p id=\"s\">Menus: waiting</p>";
    private readonly PrivateBus _bus;

    public GlobalMenuRealWindowTests(PrivateBus bus) => _bus = bus;

    private static void Pump(AppHost host, Func<bool> done, string what)
    {
        var end = DateTime.UtcNow.AddSeconds(20);
        while (!done() && DateTime.UtcNow < end)
        {
            host.Step(10);
        }

        Assert.True(done(), what);
    }

    [Fact]
    public async Task AWindowCarriesItsMenuToAGlobalMenuProgramAndBack()
    {
        var kind = Environment.GetEnvironmentVariable("ONEAPP_MENU_BACKEND");
        Assert.SkipUnless(Environment.GetEnvironmentVariable("ONEAPP_REAL_WINDOW") == "1" && kind is "Wayland" or "X11", "set ONEAPP_REAL_WINDOW=1 and ONEAPP_MENU_BACKEND=Wayland|X11 on a display the run owns");
        _bus.RequireBus();
        var outDir = Environment.GetEnvironmentVariable("ONEAPP_TEST_OUT") is { Length: > 0 } d ? d : Path.Combine(Path.GetTempPath(), "oneapp-global-menu");
        Directory.CreateDirectory(outDir);

        var registered = new List<string>();
        using var panel = _bus.Connect();
        panel.Export("/com/canonical/AppMenu/Registrar", new RegistrarStandIn(registered));

        var picked = new List<string>();
        using var host = AppHost.Create(new AppOptions(Html)
        {
            Title = "Global menu",
            Width = 480,
            Height = 240,
            Backend = kind == "X11" ? PlatformBackendKind.X11 : PlatformBackendKind.Wayland,
            AppId = "org.example.GlobalMenu",
            SessionBusAddress = _bus.Address,
            Accessibility = AccessibilityMode.Off,
        });
        var window = host.MainWindow;
        var changes = new List<bool>();
        host.Shell.MenuBarShownChanged += () => changes.Add(host.Shell.IsMenuBarShown);
        for (var i = 0; i < 100 && window.PresentedFrames < 2; i++)
        {
            host.Step(20);
        }

        Assert.True(window.PresentedFrames >= 1, "the window drew nothing");
        host.Shell.SetMenuBar(
        [
            new MenuBarMenu("File", new Menu(new MenuItem("Open", () => picked.Add("open")) { Shortcut = "Ctrl+O" }, new MenuItem("Wide", () => picked.Add("wide")) { Checked = true })),
            new MenuBarMenu("View", new Menu(new MenuItem("Zoom in", () => picked.Add("zoom")))),
        ]);

        // No program draws menus yet: the answer says why, and the window carries nothing.
        Assert.False(host.Shell.IsMenuBarShown);
        Assert.Equal(GlobalMenuReason.NoMenuHost, host.Shell.GlobalMenu.Reason);
        Assert.Null(window.Window.AppMenuAddress);

        panel.RequestName(Registrar);
        Pump(host, () => host.Shell.IsMenuBarShown, "the menus never reached the global menu: " + host.Shell.GlobalMenu.Message);
        var (service, path) = window.Window.AppMenuAddress!.Value;
        if (kind == "X11")
        {
            Assert.Contains(registered, r => r.StartsWith("register " + window.Window.NativeHandle.Window, StringComparison.Ordinal) && r.EndsWith(" " + path, StringComparison.Ordinal));
        }

        // The panel's side: the layout under the address, then a click on File > Open.
        var layout = Task.Run(() => panel.Call(service, path, Menu, "GetLayout", DBusValue.FromInt32(0), DBusValue.FromInt32(-1), DBusValue.FromStrings([])).Body[1]);
        Pump(host, () => layout.IsCompleted, "no layout from the window's menu address");
        var root = await layout;
        var titles = root.Items[2].Items.Select(m => m.GetVariant().Items[1].GetOptions()["label"].GetString()).ToArray();
        Assert.Equal(["File", "View"], titles);
        var open = root.Items[2].Items[0].GetVariant().Items[2].Items[0].GetVariant();
        Assert.Equal("Open", open.Items[1].GetOptions()["label"].GetString());
        var click = Task.Run(() => panel.Call(service, path, Menu, "Event", DBusValue.FromInt32(open.Items[0].GetInt32()), DBusValue.FromString("clicked"),
            DBusValue.FromVariant(DBusValue.FromInt32(0)), DBusValue.FromUInt32(0)));
        Pump(host, () => click.IsCompleted && picked.Count == 1, "the item's handler never ran");
        await click;
        Assert.Equal(["open"], picked);
        host.Step(20);
        window.CaptureWindow().SavePng(Path.Combine(outDir, kind!.ToLowerInvariant() + "-global-menu-up.png"));
        Console.WriteLine($"{kind}: menus at {service}{path}; registrar calls: {string.Join("; ", registered)}");

        // The program leaves the bus: the window lets go of the address and the app is told to draw its own strip.
        panel.Dispose();
        Pump(host, () => !host.Shell.IsMenuBarShown, "the menus stayed shown after the program left");
        Assert.Null(window.Window.AppMenuAddress);
        Assert.Equal([true, false], changes);
        window.CaptureWindow().SavePng(Path.Combine(outDir, kind.ToLowerInvariant() + "-global-menu-gone.png"));
    }

    // The registrar side of the protocol: it is told which window owns which menu object.
    private sealed class RegistrarStandIn(List<string> log) : DBusInterfaceHandler(Registrar)
    {
        public override DBusValue[]? HandleMethodCall(DBusMessage message)
        {
            switch (message.Member)
            {
                case "RegisterWindow":
                    log.Add("register " + message.Body[0].GetUInt32() + " " + message.Body[1].GetString());
                    return [];
                case "UnregisterWindow":
                    log.Add("unregister " + message.Body[0].GetUInt32());
                    return [];
                default:
                    return null;
            }
        }
    }
}
