using System.Diagnostics;
using OneApp;
using OnePlatform;
using OnePlatform.DBus;

namespace OneApp.Tests;

// The window and menu behavior that does not need a display: the headless backend gives every window kind.
public sealed class ShellTests(ITestOutputHelper output)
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
        Assert.SkipWhen(OperatingSystem.IsMacOS() || OperatingSystem.IsWindows(), "macOS and Windows use no session bus; their service errors are ShellUnavailableException");
        // With no session bus the services say so instead of doing nothing. The address points nowhere so a developer's real session is never reached.
        var saved = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nonexistent/oneapp-test-bus");
        try
        {
            // A headless app's shell is a stand-in, so ask for the real one.
            using var host = AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, DesktopServices = DesktopServicesMode.Real, AppId = "org.example.Tests" });
            var task = host.Shell.NotifyAsync(new AppNotification("x"), TestContext.Current.CancellationToken);
            // Bounded by time rather than a step count: a busy machine can take longer than a few hundred milliseconds to fail the connection and post the result back.
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
            while (!task.IsCompleted && DateTime.UtcNow < deadline)
            {
                host.Step(5);
            }

            Assert.True(task.IsFaulted);
            var error = Assert.IsAssignableFrom<OnePlatform.Shell.ShellUnavailableException>(task.Exception!.InnerException);
            Assert.IsAssignableFrom<OnePlatform.DBus.DBusException>(error.InnerException);
        }
        finally
        {
            Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", saved);
        }
    }

    [Fact]
    public async Task ASharePassesItsContentCheckAndAnswersNotAvailableWhereThereIsNoShareUi()
    {
        using var host = Host();
        var ct = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<ArgumentException>(() => host.Shell.ShareAsync(new OneApp.Device.ShareContent(), null, ct));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Shell.ShareAsync(new OneApp.Device.ShareContent { Url = "ftp://x/y" }, null, ct));
        var files = new OneApp.Device.ShareContent { Text = "t", Url = "https://example.com/", Files = [OneApp.Device.DeviceFile.FromBytes("a.txt", "text/plain", "x"u8)] };
        var done = host.Shell.ShareAsync(files, null, ct);
        var clock = Stopwatch.StartNew();
        while (!done.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(10))
        {
            host.Step(5);
        }

        var reply = await done;
        Assert.Equal(OneApp.Device.ShareOutcome.NotAvailable, reply.Outcome);
        Assert.False(string.IsNullOrEmpty(reply.Reason));
        Assert.True(host.Shell.ShareAsync(files, null, new CancellationToken(true)).IsCanceled);
    }

    [Fact]
    public void ACanceledTokenStopsEveryShellCallBeforeItStarts()
    {
        using var host = Host();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var t = cts.Token;
        Assert.True(host.Shell.NotifyAsync(new AppNotification("x"), t).IsCanceled);
        Assert.True(host.Shell.CloseNotificationAsync("x", t).IsCanceled);
        Assert.True(host.Shell.OpenFilesAsync(null, t).IsCanceled);
        Assert.True(host.Shell.OpenFolderAsync(null, t).IsCanceled);
        Assert.True(host.Shell.SaveFileAsync(null, t).IsCanceled);
        Assert.True(host.Shell.ShowTrayAsync("t", "i", [], t).IsCanceled);
        Assert.True(host.Shell.BindHotkeysAsync([], t).IsCanceled);
        Assert.True(host.Shell.TakeScreenshotAsync(false, t).IsCanceled);
    }

    [Fact]
    public void AnEmptyPageIsRefusedAndNamesTheParameter()
    {
        Assert.Equal("html", Assert.Throws<ArgumentException>(() => new AppOptions(" ")).ParamName);
        Assert.Equal("html", Assert.Throws<ArgumentException>(() => new AppWindowOptions("")).ParamName);
    }

    // The loop blocks in the operating system; Post from another thread has to end the wait. A wait that polled would show as steps while
    // idle, and one that never woke would show as seconds of latency.
    [Fact]
    public void PostFromAnotherThreadWakesTheSleepingLoop()
    {
        using var host = Host();
        host.Step(0);
        var steps = 0;
        var idle = Stopwatch.StartNew();
        while (idle.ElapsedMilliseconds < 600)
        {
            host.Step(150);
            steps++;
        }

        Assert.InRange(steps, 1, 6);

        var latencies = new List<double>();
        for (var i = 0; i < 25; i++)
        {
            using var done = new ManualResetEventSlim();
            double ms = 0;
            long sent = 0;
            _ = Task.Run(() =>
            {
                Thread.Sleep(20);
                sent = Stopwatch.GetTimestamp();
                host.Post(() =>
                {
                    ms = Stopwatch.GetElapsedTime(sent).TotalMilliseconds;
                    done.Set();
                });
            }, TestContext.Current.CancellationToken);
            while (!done.IsSet)
            {
                host.Step(5000);
            }

            latencies.Add(ms);
        }

        latencies.Sort();
        output.WriteLine($"Post to running on the UI thread, 25 runs: median {latencies[12]:F3} ms, p90 {latencies[22]:F3} ms, max {latencies[^1]:F3} ms; {steps} loop turns in 600 ms idle");
        Assert.True(latencies[^1] < 250, $"slowest wake took {latencies[^1]} ms");
    }

    [Fact]
    public void ADBusReplyWakesTheSleepingLoop()
    {
        using var bus = new PrivateBus();
        Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD(), "the session bus path is Linux's; LocalSingleInstanceTests and the Windows and macOS shell tests cover the other systems");
        Assert.SkipUnless(bus.Address is not null, "dbus-daemon is not installed");
        using var host = Host();
        host.Step(0);
        using var connection = DBusConnection.Connect(bus.Address!, host.Post);
        var latencies = new List<double>();
        for (var i = 0; i < 20; i++)
        {
            var sent = Stopwatch.GetTimestamp();
            var task = connection.CallAsync("org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "GetId");
            double ms = -1;
            var thread = Environment.CurrentManagedThreadId;
            var onUi = false;
            _ = task.ContinueWith(_ =>
            {
                ms = Stopwatch.GetElapsedTime(sent).TotalMilliseconds;
                onUi = Environment.CurrentManagedThreadId == thread;
            }, TestContext.Current.CancellationToken, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            while (ms < 0)
            {
                host.Step(5000);
            }

            Assert.True(onUi, "the reply must reach the UI thread");
            latencies.Add(ms);
        }

        latencies.Sort();
        output.WriteLine($"D-Bus call to reply handled on the UI thread, 20 runs: median {latencies[10]:F3} ms, max {latencies[^1]:F3} ms");
        Assert.True(latencies[^1] < 250, $"slowest reply took {latencies[^1]} ms");
    }

    // A second launch reaches the running copy over the bus, on its UI thread, with or without the host raising the window first. The headless
    // window accepts the raise silently, so the raise itself is checked against a real compositor, not here.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASecondLaunchReachesTheRunningCopy(bool raise)
    {
        using var bus = new PrivateBus();
        Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD(), "the session bus path is Linux's; LocalSingleInstanceTests and the Windows and macOS shell tests cover the other systems");
        Assert.SkipUnless(bus.Address is not null, "dbus-daemon is not installed");
        var saved = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", bus.Address);
        try
        {
            var options = new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, AppId = "org.example.Second", SingleInstance = true, DesktopServices = DesktopServicesMode.Real, ActivateOnSecondLaunch = raise };
            using var first = AppHost.CreateOrActivate(options, []);
            Assert.NotNull(first);
            var order = new List<string>();
            first.ActivationFailed += ex => order.Add("failed:" + ex.GetType().Name);
            first.Activated += r => order.Add("activated:" + string.Join(',', r.Arguments));
            first.Step(0);

            // The second launch is another process in real life; its call waits for the first copy's loop, so it runs beside it here.
            var second = Task.Run(() => AppHost.CreateOrActivate(options, ["--again"]), TestContext.Current.CancellationToken);
            for (var i = 0; i < 100 && !(second.IsCompleted && order.Contains("activated:--again")); i++)
            {
                first.Step(100);
            }

            Assert.Null(await second);

            Assert.Equal(["activated:--again"], order);
            Assert.Null(first.LastActivationFailure);
        }
        finally
        {
            Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", saved);
        }
    }
}
