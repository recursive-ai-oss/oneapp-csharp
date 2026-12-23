using OneApp.Navigation;
using OnePlatform.DBus;
using OnePlatform;
using OnePlatform.Shell;

namespace OneApp.Tests;

/// <summary>Links that open the app, lifecycle changes, taskbar status, login start, permissions and see-through windows, on the headless backend.</summary>
public sealed class IntegrationTests
{
    private const string Page = "<html><body style=\"margin:0\"><div id=box style=\"width:40px;height:40px;background:rgba(255,0,0,0.5)\"></div></body></html>";

    private static AppOptions Options(bool transparent = false) =>
        new(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 100, Height = 100, UrlSchemes = ["oneappdemo"], Transparent = transparent };

    [Fact]
    public void ALinkReachesUrlOpenedOnTheNextTurnAndBadLinksAreDropped()
    {
        using var host = AppHost.Create(Options());
        var links = new List<string>();
        host.UrlOpened += links.Add;
        Assert.True(host.PostUrl("oneappdemo:open?id=3"));
        Assert.False(host.PostUrl("no scheme here"));
        Assert.False(host.PostUrl("oneappdemo:x\ny"));
        Assert.Empty(links);
        host.Step(0);
        Assert.Equal(["oneappdemo:open?id=3"], links);
        Assert.Equal(["oneappdemo"], host.UrlSchemes);
    }

    [Fact]
    public void ADocumentReachesDocumentOpenedAndAMissingFileIsDropped()
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory("oneapp-doc").FullName, "a.note");
        File.WriteAllText(file, "hello");
        try
        {
            using var host = AppHost.Create(Options());
            var seen = new List<(string Name, string Text)>();
            host.DocumentOpened += d =>
            {
                using (d)
                using (var reader = new StreamReader(d.OpenRead()))
                {
                    seen.Add((d.Name, reader.ReadToEnd()));
                }
            };
            Assert.True(host.PostDocument(file));
            Assert.False(host.PostDocument(Path.Combine(Path.GetDirectoryName(file)!, "missing.note")));
            Assert.Empty(seen);
            host.Step(0);
            Assert.Equal([("a.note", "hello")], seen);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
        }
    }

    [Fact]
    public void ADocumentWithNoListenerIsDisposedNotLeaked()
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory("oneapp-doc").FullName, "a.note");
        File.WriteAllText(file, "x");
        try
        {
            using var host = AppHost.Create(Options());
            Assert.True(host.PostDocument(file));
            host.Step(0);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
        }
    }

    [Fact]
    public void FileTypesOfAHeadlessAppAreOnlyDeclaredAndRecentListsAreLeftAlone()
    {
        var options = new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 100, Height = 100, AppId = "dev.example.docs", OpenDocuments = true, DocumentTypes = [new DocumentType { Extension = "note", MimeType = "application/x-example-note" }] };
        using var host = AppHost.Create(options);
        Assert.Single(options.DocumentTypes);
        // Stand-ins never write to the machine: the recent list is not touched either.
        host.AddRecentDocument("/nonexistent/a.note");
        host.ClearRecentDocuments();
    }

    [Fact]
    public void LifecycleChangesAreRaisedAndTrackTheForeground()
    {
        using var host = AppHost.Create(Options());
        var seen = new List<AppLifecycleState>();
        host.LifecycleChanged += seen.Add;
        Assert.True(host.IsInForeground);
        host.SimulateLifecycle(AppLifecycleState.Paused);
        Assert.False(host.IsInForeground);
        host.SimulateLifecycle(AppLifecycleState.LowMemory);
        host.SimulateLifecycle(AppLifecycleState.Resumed);
        host.SimulateLifecycle(AppLifecycleState.SessionEnding);
        Assert.True(host.IsInForeground);
        Assert.Equal([AppLifecycleState.Paused, AppLifecycleState.LowMemory, AppLifecycleState.Resumed, AppLifecycleState.SessionEnding], seen);
    }

    [Fact]
    public void TheTaskbarStatusOfAHeadlessAppIsRememberedAndChecked()
    {
        using var host = AppHost.Create(Options());
        var w = host.MainWindow;
        Assert.True(w.CanShowTaskbarStatus);
        w.SetTaskbarProgress(TaskbarProgressState.Normal, 0.4);
        w.SetBadgeCount(3);
        Assert.Equal((TaskbarProgressState.Normal, 0.4, 3), (w.TaskbarState, w.TaskbarFraction, w.BadgeCount));
        w.SetTaskbarProgress(TaskbarProgressState.Indeterminate, 0.9);
        Assert.Equal(0, w.TaskbarFraction);
        Assert.Throws<ArgumentOutOfRangeException>(() => w.SetTaskbarProgress(TaskbarProgressState.Normal, 1.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => w.SetBadgeCount(-1));
    }

    [Fact]
    public async Task AutostartOfAHeadlessAppTouchesNoFile()
    {
        using var host = AppHost.Create(Options());
        Assert.Equal(AutostartState.Disabled, host.GetAutostartState());
        await host.EnableAutostartAsync(["--background"], TestContext.Current.CancellationToken);
        Assert.Equal(AutostartState.Enabled, host.GetAutostartState());
        await host.DisableAutostartAsync(TestContext.Current.CancellationToken);
        Assert.Equal(AutostartState.Disabled, host.GetAutostartState());
    }

    [Fact]
    public void ADevelopmentRunStartsTheSameAssemblyAtLogin()
    {
        var dll = Path.Combine(Path.GetTempPath(), "notes", "Notes.dll");
        var (exe, args) = AppHost.AutostartCommand("/usr/share/dotnet/dotnet", dll, ["--background"]);
        Assert.Equal("/usr/share/dotnet/dotnet", exe);
        Assert.Equal([dll, "--background"], args);

        if (OperatingSystem.IsWindows())
        {
            var (winExe, winArgs) = AppHost.AutostartCommand(@"C:\Program Files\dotnet\dotnet.exe", dll, []);
            Assert.Equal(@"C:\Program Files\dotnet\dotnet.exe", winExe);
            Assert.Equal([dll], winArgs);
        }

        // An apphost, a NativeAOT binary or an AppImage is its own program: the system layer uses it as it is.
        var (own, ownArgs) = AppHost.AutostartCommand("/opt/notes/notes", "/opt/notes/notes", ["--background"]);
        Assert.Null(own);
        Assert.Equal(["--background"], ownArgs);
        Assert.Null(AppHost.AutostartCommand("/usr/bin/dotnet", "/opt/tool", []).Executable);
    }

    [Fact]
    public async Task PermissionsAnswerWhatTheStandInIsGiven()
    {
        using var host = AppHost.Create(Options());
        Assert.Equal(PermissionStatus.Granted, await host.GetPermissionStatusAsync(PermissionKind.Camera, TestContext.Current.CancellationToken));
        host.SetSimulatedPermission(PermissionKind.Camera, PermissionStatus.Denied);
        Assert.Equal(PermissionStatus.Denied, await host.RequestPermissionAsync(PermissionKind.Camera, TestContext.Current.CancellationToken));
        Assert.Equal(PermissionStatus.Granted, await host.RequestPermissionAsync(PermissionKind.Microphone, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => host.GetPermissionStatusAsync((PermissionKind)99, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ATransparentWindowKeepsAlphaWhereThePageIsClear()
    {
        using var host = AppHost.Create(Options(transparent: true));
        Assert.True(host.MainWindow.Window.IsTransparent);
        host.Step(0);
        var frame = host.MainWindow.CaptureRasterized();
        var px = frame.Rgba;
        int At(int x, int y) => (y * frame.Width + x) * 4;
        // Clear page area: alpha 0. Inside the box: the page's own half-alpha red, straight alpha.
        Assert.Equal(0, px[At(80, 80) + 3]);
        var inBox = At(10, 10);
        Assert.InRange(px[inBox + 3], 126, 129);
        Assert.True(px[inBox] > 250 && px[inBox + 1] < 5, "the colour channels stay straight, not scaled by alpha");
    }

    [Fact]
    public void AnOpaqueWindowCapturesWhiteWherePageIsClear()
    {
        using var host = AppHost.Create(Options());
        host.Step(0);
        var frame = host.MainWindow.CaptureRasterized();
        Assert.Equal(255, frame.Rgba[(80 * frame.Width + 80) * 4 + 3]);
    }

    [Fact]
    public void WebFileAndMailSchemesAreNotDelivered()
    {
        using var host = AppHost.Create(new AppOptions("<p>hi</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 100, Height = 100, UrlSchemes = ["http", "HTTPS", "file", "mailto", "oneappdemo"] });
        // The platform takes links from the command line and from a later launch by these schemes alone; the app's own list is as written.
        Assert.Equal(["oneappdemo"], host.Platform.Options.UrlSchemes);
        Assert.Equal(5, host.UrlSchemes.Count);
    }

    [Fact]
    public void ARegistrationForAProgramRunByDotnetNamesTheAssembly()
    {
        using var host = AppHost.Create(Options());
        var dll = Path.GetFullPath("App.dll");
        var scheme = host.SchemeRegistration("oneappdemo", "/usr/bin/dotnet", "App.dll");
        Assert.Equal("/usr/bin/dotnet", scheme.Executable);
        Assert.Equal([dll], scheme.Arguments);
        var types = host.DocumentRegistration("/usr/bin/dotnet", "App.dll");
        Assert.Equal([dll], types.Arguments);
        // A program with its own executable is left to the platform's default.
        Assert.Null(host.SchemeRegistration("oneappdemo", "/opt/app/App", "/opt/app/App.dll").Executable);
    }

    [Fact]
    public void ALinkTheSystemDeliversReachesTheAppOnlyWithItsOwnScheme()
    {
        using var host = AppHost.Create(Options());
        var links = new List<string>();
        host.UrlOpened += links.Add;

        // The macOS, iOS and Android backends hand what the system gave them to the platform as it is.
        foreach (var link in (string[])["https://example.org/x", "mailto:a@example.org", "file:///etc/hosts", "other:thing", "ONEAPPDEMO:mine"])
        {
            Assert.True(host.Platform.PostUrl(link));
        }

        host.Step(0);
        Assert.Equal(["ONEAPPDEMO:mine"], links);
        Assert.False(host.PostUrl("https://example.org/x"));
        Assert.False(host.PostUrl("other:thing"));
    }

    [Fact]
    public void AnAndroidWebLinkReachesUrlOpenedButNotTheRouter()
    {
        var router = new Router(new RouteTable().Add("item", "/item/{id}"));
        using var host = AppHost.Create(new AppOptions("<p>hi</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 100, Height = 100, Router = router });
        host.DeliversWebLinks = true;
        var links = new List<string>();
        host.UrlOpened += links.Add;

        foreach (var link in (string[])["https://example.org/item/5", "HTTP://example.org/item/6", "mailto:a@example.org", "file:///etc/hosts", "other:thing"])
        {
            Assert.True(host.Platform.PostUrl(link));
        }

        host.Step(0);
        Assert.Equal(["https://example.org/item/5", "HTTP://example.org/item/6"], links);
        Assert.Equal("/", router.Current.Url);
        Assert.False(host.PostUrl("https://example.org/item/7"));
    }

    [Fact]
    public void ADbusOpenDeliversTheAppsLinksAndItsDocumentsAndNothingElse()
    {
        using var bus = new PrivateBus();
        bus.RequireBus();
        var file = Path.GetTempFileName();
        try
        {
            using var host = AppHost.Create(new AppOptions("<p>hi</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 100, Height = 100, UrlSchemes = ["http", "oneappdemo"], OpenDocuments = true });
            // An app opens the files on its own command line, and `dotnet test` names its pipe there: let that go by first.
            host.Step(0);
            var links = new List<string>();
            var documents = 0;
            host.UrlOpened += links.Add;
            host.DocumentOpened += d =>
            {
                documents++;
                d.Dispose();
            };

            const string Id = "org.example.links";
            var activated = 0;
            using var single = SingleInstance.Acquire(bus.Connect(host.Post), Id, [], r =>
            {
                host.HandleSecondLaunch(r.Arguments, r);
                activated++;
            });
            var reply = bus.Connect().CallAsync(Id, SingleInstance.ObjectPathFor(Id), "org.freedesktop.Application", "Open",
                DBusValue.FromStrings(["http://example.org/x", "https://example.org/y", "mailto:a@example.org", "other:thing", "oneappdemo:mine", new Uri(file).AbsoluteUri]),
                DBusValue.FromEmptyOptions());
            for (var i = 0; i < 500 && (!reply.IsCompleted || activated == 0); i++)
            {
                host.Step(0);
                // Not an await: the host resumes those on its own loop, which this loop is turning.
                Thread.Sleep(10);
            }

            Assert.True(reply.IsCompletedSuccessfully, "Open was not answered");
            host.Step(0);
            host.Step(0);
            Assert.Equal(["oneappdemo:mine"], links);
            Assert.Equal(1, documents);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
