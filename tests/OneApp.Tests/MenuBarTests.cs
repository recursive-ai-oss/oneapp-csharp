using OnePlatform;
using OnePlatform.DBus;
using OnePlatform.Shell;
using Xunit;

namespace OneApp.Tests;

// What AppShell does with the menu bar: the Linux global menu against a stand-in menu host on a private bus, and a desktop that has none. The
// macOS services themselves are tested in OnePlatform; on a Mac the shell demo is driven through the harness instead.
public sealed class MenuBarTests : IDisposable
{
    private const string Registrar = "com.canonical.AppMenu.Registrar";
    private const string Menu = "com.canonical.dbusmenu";

    private readonly PrivateBus _bus = new();

    public void Dispose() => _bus.Dispose();

    private static void Pump(AppHost host, Func<bool> done, string what)
    {
        var end = DateTime.UtcNow.AddSeconds(15);
        while (!done() && DateTime.UtcNow < end)
        {
            host.Step(10);
        }

        Assert.True(done(), what);
    }

    private AppHost Real() => AppHost.Create(new AppOptions("<p>x</p>")
    {
        Backend = PlatformBackendKind.Headless,
        UseGpu = false,
        DesktopServices = DesktopServicesMode.Real,
        SessionBusAddress = _bus.Address,
    });

    [Fact]
    public async Task TheMenusFollowAGlobalMenuProgramComingAndGoing()
    {
        _bus.RequireBus();
        var picked = new List<string>();
        using var host = Real();
        var changes = 0;
        host.Shell.MenuBarShownChanged += () => changes++;
        host.Shell.SetMenuBar([new MenuBarMenu("File", new Menu(new MenuItem("Open", () => picked.Add("open")) { Shortcut = "Ctrl+O" }))]);
        Assert.False(host.Shell.IsMenuBarShown);
        Assert.Equal(GlobalMenuReason.NoMenuHost, host.Shell.GlobalMenu.Reason);
        Assert.Null(host.MainWindow.Window.AppMenuAddress);

        // A program that draws global menus appears: the menus move there and the strip can go.
        var panel = _bus.Connect();
        panel.RequestName(Registrar);
        Pump(host, () => host.Shell.IsMenuBarShown, "the menus never reached the global menu");
        Assert.Equal(1, changes);
        Assert.True(host.Shell.GlobalMenu.IsAvailable);
        var (service, path) = host.MainWindow.Window.AppMenuAddress!.Value;

        // What the panel does with the address: read the layout, activate an item. The app's handler runs on the UI thread.
        var layout = Task.Run(() => panel.Call(service, path, Menu, "GetLayout", DBusValue.FromInt32(0), DBusValue.FromInt32(-1), DBusValue.FromStrings([])).Body[1]);
        Pump(host, () => layout.IsCompleted, "no layout");
        var open = (await layout).Items[2].Items[0].GetVariant().Items[2].Items[0].GetVariant();
        var props = open.Items[1].GetOptions();
        Assert.Equal("Open", props["label"].GetString());
        Assert.Equal(["Control", "O"], props["shortcut"].Items[0].Items.Select(k => k.GetString()).ToArray());
        var click = Task.Run(() => panel.Call(service, path, Menu, "Event", DBusValue.FromInt32(open.Items[0].GetInt32()), DBusValue.FromString("clicked"),
            DBusValue.FromVariant(DBusValue.FromInt32(0)), DBusValue.FromUInt32(0)));
        Pump(host, () => picked.Count == 1, "the item's handler never ran");
        Pump(host, () => click.IsCompleted, "the activation was never answered");
        await click;

        // New labels and state reach the same menu object.
        host.Shell.SetMenuBar([new MenuBarMenu("File", new Menu(new MenuItem("Open recent", () => picked.Add("recent")) { Enabled = false }))]);
        var relayout = Task.Run(() => panel.Call(service, path, Menu, "GetLayout", DBusValue.FromInt32(0), DBusValue.FromInt32(-1), DBusValue.FromStrings([])).Body[1]);
        Pump(host, () => relayout.IsCompleted, "no layout");
        var item = (await relayout).Items[2].Items[0].GetVariant().Items[2].Items[0].GetVariant().Items[1].GetOptions();
        Assert.Equal("Open recent", item["label"].GetString());
        Assert.False(item["enabled"].GetBoolean());

        // The program goes away: the app gets its strip back.
        panel.Dispose();
        Pump(host, () => !host.Shell.IsMenuBarShown, "the menus stayed 'shown' after the host left");
        Assert.Equal(2, changes);
        Assert.Null(host.MainWindow.Window.AppMenuAddress);
        Assert.Equal(GlobalMenuReason.NoMenuHost, host.Shell.GlobalMenu.Reason);
    }

    [Fact]
    public void AHeadlessAppsGlobalMenuIsDrivenThroughTheStandIn()
    {
        Assert.SkipWhen(OperatingSystem.IsMacOS() || OperatingSystem.IsWindows(), "macOS and Windows always show the menu bar; the stand-in is for the Linux global menu");
        using var host = Headless();
        host.Shell.SetMenuBar([new MenuBarMenu("File", new Menu(new MenuItem("Open", () => { })))]);
        var changes = 0;
        host.Shell.MenuBarShownChanged += () => changes++;
        Assert.False(host.Shell.IsMenuBarShown);
        host.Shell.SimulateMenuHost(true);
        Assert.True(host.Shell.IsMenuBarShown);
        host.Shell.SimulateMenuHost(false);
        Assert.False(host.Shell.IsMenuBarShown);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void MacAndWindowsAlwaysShowTheMenuBar()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS() || OperatingSystem.IsWindows(), "Linux shows the menu bar only while a global menu program runs");
        using var host = Headless();
        Assert.True(host.Shell.IsMenuBarShown);
        var changes = 0;
        host.Shell.MenuBarShownChanged += () => changes++;
        host.Step(0);
        Assert.True(host.Shell.IsMenuBarShown);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void AHeadlessAppKeepsItsMenusAsAModelOnEverySystem()
    {
        // On macOS and Windows the menus normally go to the system's menu bar, which a headless app has no window for: setting them
        // must neither throw nor reach it, and replacing them must keep the newest.
        using var host = Headless();
        var ran = 0;
        host.Shell.SetMenuBar([new MenuBarMenu("File", new Menu(new MenuItem("Open", () => ran++)))]);
        host.Shell.SetMenuBar([new MenuBarMenu("File", new Menu(new MenuItem("Open", () => ran++))), new MenuBarMenu("Edit", new Menu([]))]);
        Assert.Equal(["File", "Edit"], host.Shell.MenuBarModel.Select(m => m.Title).ToArray());
        host.Shell.MenuBarModel[0].Menu.Items[0].Click!();
        Assert.Equal(1, ran);
    }

    private static AppHost Headless() =>
        AppHost.Create(new AppOptions("<p>x</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false });

    [Fact]
    public void ADesktopWithoutAMenuBarKeepsTheMenusAndSaysTheyAreNotShown()
    {
        Assert.SkipWhen(AppShell.HasMenuBar, "this desktop has a menu bar");
        using var host = Headless();
        host.Shell.SetMenuBar([new MenuBarMenu("File", new Menu([]))]);
        Assert.False(host.Shell.IsMenuBarShown);
        Assert.Single(host.Shell.MenuBarModel);
        Assert.Null(host.Shell.Tray);
    }

    [Fact]
    public void ANullMenuListIsRefused()
    {
        using var host = Headless();
        Assert.Throws<ArgumentNullException>(() => host.Shell.SetMenuBar(null!));
    }
}
