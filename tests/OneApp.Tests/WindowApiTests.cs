using OnePlatform;

namespace OneApp.Tests;

/// <summary>The window API on the headless backend: state, place, events, displays, frameless title bars and remembered placements.</summary>
[Collection("Display environment")]
public sealed class WindowApiTests : IDisposable
{
    private const string Bar = """
        <body style="margin:0;font:14px sans-serif">
        <div id="bar" style="--app-region:drag;height:36px;background:#222;color:#fff">
          <span id="title">Title</span>
          <button id="close" style="--app-region:no-drag;float:right;height:36px">x</button>
        </div>
        <p id="body" style="margin:20px">Content</p>
        </body>
        """;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oneapp-window-" + Guid.NewGuid().ToString("N")[..8]);

    public WindowApiTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("ONEAPP_DISPLAYS", null);
        Directory.Delete(_dir, recursive: true);
    }

    private AppHost Open(AppOptions? options = null) =>
        AppHost.Create(options ?? new AppOptions(Bar) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, StateDirectory = _dir });

    [Fact]
    public void AScaleChangeRaisesScaleChangedOnceWithThePageAlreadyLaidOutAtIt()
    {
        using var host = Open();
        host.Step(0);
        var window = host.MainWindow;
        var seen = new List<float>();
        window.ScaleChanged += seen.Add;

        // A new surface is not a new scale.
        window.Handle(new PlatformEvent { Kind = PlatformEventKind.SurfaceCreated, WindowId = host.Window.Id });
        Assert.Empty(seen);

        window.Handle(new PlatformEvent { Kind = PlatformEventKind.WindowScaleChanged, WindowId = host.Window.Id, Scale = 1.5f });
        Assert.Equal(new[] { window.Scale }, seen);
    }

    [Fact]
    public void StateChangesAreRequestsThatShowInTheStateAndRaiseEvents()
    {
        using var host = Open();
        host.Step(0);
        var window = host.MainWindow;
        var states = new List<WindowState>();
        var bounds = new List<ScreenRect>();
        window.StateChanged += states.Add;
        window.BoundsChanged += bounds.Add;

        Assert.Equal(WindowState.Normal, window.State);
        window.Maximize();
        host.Step(0);
        Assert.True(window.IsMaximized);
        window.Fullscreen = true;
        host.Step(0);
        Assert.True(window.IsFullscreen);
        Assert.False(window.IsMaximized);
        window.Restore();
        host.Step(0);
        Assert.Equal(WindowState.Normal, window.State);
        Assert.Equal([WindowState.Maximized, WindowState.Fullscreen, WindowState.Normal], states);

        window.Resize(500, 350);
        window.MoveTo(40, 60);
        host.Step(0);
        Assert.Equal(new ScreenRect(40, 60, 500, 350), window.Bounds);
        Assert.Equal(new ScreenRect(40, 60, 500, 350), bounds[^1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => window.Resize(0, 10));
    }

    [Fact]
    public void MinimizeRestoreAndFocusAreTrackedAndAClosedWindowThrows()
    {
        using var host = Open();
        host.Step(0);
        var window = host.MainWindow;
        var minimized = new List<bool>();
        window.MinimizedChanged += minimized.Add;
        window.Minimize();
        host.Step(0);
        Assert.True(window.IsMinimized);
        window.Restore();
        host.Step(0);
        Assert.False(window.IsMinimized);
        Assert.Equal([true, false], minimized);

        var other = host.OpenWindow(new AppWindowOptions("<p>other</p>"));
        other.Close();
        Assert.Throws<ObjectDisposedException>(() => other.Maximize());
        Assert.Throws<ObjectDisposedException>(() => other.MoveTo(1, 1));
    }

    [Fact]
    public void HideAndShowKeepTheWindowOpen()
    {
        using var host = Open();
        var window = host.MainWindow;
        Assert.True(window.IsVisible);
        window.Hide();
        Assert.False(window.IsVisible);
        Assert.False(window.IsClosed);
        window.Show();
        Assert.True(window.IsVisible);
    }

    [Fact]
    public void ADockClickShowsTheWindowThatWasHiddenAndTellsTheApp()
    {
        using var host = Open();
        var window = host.MainWindow;
        var heard = new List<bool>();
        host.Reopened += heard.Add;
        window.Hide();
        host.ReopenApp(false);
        Assert.True(window.IsVisible);
        host.ReopenApp(true);
        Assert.Equal([false, true], heard);
        Assert.True(window.CanMinimize);
    }

    [Fact]
    public void ADockClickLeavesAMenuBarAppsWindowHiddenWhenAsked()
    {
        using var host = Open(new AppOptions(Bar) { Backend = PlatformBackendKind.Headless, UseGpu = false, ShowWindowOnReopen = false, StateDirectory = _dir });
        host.MainWindow.Hide();
        host.ReopenApp(false);
        Assert.False(host.MainWindow.IsVisible);
    }

    [Fact]
    public void AServiceThatCannotOpenReachesTheApp()
    {
        using var host = Open();
        var heard = new List<Exception>();
        host.ServiceUnavailable += heard.Add;
        var error = new OnePlatform.Shell.PortalUnavailableException("File chooser", "org.freedesktop.portal.Desktop", "org.freedesktop.portal.FileChooser", "xdg-desktop-portal");
        host.ReportServiceFailure(error);
        host.ReportServiceFailure(new OperationCanceledException());
        Assert.Same(error, Assert.Single(heard));
    }

    [Fact]
    public void OptionsStartTheWindowMaximizedAtAPlaceOrCentered()
    {
        Environment.SetEnvironmentVariable("ONEAPP_DISPLAYS", "0,0,1920,1080,1;1920,0,1280,720,2");
        using var host = Open(new AppOptions(Bar) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, StateDirectory = _dir, WindowState = WindowState.Maximized });
        Assert.True(host.MainWindow.IsMaximized);

        var placed = host.OpenWindow(new AppWindowOptions("<p>a</p>") { X = 300, Y = 200, Width = 400, Height = 300 });
        Assert.Equal(300, placed.Bounds.X);
        Assert.Equal(200, placed.Bounds.Y);

        var centered = host.OpenWindow(new AppWindowOptions("<p>b</p>") { Center = true, Width = 400, Height = 300 });
        Assert.Equal(new ScreenRect((1920 - 400) / 2, (1080 - 300) / 2, 400, 300), centered.Bounds);

        var full = host.OpenWindow(new AppWindowOptions("<p>c</p>") { State = WindowState.Fullscreen });
        Assert.True(full.IsFullscreen);

        var frameless = host.OpenWindow(new AppWindowOptions("<p>d</p>") { Frameless = true });
        Assert.Equal(DecorationKind.None, frameless.Window.Decoration);
    }

    [Fact]
    public void DisplaysAreListedWithWorkAreasAndTheWindowKnowsItsDisplay()
    {
        Environment.SetEnvironmentVariable("ONEAPP_DISPLAYS", "0,0,1920,1080,1;1920,0,1280,720,2");
        using var host = Open();
        Assert.Equal(2, host.Displays.Count);
        Assert.True(host.Displays[0].IsPrimary);
        Assert.Equal(2f, host.Displays[1].Scale);
        var window = host.MainWindow;
        window.MoveTo(2000, 100);
        Assert.Equal(host.Displays[1], window.Display);
        window.MoveToDisplay(host.Displays[0]);
        Assert.Equal(host.Displays[0], window.Display);
        Assert.Equal(new ScreenRect((1920 - 400) / 2, (1080 - 300) / 2, 400, 300), window.Bounds);
    }

    [Fact]
    public void DisplaysChangedIsRaisedWhenTheArrangementDiffers()
    {
        Environment.SetEnvironmentVariable("ONEAPP_DISPLAYS", "0,0,1920,1080,1");
        using var host = Open();
        Assert.Single(host.Displays);
        var seen = new List<int>();
        host.DisplaysChanged += d => seen.Add(d.Count);
        host.RecheckDisplays();
        Assert.Empty(seen);

        Environment.SetEnvironmentVariable("ONEAPP_DISPLAYS", "0,0,1920,1080,1;1920,0,1280,720,1");
        host.RecheckDisplays();
        Assert.Equal([2], seen);
        // A window that moves rechecks without being asked.
        Environment.SetEnvironmentVariable("ONEAPP_DISPLAYS", "0,0,1280,720,1");
        host.MainWindow.MoveTo(10, 10);
        host.Step(0);
        Assert.Equal([2, 1], seen);
    }

    [Fact]
    public void ADragAreaStartsAMoveAndANoDragChildStillClicks()
    {
        using var host = Open();
        host.Step(0);
        var id = host.MainWindow.Window.Id;
        var injector = host.Platform.Injector;
        var page = host.MainWindow.Page!;
        var clicks = 0;
        page.Events.AddEventListener(OneRender.Interaction.EventTarget.Of(page.FindElement("close")), "click", _ => clicks++);

        var title = host.BoundsOf("title")!.Value;
        injector.PointerMove(id, title.X + 5, title.Y + 5);
        injector.PointerButton(id, MouseButton.Left, true);
        injector.PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        Assert.Equal(1, host.MainWindow.TitleBarMoves);

        var close = host.BoundsOf("close")!.Value;
        injector.PointerMove(id, close.X + 5, close.Y + 5);
        injector.PointerButton(id, MouseButton.Left, true);
        injector.PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        Assert.Equal(1, host.MainWindow.TitleBarMoves);
        Assert.Equal(1, clicks);

        // Content below the bar is not a drag area.
        var body = host.BoundsOf("body")!.Value;
        injector.PointerMove(id, body.X + 5, body.Y + 5);
        injector.PointerButton(id, MouseButton.Left, true);
        injector.PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        Assert.Equal(1, host.MainWindow.TitleBarMoves);
    }

    [Fact]
    public void TheEnginesAppRegionPropertyMarksTheTitleBarWithoutTheCustomPropertySpelling()
    {
        const string page = """
            <style>#bar { app-region: drag; padding: 12px 0 0 24px; height: 24px; background: #222; color: #fff } #close { -webkit-app-region: no-drag; float: right; height: 36px }</style>
            <body style="margin:0;font:14px sans-serif">
            <div id="bar"><span id="title">Title</span><button id="close">x</button></div>
            <p id="body" style="margin:20px">Content</p>
            </body>
            """;
        using var host = Open(new AppOptions(page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, StateDirectory = _dir, Frameless = true });
        host.Step(0);
        var id = host.MainWindow.Window.Id;
        var injector = host.Platform.Injector;
        void Press(string element)
        {
            var b = host.BoundsOf(element)!.Value;
            injector.PointerMove(id, b.X + 5, b.Y + 5);
            injector.PointerButton(id, MouseButton.Left, true);
            injector.PointerButton(id, MouseButton.Left, false);
            host.Step(0);
        }

        Press("title");
        Assert.Equal(1, host.MainWindow.TitleBarMoves);
        Press("close");
        Assert.Equal(1, host.MainWindow.TitleBarMoves);
        Press("body");
        Assert.Equal(1, host.MainWindow.TitleBarMoves);
    }

    [Fact]
    public void ADoubleClickOnTheTitleBarMaximizesAndRestores()
    {
        using var host = Open();
        host.Step(0);
        var id = host.MainWindow.Window.Id;
        var injector = host.Platform.Injector;
        var title = host.BoundsOf("title")!.Value;
        void Click()
        {
            injector.PointerMove(id, title.X + 5, title.Y + 5);
            injector.PointerButton(id, MouseButton.Left, true);
            injector.PointerButton(id, MouseButton.Left, false);
            host.Step(0);
        }

        Click();
        Click();
        Assert.True(host.MainWindow.IsMaximized);
        Assert.Equal(1, host.MainWindow.TitleBarMoves);
        Assert.Equal(1, host.MainWindow.TitleBarToggles);
        Click();
        Click();
        Assert.Equal(WindowState.Normal, host.MainWindow.State);
        Assert.Equal(2, host.MainWindow.TitleBarToggles);
    }

    [Fact]
    public void AFramelessWindowResizesFromItsBorderAndShowsTheCursor()
    {
        using var host = Open(new AppOptions(Bar) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, StateDirectory = _dir, Frameless = true });
        host.Step(0);
        var window = host.MainWindow;
        var id = window.Window.Id;
        var injector = host.Platform.Injector;

        injector.PointerMove(id, window.Window.Width - 2, 150);
        host.Step(0);
        Assert.Equal(SystemCursor.EwResize, window.Window.Cursor);
        injector.PointerMove(id, 2, window.Window.Height - 2);
        host.Step(0);
        Assert.Equal(SystemCursor.SwResize, window.Window.Cursor);
        injector.PointerButton(id, MouseButton.Left, true);
        injector.PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        Assert.Equal(1, window.EdgeResizes);

        injector.PointerMove(id, 200, 150);
        host.Step(0);
        Assert.NotEqual(SystemCursor.SwResize, window.Window.Cursor);
        injector.PointerButton(id, MouseButton.Left, true);
        injector.PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        Assert.Equal(1, window.EdgeResizes);

        // A window that cannot be resized has no border to grab.
        var fixedSize = host.OpenWindow(new AppWindowOptions(Bar) { Frameless = true, Resizable = false });
        injector.PointerMove(fixedSize.Window.Id, fixedSize.Window.Width - 2, 100);
        injector.PointerButton(fixedSize.Window.Id, MouseButton.Left, true);
        host.Step(0);
        Assert.Equal(0, fixedSize.EdgeResizes);
    }

    [Fact]
    public void APlacementIsRememberedAcrossRunsAndOtherWindowsKeepTheirOwn()
    {
        var remember = new AppOptions(Bar) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, StateDirectory = _dir, RememberPlacement = true };
        using (var host = Open(remember))
        {
            host.Step(0);
            host.MainWindow.Resize(640, 420);
            host.MainWindow.MoveTo(120, 80);
            host.MainWindow.Maximize();
            host.Step(0);
            var tool = host.OpenWindow(new AppWindowOptions("<p>tool</p>") { RememberPlacement = true, PlacementId = "tool", Width = 200, Height = 150 });
            tool.Resize(222, 111);
            tool.Close();
        }

        using (var again = Open(remember))
        {
            again.Step(0);
            var window = again.MainWindow;
            Assert.True(window.IsMaximized);
            Assert.Equal(new WindowPlacement(120, 80, 640, 420, WindowState.Maximized, true), window.Placement);
            var tool = again.OpenWindow(new AppWindowOptions("<p>tool</p>") { RememberPlacement = true, PlacementId = "tool" });
            Assert.Equal(222, tool.Window.Width);
            Assert.Equal(111, tool.Window.Height);
            var plain = again.OpenWindow(new AppWindowOptions("<p>plain</p>") { Width = 300, Height = 200 });
            Assert.Equal(300, plain.Window.Width);
        }
    }


    [Fact]
    public void AHeadlessWindowMaximizedOnADescribedDisplayFillsItsWorkArea()
    {
        var previous = Environment.GetEnvironmentVariable("ONEAPP_DISPLAYS");
        Environment.SetEnvironmentVariable("ONEAPP_DISPLAYS", "0,0,1000,800");
        try
        {
            using var host = Open(new AppOptions(Bar) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
            var window = host.MainWindow;
            window.MoveTo(100, 50);
            window.Maximize();
            host.Step(0);
            Assert.Equal((0, 0, 1000, 800), (window.Bounds.X, window.Bounds.Y, window.Bounds.Width, window.Bounds.Height));
            window.Restore();
            host.Step(0);
            Assert.Equal((100, 50, 400, 300), (window.Bounds.X, window.Bounds.Y, window.Bounds.Width, window.Bounds.Height));
        }
        finally
        {
            Environment.SetEnvironmentVariable("ONEAPP_DISPLAYS", previous);
        }
    }
    [Fact]
    public void AChangedPlacementIsWrittenWithinASecondWithoutClosing()
    {
        using var host = Open(new AppOptions(Bar) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, StateDirectory = _dir, RememberPlacement = true });
        host.Step(0);
        var file = Path.Combine(_dir, "windows.json");
        host.MainWindow.Resize(555, 333);
        host.Step(0);
        Assert.False(File.Exists(file), "written at once instead of after the delay");
        Thread.Sleep(1200);
        host.Step(0);
        Assert.Contains("555", File.ReadAllText(file));
    }

    [Fact]
    public void ARememberedPlacementOffEveryDisplayIsMovedBackOn()
    {
        File.WriteAllText(Path.Combine(_dir, "windows.json"), """{"main":{"x":90000,"y":-5000,"width":400,"height":300,"state":"normal"}}""");
        Environment.SetEnvironmentVariable("ONEAPP_DISPLAYS", "0,0,1920,1080,1");
        using var host = Open(new AppOptions(Bar) { Backend = PlatformBackendKind.Headless, UseGpu = false, StateDirectory = _dir, RememberPlacement = true });
        var b = host.MainWindow.Bounds;
        Assert.InRange(b.X, 0, 1920 - 96);
        Assert.InRange(b.Y, 0, 1080 - 48);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2,3]")]
    [InlineData("""{"main":{"width":-4,"height":"tall","state":7}}""")]
    [InlineData("""{"main":{"width":99999999999,"height":300}}""")]
    public void AnUnreadableOrNonsensicalFileMeansNothingIsRemembered(string content)
    {
        File.WriteAllText(Path.Combine(_dir, "windows.json"), content);
        using var host = Open(new AppOptions(Bar) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, StateDirectory = _dir, RememberPlacement = true });
        Assert.Equal(400, host.MainWindow.Window.Width);
        Assert.Equal(WindowState.Normal, host.MainWindow.State);
    }
}
