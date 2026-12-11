using OneApp;
using OneApp.Settings;
using OnePlatform;
using Relay;

namespace Relay.Tests;

/// <summary>
/// Relay's screens, settings and languages driven as a person uses them on the headless backend: clicks, the system's back gesture, the mouse's back
/// button and Alt+Left; the saved choices across a restart; and the Arabic layout.
/// </summary>
[Collection("Relay apps")]
public sealed class NavigationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "relay-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        Strings.SetCulture("en");
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private (AppHost Host, RelayApp App) Open(int width = 1280, int height = 800, bool persistent = false)
    {
        foreach (var message in OneApp.Kit.ToastModel.Default.Items.ToList())
        {
            OneApp.Kit.ToastModel.Default.Dismiss(message.Id);
        }

        var storage = persistent ? (ISettingsStorage)new FileSettingsStorage(_dir) : new MemorySettingsStorage();
        var app = new RelayApp(new SettingsStore<RelaySettings>(storage, RelayJson.Default.RelaySettings));
        var host = AppHost.Create(new AppOptions(app) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = width, Height = height, Router = app.Router, UrlSchemes = ["relay"] });
        host.Step(0);
        host.Step(0);
        return (host, app);
    }

    private static void Click(AppHost host, string id)
    {
        var b = host.BoundsOf(id) ?? throw new InvalidOperationException("no box for #" + id);
        host.Platform.Injector.PointerMove(host.Window.Id, b.X + b.W / 2, b.Y + b.H / 2);
        host.Step(0);
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Left, true);
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
        host.Step(0);
    }

    private static void Type(AppHost host, string id, string text)
    {
        Click(host, id);
        host.Platform.Injector.Text(host.Window.Id, text);
        host.Step(0);
    }

    private static bool Exists(AppHost host, string id) => host.BoundsOf(id) is { W: > 0 };

    private static string Url(RelayApp app) => app.Router.Current.Url;

    private static void SaveCapture(AppHost host, string name)
    {
        if (Environment.GetEnvironmentVariable("RELAY_TEST_CAPTURES") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            host.CaptureRasterized().SavePng(Path.Combine(dir, name + ".png"));
        }
    }

    [Fact]
    public void AListOpensADetailPageAndBackReturnsToTheListAsItWas()
    {
        var (host, app) = Open();
        using var _ = host;
        Click(host, "nav-deployments");
        Assert.Equal("/deployments", Url(app));
        Type(host, "search", "billing");
        var shown = host.TextOf("count");
        Assert.NotEqual("Showing 1-8 of 28", shown);

        // The first row's link opens its page.
        var first = app.Store.Query("billing", "all", "all", SortKey.Started, true)[0].Id;
        Click(host, "open-" + first);
        Assert.Equal("/deployments/" + first, Url(app));
        Assert.Equal("Deployment " + first, host.TextOf("page-title"));
        Assert.True(Exists(host, "back"));
        Assert.Equal(2, app.Router.Stack.Count);
        Assert.Equal("Deployments", host.TextOf("nav-deployments")?.Trim());
        SaveCapture(host, "detail-en");

        Type(host, "detail-notes", "check the canary first");
        Click(host, "back");
        Assert.Equal("/deployments", Url(app));
        Assert.Equal(shown, host.TextOf("count"));
        Assert.Equal("billing", host.TextOf("search"));

        // Forward returns to the page, and what was typed there is still there.
        Assert.True(app.Router.Forward());
        host.Step(0);
        Assert.Equal("check the canary first", host.TextOf("detail-notes"));
    }

    [Fact]
    public void TheSystemBackGestureMouseButtonAndAltLeftAllGoBack()
    {
        var (host, app) = Open();
        using var _ = host;
        Click(host, "nav-deployments");
        var id = app.Store.All[0].Id;
        void OpenDetail()
        {
            app.Router.Reset("/deployments");
            host.Step(0);
            Click(host, "open-" + id);
            Assert.Equal("/deployments/" + id, Url(app));
        }

        OpenDetail();
        host.Platform.Injector.Back(host.Window.Id);
        host.Step(0);
        host.Step(0);
        Assert.Equal("/deployments", Url(app));

        OpenDetail();
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Back, true);
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Back, false);
        host.Step(0);
        host.Step(0);
        Assert.Equal("/deployments", Url(app));
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Forward, true);
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Forward, false);
        host.Step(0);
        Assert.Equal("/deployments/" + id, Url(app));

        host.Platform.Injector.Key(host.Window.Id, Key.LeftAlt, true);
        host.Platform.Injector.KeyPress(host.Window.Id, Key.ArrowLeft);
        host.Platform.Injector.Key(host.Window.Id, Key.LeftAlt, false);
        host.Step(0);
        host.Step(0);
        Assert.Equal("/deployments", Url(app));
        host.Platform.Injector.Key(host.Window.Id, Key.LeftAlt, true);
        host.Platform.Injector.KeyPress(host.Window.Id, Key.ArrowRight);
        host.Platform.Injector.Key(host.Window.Id, Key.LeftAlt, false);
        host.Step(0);
        Assert.Equal("/deployments/" + id, Url(app));
    }

    [Fact]
    public void AnOpenDialogTakesTheBackGestureBeforeTheRouterDoes()
    {
        var (host, app) = Open();
        using var _ = host;
        Click(host, "nav-deployments");
        Click(host, "open-" + app.Store.All[0].Id);
        Click(host, "new-deployment");
        Assert.True(Exists(host, "deploy-dialog") || host.Page!.Page.Document.Root.QuerySelectorAll("[aria-modal=\"true\"]").Count > 0);
        host.Platform.Injector.Back(host.Window.Id);
        host.Step(0);
        host.Step(0);
        Assert.Empty(host.Page!.Page.Document.Root.QuerySelectorAll("[aria-modal=\"true\"]"));
        Assert.StartsWith("/deployments/", Url(app));
        host.Platform.Injector.Back(host.Window.Id);
        host.Step(0);
        Assert.Equal("/deployments", Url(app));
    }

    [Fact]
    public void TheBackGestureAtTheRootLeavesTheApp()
    {
        var (host, _) = Open();
        using var _2 = host;
        Assert.False(host.IsClosed);
        host.Platform.Injector.Back(host.Window.Id);
        host.Step(0);
        host.Step(0);
        Assert.True(host.IsClosed);
    }

    [Fact]
    public void ALinkThatOpensTheAppGoesToItsScreen()
    {
        var (host, app) = Open();
        using var _ = host;
        var id = app.Store.All[3].Id;
        Assert.True(host.PostUrl("relay://deployments/" + id));
        host.Step(0);
        host.Step(0);
        Assert.Equal("/deployments/" + id, Url(app));
        Assert.Equal("Deployment " + id, host.TextOf("page-title"));
        host.PostUrl("relay://deployments/../secret");
        host.Step(0);
        Assert.Equal("/deployments/" + id, Url(app));
        host.PostUrl("relay://nothing/here");
        host.Step(0);
        host.Step(0);
        Assert.Equal("Page not found", host.TextOf("page-title"));
    }

    [Fact]
    public void FocusMovesToTheNewPagesHeadingAndTheMoveIsAnnounced()
    {
        var (host, app) = Open();
        using var _ = host;
        Click(host, "nav-services");
        Assert.Equal("Services", host.TextOf("page-title"));
        Assert.Equal("Services, page", host.TextOf("announcer"));
        Assert.Equal("page-title", host.Page!.FocusedElement.IsNull ? null : host.Page.FocusedElement.GetAttribute("id"));
    }

    [Fact]
    public void ChoicesAreKeptAcrossARestart()
    {
        var (first, _) = Open(persistent: true);
        using (first)
        {
            Click(first, "toggle-theme");
            Click(first, "nav-settings");
            Click(first, "language");
            Press(first, Key.ArrowDown);
            Press(first, Key.Enter);
        }

        Assert.True(File.Exists(Path.Combine(_dir, "settings.json")));
        Strings.SetCulture("en");
        var (second, app) = Open(persistent: true);
        using (second)
        {
            Assert.True(app.Dark);
            Assert.Equal("ar", Strings.Current.CultureName);
            Assert.Equal("rtl", second.Page!.Page.Document.Root.QuerySelector("#app").GetAttribute("dir"));
        }
    }

    private static void Press(AppHost host, Key key)
    {
        host.Platform.Injector.KeyPress(host.Window.Id, key);
        host.Step(0);
        host.Step(0);
    }

    [Fact]
    public void SwitchingToArabicTranslatesTheAppAndMirrorsTheLayout()
    {
        var (host, app) = Open();
        using var _ = host;
        Click(host, "nav-deployments");
        Click(host, "open-" + app.Store.All[0].Id);
        var ltr = host.BoundsOf("sidebar")!.Value;
        Assert.Equal(0, ltr.X, 1);
        SaveCapture(host, "detail-ltr");
        Click(host, "nav-settings");
        Click(host, "language");
        Press(host, Key.ArrowDown);
        Press(host, Key.Enter);

        Assert.Equal("ar", Strings.Current.CultureName);
        Assert.Equal("rtl", host.Page!.Page.Document.Root.QuerySelector("#app").GetAttribute("dir"));
        Assert.Equal("الإعدادات", host.TextOf("page-title"));
        Assert.Equal("نظرة عامة", host.TextOf("nav-overview")?.Trim());
        var rtl = host.BoundsOf("sidebar")!.Value;
        // The sidebar moved to the right edge: the layout mirrored.
        Assert.True(rtl.X > host.Window.Width / 2f, $"sidebar at x={rtl.X}");
        SaveCapture(host, "settings-ar");

        app.Router.Reset("/deployments");
        host.Step(0);
        Click(host, "open-" + app.Store.All[0].Id);
        Assert.Equal("عملية النشر " + app.Store.All[0].Id, host.TextOf("page-title"));
        SaveCapture(host, "detail-ar");
        // Dates and numbers follow the language too (when the system has its culture data).
        if (OneApp.Localization.CultureSupport.HasCultureData)
        {
            Assert.Contains("ث", host.TextOf("fact-duration"));
            Assert.Equal(Strings.Current.Date(app.Store.All[0].Started, "f"), host.TextOf("fact-started"));
        }
    }
}
