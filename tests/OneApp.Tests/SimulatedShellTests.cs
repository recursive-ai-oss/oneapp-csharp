#if ONEAPP_HARNESS
using OnePlatform;
using OnePlatform.Shell;

namespace OneApp.Tests;

/// <summary>A headless app's shell is a stand-in the harness drives: notifications listed and pressed, the tray menu chosen, file dialogs answered.</summary>
[Collection("Harness listeners")]
public sealed class SimulatedShellTests : IDisposable
{
    private readonly string _dir = Path.Combine(OneApp.Harness.HarnessDirectory.Resolve(), "s" + Guid.NewGuid().ToString("N")[..8]);

    public SimulatedShellTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private AppHost Start(DesktopServicesMode mode = DesktopServicesMode.Auto) => AppHost.Create(new AppOptions("<p>x</p>")
    {
        Backend = PlatformBackendKind.Headless,
        UseGpu = false,
        DesktopServices = mode,
        Harness = "unix:" + Path.Combine(_dir, "app.sock"),
    });

    // Runs the app loop until the shell's task is done, as the host's own loop would.
    private static T Finish<T>(AppHost host, Task<T> task)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(10))
        {
            host.Step(5);
        }

        return task.GetAwaiter().GetResult();
    }

    private static void Finish(AppHost host, Task task)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(10))
        {
            host.Step(5);
        }

        task.GetAwaiter().GetResult();
    }

    [Fact]
    public void AHeadlessAppUsesStandInsAndARealOneAsksForTheDesktop()
    {
        using var host = Start();
        Assert.True(host.Shell.IsSimulated);
        using var real = Start(DesktopServicesMode.Real);
        Assert.False(real.Shell.IsSimulated);
    }

    [Fact]
    public void TheTrayMenuIsListedAndItsEntriesChosenByPath()
    {
        using var host = Start();
        var chosen = new List<string>();
        Finish(host, host.Shell.ShowTrayAsync("Tray test", "none",
        [
            new TrayMenuItem { Label = "&Open", Click = () => chosen.Add("open") },
            TrayMenuItem.Separator(),
            new TrayMenuItem { Label = "More", Children = [new TrayMenuItem { Label = "Deep", Click = () => chosen.Add("deep") }] },
            new TrayMenuItem { Label = "Off", Enabled = false, Click = () => chosen.Add("off") },
            new TrayMenuItem { Label = "Mute", Checked = true, Click = () => chosen.Add("mute") },
        ], TestContext.Current.CancellationToken));
        HarnessTests.Drive(host, null, async s =>
        {
            var bar = (await s.Call("menu_bar")).Json;
            var tray = bar.GetProperty("tray");
            Assert.True(tray.GetProperty("visible").GetBoolean());
            var items = tray.GetProperty("items");
            Assert.Equal(5, items.GetArrayLength());
            Assert.Equal("Open", items[0].GetProperty("title").GetString());
            // Every item states whether it is checked, not only the checked ones.
            Assert.False(items[0].GetProperty("checked").GetBoolean());
            Assert.True(items[4].GetProperty("checked").GetBoolean());
            Assert.Equal("Deep", items[2].GetProperty("items")[0].GetProperty("title").GetString());
            Assert.False((await s.Call("menu_bar", """{"path":"tray > Open"}""")).IsError);
            Assert.False((await s.Call("menu_bar", """{"path":"tray > More > Deep"}""")).IsError);
            Assert.True((await s.Call("menu_bar", """{"path":"tray > Off"}""")).IsError);
            Assert.True((await s.Call("menu_bar", """{"path":"tray > Nope"}""")).IsError);
            return 0;
        });
        Assert.Equal(["open", "deep"], chosen);
    }

    [Fact]
    public void ARemovedTrayItemIsListedAsHiddenAndAnAppThatNeverMadeOneHasNoTrayKey()
    {
        using var host = Start();
        HarnessTests.Drive(host, null, async s =>
        {
            Assert.False((await s.Call("menu_bar")).Json.TryGetProperty("tray", out _));
            return 0;
        });
        var handle = host.Shell.ShowTrayAsync("Tray test", "none", [new TrayMenuItem { Label = "Open", Click = () => { } }], TestContext.Current.CancellationToken);
        Finish(host, handle);
        host.Shell.Tray!.Dispose();
        HarnessTests.Drive(host, null, async s =>
        {
            var tray = (await s.Call("menu_bar")).Json.GetProperty("tray");
            Assert.False(tray.GetProperty("visible").GetBoolean());
            Assert.Equal(0, tray.GetProperty("items").GetArrayLength());
            return 0;
        });
    }

    [Fact]
    public void NotificationsAreRecordedAndTheirButtonsPressed()
    {
        using var host = Start();
        var log = new List<string>();
        host.Shell.NotificationActivated += (id, action) => log.Add($"event {id} {action}");
        Finish(host, host.Shell.NotifyAsync(new AppNotification("Export complete")
        {
            Body = "Your report is ready.",
            Id = "export",
            Clicked = () => log.Add("clicked"),
            Buttons = [("Open", () => log.Add("open")), ("Dismiss", () => log.Add("dismiss"))],
        }, TestContext.Current.CancellationToken));
        HarnessTests.Drive(host, null, async s =>
        {
            var list = (await s.Call("notifications")).Json.GetProperty("notifications");
            Assert.Equal(1, list.GetArrayLength());
            Assert.Equal("Export complete", list[0].GetProperty("title").GetString());
            Assert.Equal("Dismiss", list[0].GetProperty("buttons")[1].GetString());
            Assert.False((await s.Call("notifications", """{"action":"click","button":"Dismiss"}""")).IsError);
            Assert.False((await s.Call("notifications", """{"action":"click","id":"export","button":"0"}""")).IsError);
            Assert.False((await s.Call("notifications", """{"action":"click"}""")).IsError);
            Assert.True((await s.Call("notifications", """{"action":"click","button":"Nope"}""")).IsError);
            Assert.True((await s.Call("notifications", """{"action":"click","id":"other"}""")).IsError);
            var closed = (await s.Call("notifications", """{"action":"close"}""")).Json;
            Assert.Equal(0, closed.GetProperty("notifications").GetArrayLength());
            Assert.True((await s.Call("notifications", """{"action":"click"}""")).IsError);
            return 0;
        });
        Assert.Equal(["dismiss", "event export button1", "open", "event export button0", "clicked", "event export default"], log);
    }

    [Fact]
    public void ANotificationWithTheSameIdReplacesTheOldOne()
    {
        using var host = Start();
        Finish(host, host.Shell.NotifyAsync(new AppNotification("one") { Id = "a" }, TestContext.Current.CancellationToken));
        Finish(host, host.Shell.NotifyAsync(new AppNotification("two") { Id = "a" }, TestContext.Current.CancellationToken));
        Assert.Single(host.Shell.Simulation.Notifications);
        Assert.Equal("two", host.Shell.Simulation.Notifications[0].Title);
    }

    [Fact]
    public void AFileDialogWaitsForTheHarnessAndGetsItsAnswer()
    {
        using var host = Start();
        var file = Path.Combine(_dir, "sample.txt");
        File.WriteAllText(file, "x");
        var pending = host.Shell.OpenFilesAsync(new FileDialogOptions { Title = "Choose", Filters = [("Text", ["*.txt"])] }, TestContext.Current.CancellationToken);
        var folder = host.Shell.OpenFolderAsync(null, TestContext.Current.CancellationToken);
        var save = host.Shell.SaveFileAsync(new FileDialogOptions { SuggestedName = "out.txt" }, TestContext.Current.CancellationToken);
        HarnessTests.Drive(host, null, async s =>
        {
            var status = (await s.Call("native_dialog")).Json;
            Assert.True(status.GetProperty("open").GetBoolean());
            var dialogs = status.GetProperty("dialogs");
            Assert.Equal(3, dialogs.GetArrayLength());
            Assert.Equal("open-files", dialogs[0].GetProperty("kind").GetString());
            Assert.Equal("Choose", dialogs[0].GetProperty("title").GetString());
            Assert.Equal("*.txt", dialogs[0].GetProperty("filters")[0].GetProperty("globs")[0].GetString());
            Assert.Equal("out.txt", dialogs[2].GetProperty("suggestedName").GetString());

            // Answers a real dialog could not give are the test's mistake and leave the dialog open.
            Assert.True((await s.Call("native_dialog", """{"action":"accept"}""")).IsError);
            Assert.True((await s.Call("native_dialog", JsonString("accept", Path.Combine(_dir, "missing.txt")))).IsError);
            Assert.True((await s.Call("native_dialog", JsonString("accept", file, file))).IsError);
            Assert.Equal(3, (await s.Call("native_dialog")).Json.GetProperty("dialogs").GetArrayLength());

            Assert.False((await s.Call("native_dialog", JsonString("accept", file))).IsError);
            Assert.False((await s.Call("native_dialog", """{"action":"cancel"}""")).IsError);
            Assert.False((await s.Call("native_dialog", JsonString("accept", Path.Combine(_dir, "out.txt")))).IsError);
            Assert.True((await s.Call("native_dialog", """{"action":"cancel"}""")).IsError);
            return 0;
        });
        Assert.Equal([file], Finish(host, pending));
        Assert.Null(Finish(host, folder));
        Assert.Equal(Path.Combine(_dir, "out.txt"), Finish(host, save));
    }

    [Fact]
    public void PickedItemsAreReadAndWrittenThroughStreams()
    {
        using var host = Start();
        var file = Path.Combine(_dir, "sample.txt");
        File.WriteAllText(file, "hello");
        var pick = host.Shell.PickFilesAsync(null, TestContext.Current.CancellationToken);
        var save = host.Shell.PickSaveFileAsync(new FileDialogOptions { SuggestedName = "out.txt" }, TestContext.Current.CancellationToken);
        var folder = host.Shell.PickFolderAsync(null, TestContext.Current.CancellationToken);
        HarnessTests.Drive(host, null, async s =>
        {
            Assert.False((await s.Call("native_dialog", JsonString("accept", file))).IsError);
            Assert.False((await s.Call("native_dialog", JsonString("accept", Path.Combine(_dir, "out.txt")))).IsError);
            Assert.False((await s.Call("native_dialog", JsonString("accept", _dir))).IsError);
            return 0;
        });
        var picked = Assert.Single(Finish(host, pick));
        Assert.Equal("sample.txt", picked.Name);
        Assert.Equal(5, picked.Length);
        Assert.Equal("text/plain", picked.MimeType);
        using (var read = new StreamReader(picked.OpenRead()))
        {
            Assert.Equal("hello", read.ReadToEnd());
        }

        var target = Finish(host, save)!;
        using (var write = target.OpenWrite())
        {
            write.Write("saved"u8);
        }

        Assert.Equal("saved", File.ReadAllText(Path.Combine(_dir, "out.txt")));
        var dir = Finish(host, folder)!;
        Assert.True(dir.IsFolder);
        Assert.Contains(dir.List(), e => e.Name == "sample.txt");
        Assert.Throws<InvalidOperationException>(() => dir.OpenRead());
        Assert.Throws<InvalidOperationException>(() => picked.List());
    }

    [Fact]
    public void CancellingTheTokenWithdrawsTheDialog()
    {
        using var host = Start();
        using var cts = new CancellationTokenSource();
        var pending = host.Shell.OpenFilesAsync(null, cts.Token);
        host.Step(5);
        Assert.Single(host.Shell.Simulation.Dialogs);
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => Finish(host, pending));
        Assert.Empty(host.Shell.Simulation.Dialogs);
    }

    [Fact]
    public void HotkeysBindAndArePressedThroughTheHarness()
    {
        using var host = Start();
        var pressed = 0;
        var bound = Finish(host, host.Shell.BindHotkeysAsync([new Hotkey("go", "Go", () => pressed++) { PreferredTrigger = "CTRL+ALT+g" }], TestContext.Current.CancellationToken));
        Assert.Equal("CTRL+ALT+g", bound[0].TriggerDescription);
        HarnessTests.Drive(host, null, async s =>
        {
            Assert.False((await s.Call("press_hotkey", """{"id":"go"}""")).IsError);
            Assert.True((await s.Call("press_hotkey", """{"id":"nope"}""")).IsError);
            return 0;
        });
        Assert.Equal(1, pressed);
    }

    [Fact]
    public void ScreenshotsAreATypedErrorNotASilentOne()
    {
        using var host = Start();
        var error = Assert.Throws<ShellUnavailableException>(() => Finish(host, host.Shell.TakeScreenshotAsync(false, TestContext.Current.CancellationToken)));
        Assert.Contains("headless", error.Message);
    }

    [Fact]
    public void ADesktopWithNoSessionBusIsATypedErrorOnTheRealShell()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "the session bus is Linux's");
        using var host = AppHost.Create(new AppOptions("<p>x</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false, DesktopServices = DesktopServicesMode.Real, SessionBusAddress = "unix:path=" + Path.Combine(_dir, "none.sock") });
        var error = Assert.ThrowsAny<ShellUnavailableException>(() => Finish(host, host.Shell.OpenFilesAsync(null, TestContext.Current.CancellationToken)));
        Assert.Contains("session bus", error.Message);
    }

    [Fact]
    public void ASingleInstanceAppRunsHeadlessWithoutABusAsTheOnlyInstance()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Linux's single instance rides on the session bus; the other systems use a local socket");
        var saved = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=" + Path.Combine(_dir, "none.sock"));
        try
        {
            var options = new AppOptions("<p>x</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false, SingleInstance = true, AppId = "org.example.HeadlessOnly" };
            using var first = AppHost.CreateOrActivate(options, []);
            using var second = AppHost.CreateOrActivate(options, []);
            Assert.NotNull(first);
            Assert.NotNull(second);
            Assert.True(first.Shell.IsSimulated);
        }
        finally
        {
            Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", saved);
        }
    }

    [Fact]
    public void ASingleInstanceAppOnTheRealShellWithAnUnreachableBusStartsOnTheLocalSocket()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Linux's single instance rides on the session bus; the other systems use a local socket");
        var saved = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS");
        var savedTmp = Environment.GetEnvironmentVariable("TMPDIR");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=" + Path.Combine(_dir, "none.sock"));
        // The socket lives in the temp folder and a Unix socket path is limited to 108 characters.
        Environment.SetEnvironmentVariable("TMPDIR", "/tmp");
        try
        {
            var options = new AppOptions("<p>x</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false, SingleInstance = true, AppId = "org.example.NeedsBus" + Environment.ProcessId, DesktopServices = DesktopServicesMode.Real };
            using var host = AppHost.CreateOrActivate(options, []);
            Assert.NotNull(host);
        }
        finally
        {
            Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", saved);
            Environment.SetEnvironmentVariable("TMPDIR", savedTmp);
        }
    }

    private static string JsonString(string action, params string[] paths) =>
        System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object> { ["action"] = action, ["paths"] = paths });
}
#endif
