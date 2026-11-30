using OneApp;
using OnePlatform;

namespace OneApp.Tests;

// The window and menu behaviour that does not need a display: the headless backend gives every window kind.
public sealed class ShellTests
{
    private const string Page = "<html><body style=\"margin:0\"><button id=\"b\" style=\"width:100px;height:30px\">b</button></body></html>";

    private static AppHost Host(ExitPolicy exit = ExitPolicy.LastMainWindowClosed) =>
        AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, Exit = exit, AppId = "org.example.Tests" });

    [Fact]
    public void DialogAndOverlayAreWindowsOfTheApp()
    {
        using var host = Host();
        var dialog = host.OpenWindow(new AppWindowOptions(Page) { Parent = host.MainWindow, MinWidth = 200, MinHeight = 100 });
        var overlay = host.OpenWindow(new AppWindowOptions(Page) { Overlay = new OverlayOptions { Anchors = OverlayAnchors.Top } });
        host.Step(0);
        Assert.Equal(3, host.Windows.Count);
        Assert.Equal(WindowRole.Dialog, dialog.Window.Role);
        Assert.Same(host.MainWindow.Window, dialog.Window.Parent);
        Assert.Equal(WindowRole.Overlay, overlay.Window.Role);
        Assert.False(dialog.IsMain);
        Assert.False(overlay.IsMain);
    }

    [Fact]
    public void ClosingOneLeavesTheOthersAndTheAppEndsWithTheLastMainWindow()
    {
        using var host = Host();
        var second = host.OpenWindow(new AppWindowOptions(Page));
        var closed = 0;
        second.Closed += () => closed++;
        host.Step(0);
        second.Close();
        host.Step(0);
        Assert.Equal(1, closed);
        Assert.Single(host.Windows);
        Assert.False(host.IsClosed);

        // A user closing the last main window through the window system ends the app, dialogs notwithstanding.
        var dialog = host.OpenWindow(new AppWindowOptions(Page) { Parent = host.MainWindow });
        host.Platform.Injector.CloseRequest(host.MainWindow.Window.Id);
        host.Step(0);
        Assert.True(host.IsClosed);
        Assert.True(dialog.Window.IsClosed || host.IsClosed);
    }

    [Fact]
    public void AnAppWithoutMainWindowsKeepsRunningWhenToldTo()
    {
        using var host = Host(ExitPolicy.Never);
        host.MainWindow.Close();
        host.Step(0);
        Assert.False(host.IsClosed);
        host.Quit();
        Assert.True(host.IsClosed);
    }

    [Fact]
    public void CloseRequestedLetsTheAppKeepTheWindow()
    {
        using var host = Host();
        var asked = 0;
        host.MainWindow.CloseRequested += () => asked++;
        host.Platform.Injector.CloseRequest(host.MainWindow.Window.Id);
        host.Step(0);
        Assert.Equal(1, asked);
        Assert.False(host.IsClosed);
    }

    [Fact]
    public void ParentMustBeOpenAndOurs()
    {
        using var host = Host();
        var other = host.OpenWindow(new AppWindowOptions(Page));
        other.Close();
        Assert.Throws<ArgumentException>(() => host.OpenWindow(new AppWindowOptions(Page) { Parent = other }));
    }

    [Fact]
    public void MenuKeysMoveSkipDisabledItemsAndEnterPicks()
    {
        using var host = Host();
        var picked = new List<string>();
        var menu = host.ShowMenu(
            host.MainWindow,
            new Menu(
                new MenuItem("One", () => picked.Add("one")),
                MenuItem.Separator(),
                new MenuItem("Off", () => picked.Add("off")) { Enabled = false },
                new MenuItem("Two", () => picked.Add("two"))),
            10,
            10);
        host.Step(0);
        var inj = host.Platform.Injector;
        var id = host.MainWindow.Window.Id;
        Assert.True(menu.IsOpen);
        Assert.Equal(WindowRole.Popup, menu.Window.Window.Role);
        inj.KeyPress(id, Key.ArrowDown); // One
        inj.KeyPress(id, Key.ArrowDown); // Two: the separator and the disabled item are skipped
        inj.KeyPress(id, Key.ArrowDown); // wraps to One
        inj.KeyPress(id, Key.ArrowUp);   // wraps back to Two
        host.Step(0);
        Assert.True(menu.IsOpen);
        Assert.Contains("active", menu.Window.Page!.GetClassName(menu.Window.Page.FindElement("mi3")));
        inj.KeyPress(id, Key.Enter);
        host.Step(0);
        host.Step(0);
        Assert.False(menu.IsOpen);
        Assert.Equal(["two"], picked);
    }

    [Fact]
    public void EscapeAndAClickElsewhereDismissAndAClickPicks()
    {
        using var host = Host();
        var picked = 0;
        var items = new Menu(new MenuItem("Only", () => picked++));
        var inj = host.Platform.Injector;
        var id = host.MainWindow.Window.Id;

        var first = host.ShowMenu(host.MainWindow, items, 10, 10);
        host.Step(0);
        inj.KeyPress(id, Key.Escape);
        host.Step(0);
        Assert.False(first.IsOpen);

        var second = host.ShowMenu(host.MainWindow, items, 10, 10);
        host.Step(0);
        inj.PointerMove(id, 300, 200);
        inj.PointerButton(id, MouseButton.Left, true);
        host.Step(0);
        Assert.False(second.IsOpen);
        Assert.Equal(0, picked);

        var third = host.ShowMenu(host.MainWindow, items, 10, 10);
        host.Step(0);
        var row = third.Window.BoundsOf("mi0")!.Value;
        var pid = third.Window.Window.Id;
        inj.PointerMove(pid, row.X + 8, row.Y + row.H / 2);
        inj.PointerButton(pid, MouseButton.Left, true);
        inj.PointerButton(pid, MouseButton.Left, false);
        host.Step(0);
        host.Step(0);
        Assert.False(third.IsOpen);
        Assert.Equal(1, picked);
    }

    [Fact]
    public void OpeningAMenuClosesTheOneBefore()
    {
        using var host = Host();
        var a = host.ShowMenu(host.MainWindow, new Menu(new MenuItem("A")), 5, 5);
        var b = host.ShowMenu(host.MainWindow, new Menu(new MenuItem("B")), 5, 5);
        host.Step(0);
        Assert.False(a.IsOpen);
        Assert.True(b.IsOpen);
        Assert.Throws<ArgumentException>(() => host.ShowMenu(host.MainWindow, new Menu(), 0, 0));
    }

    [Fact]
    public void ShellServicesReportAMissingBusAsATypedError()
    {
        // With no session bus the services say so instead of doing nothing. The address points nowhere so a developer's real session is never reached.
        var saved = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent/oneapp-test-bus");
        try
        {
            using var host = Host();
            var task = host.Shell.NotifyAsync(new AppNotification("x"));
            for (var i = 0; i < 100 && !task.IsCompleted; i++)
            {
                host.Step(5);
            }

            Assert.True(task.IsFaulted);
            Assert.IsAssignableFrom<OnePlatform.DBus.DBusException>(task.Exception!.InnerException);
        }
        finally
        {
            Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", saved);
        }
    }
}

