using OnePlatform;
using OneApp.Rendering;
using OneRender.Interaction;

namespace OneApp.Tests;

/// <summary>Following links, fragment scrolling, window key hooks, keys with nothing focused and access keys, in a headless window.</summary>
public sealed class LinkTests
{
    private const string Page = """
        <a id="ext" href="https://example.com/a?b=1">web</a>
        <a id="mail" href="mailto:hi@example.com">mail</a>
        <a id="rel" href="other.html">relative</a>
        <a id="blank" href="https://example.com/new" target="_blank">blank</a>
        <a id="frag" href="#target">jump</a>
        <a id="toplink" href="#top">top</a>
        <a id="nowhere" href="#nothing-here">nowhere</a>
        <a id="bare" href="#">bare</a>
        <div style="height:1500px">spacer</div>
        <h2 id="target">Target</h2>
        <div style="height:1500px">more</div>
        """;

    private static (AppHost Host, List<string> Opened) Open(string html, Action<InteractivePage>? setup = null, bool openLinks = true)
    {
        var opened = new List<string>();
        var host = AppHost.Create(new AppOptions(html)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 400,
            Height = 300,
            Setup = setup,
            UrlOpener = opened.Add,
            OpenLinks = openLinks,
        });
        host.Step(0);
        return (host, opened);
    }

    private static void Click(AppHost host, string id)
    {
        var b = host.BoundsOf(id)!.Value;
        var inj = host.Platform.Injector;
        inj.PointerMove(host.Window.Id, b.X + 3, b.Y + 3);
        inj.PointerButton(host.Window.Id, MouseButton.Left, true);
        inj.PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
    }

    private static double ScrollTop(AppHost host)
    {
        var p = host.MainWindow.Page!;
        return p.Layout.ScrollTop(p.Page.Document.Root.QuerySelector("html"));
    }

    [Fact]
    public void AClickOnAWebLinkReachesTheHookThenTheOpener()
    {
        var (host, opened) = Open(Page);
        using var _ = host;
        var seen = new List<string>();
        host.MainWindow.LinkActivated += e => seen.Add("window:" + e.Kind + ":" + e.Url + ":" + opened.Count);
        host.LinkActivated += e => seen.Add("host:" + e.Href + ":" + opened.Count);
        Click(host, "ext");
        Assert.Equal(["window:External:https://example.com/a?b=1:0", "host:https://example.com/a?b=1:0"], seen);
        Assert.Equal(["https://example.com/a?b=1"], opened);
        Click(host, "mail");
        Assert.Equal("mailto:hi@example.com", opened[^1]);
        Click(host, "blank");
        Assert.Equal("https://example.com/new", opened[^1]);
    }

    [Fact]
    public void EnterOnAFocusedLinkFollowsIt()
    {
        var (host, opened) = Open(Page);
        using var _ = host;
        var inj = host.Platform.Injector;
        inj.KeyPress(host.Window.Id, Key.Tab);
        inj.KeyPress(host.Window.Id, Key.Enter);
        host.Step(0);
        Assert.Equal(["https://example.com/a?b=1"], opened);
    }

    [Fact]
    public void HandledOrPreventedLinksAreNotOpened()
    {
        var (host, opened) = Open(Page, p => p.Events.AddEventListener(EventTarget.Of(p.FindElement("mail")), "click", e => e.PreventDefault()));
        using var _ = host;
        host.MainWindow.LinkActivated += e => e.Handled = e.Href.Contains("example.com/new", StringComparison.Ordinal);
        Click(host, "mail");
        Click(host, "blank");
        Assert.Empty(opened);
        Click(host, "ext");
        Assert.Single(opened);
    }

    [Fact]
    public void OpenLinksOffLeavesTheHookTheOnlyHandler()
    {
        var (host, opened) = Open(Page, openLinks: false);
        using var _ = host;
        var kinds = new List<LinkKind>();
        host.LinkActivated += e => kinds.Add(e.Kind);
        Click(host, "ext");
        Assert.Empty(opened);
        Assert.Equal([LinkKind.External], kinds);
    }

    [Fact]
    public void RelativeLinksGoToTheHookOnly()
    {
        var (host, opened) = Open(Page);
        using var _ = host;
        LinkActivation? seen = null;
        host.LinkActivated += e => seen = e;
        Click(host, "rel");
        Assert.Empty(opened);
        Assert.Equal(LinkKind.Other, seen!.Kind);
        Assert.Equal("other.html", seen.Href);
    }

    [Fact]
    public void OpenUrlChecksTheAddressAndRecords()
    {
        var (host, opened) = Open(Page);
        using var _ = host;
        host.OpenUrl("https://example.com/x");
        host.MainWindow.OpenUrl("tel:+15550100");
        Assert.Equal(["https://example.com/x", "tel:+15550100"], opened);
        Assert.Throws<ArgumentException>(() => host.OpenUrl("file:///etc/passwd"));
        Assert.Throws<ArgumentException>(() => host.OpenUrl("other.html"));
    }

    [Fact]
    public void AFailingOpenerIsReportedNotThrownIntoTheInputLoop()
    {
        using var host = AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, DesktopServices = DesktopServicesMode.Real });
        host.Step(0);
        var failures = new List<string>();
        host.LinkOpenFailed += (url, ex) => failures.Add(url + " " + ex.GetType().Name);
        Click(host, "ext");
        Assert.Single(failures);
    }

    [Fact]
    public void AFragmentLinkScrollsItsTargetToTheTopOfTheViewport()
    {
        var (host, opened) = Open(Page);
        using var _ = host;
        Assert.Equal(0, ScrollTop(host));
        Click(host, "frag");
        Assert.Empty(opened);
        var p = host.MainWindow.Page!;
        var rect = p.Layout.GetBoundingClientRect(p.FindElement("target"));
        Assert.True(ScrollTop(host) > 1000);
        Assert.InRange(rect.Y, -1, 1);
    }

    [Fact]
    public void TopAndBareHashScrollBackAndUnknownFragmentsDoNothing()
    {
        var (host, _) = Open(Page);
        using var _ = host;
        var p = host.MainWindow.Page!;
        Click(host, "nowhere");
        Assert.Equal(0, ScrollTop(host));
        foreach (var fragment in new[] { "top", "TOP", "" })
        {
            p.ScrollViewportTo(0, 800);
            PageScreen.GoToFragment(p, fragment);
            Assert.Equal(0, ScrollTop(host));
        }

        // Following the link itself.
        p.ScrollViewportTo(0, 0);
        Click(host, "toplink");
        Assert.Equal(0, ScrollTop(host));
    }

    [Fact]
    public void AFragmentInsideAnOverflowBoxScrollsTheBoxAndTheDocument()
    {
        const string html = """
            <a id="go" href="#deep">go</a>
            <div style="height:400px">pad</div>
            <div id="box" style="width:200px;height:100px;overflow:auto">
              <div style="height:600px">rows</div>
              <p id="deep">deep</p>
              <div style="height:600px">end</div>
            </div>
            <div style="height:1200px">after</div>
            """;
        var (host, _) = Open(html);
        using var _ = host;
        var p = host.MainWindow.Page!;
        Click(host, "go");
        Assert.True(p.Layout.ScrollTop(p.FindElement("box")) > 500);
        Assert.True(ScrollTop(host) > 300);
        var box = p.Layout.GetBoundingClientRect(p.FindElement("box"));
        var deep = p.Layout.GetBoundingClientRect(p.FindElement("deep"));
        Assert.InRange(deep.Y - box.Y, -1, 1);
    }

    [Fact]
    public void ANamedAnchorIsAFragmentTargetAndAFocusableOneTakesFocus()
    {
        const string html = """
            <a id="g1" href="#old">old</a> <a id="g2" href="#field">field</a>
            <div style="height:1200px">pad</div>
            <a name="old">old anchor</a>
            <input id="field" />
            """;
        var (host, _) = Open(html);
        using var _ = host;
        Click(host, "g2");
        Assert.Equal("field", host.MainWindow.Page!.FocusedElement.Id);
        host.MainWindow.Page!.ScrollViewportTo(0, 0);
        host.Step(0);
        Click(host, "g1");
        Assert.True(ScrollTop(host) > 500);
    }

    [Fact]
    public void KeysWithNothingFocusedReachARootHandlerAndTheWindowHooks()
    {
        var palette = new Palette();
        using var host = AppHost.Create(new AppOptions(palette) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
        host.Step(0);
        var preview = new List<string>();
        var unhandled = new List<string>();
        host.MainWindow.PreviewKey += e => preview.Add(e.Key + (e.IsDown ? "v" : "^"));
        host.MainWindow.KeyUnhandled += e => unhandled.Add(e.Key + (e.IsDown ? "v" : "^"));
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        Assert.True(host.MainWindow.Page!.FocusedElement.IsNull);
        inj.Key(id, Key.LeftControl, true);
        inj.KeyPress(id, Key.K);
        inj.Key(id, Key.LeftControl, false);
        host.Step(0);
        Assert.True(palette.Open);
        Assert.Contains("kv", preview);
        // The root handler cancelled it, so the unhandled hook did not see the press (it still sees the release).
        Assert.DoesNotContain("kv", unhandled);
        Assert.Contains("k^", unhandled);
        Assert.Equal("palette", host.TextOf("palette"));
    }

    [Fact]
    public void ThePreviewHookCanTakeAKeyFromThePage()
    {
        const string html = "<input id=f autofocus>";
        var (host, _) = Open(html);
        using var _ = host;
        host.MainWindow.Screen.FocusNode(host.MainWindow.Page!.FindElement("f"));
        host.MainWindow.PreviewKey += e => e.Handled = e.Key == "x";
        var inj = host.Platform.Injector;
        inj.KeyPress(host.Window.Id, Key.X);
        inj.KeyPress(host.Window.Id, Key.Y);
        host.Step(0);
        Assert.Equal("y", host.TextOf("f"));
    }

    [Fact]
    public void AltPlusAnAccessKeyFocusesAndActivates()
    {
        var palette = new Palette();
        using var host = AppHost.Create(new AppOptions(palette) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
        host.Step(0);
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        void Chord(Key k)
        {
            // The access key chord is Alt, and Control with Option on macOS.
            if (OperatingSystem.IsMacOS())
            {
                inj.Key(id, Key.LeftControl, true);
            }

            inj.Key(id, Key.LeftAlt, true);
            inj.KeyPress(id, k);
            inj.Key(id, Key.LeftAlt, false);
            if (OperatingSystem.IsMacOS())
            {
                inj.Key(id, Key.LeftControl, false);
            }

            host.Step(0);
        }

        Chord(Key.G);
        Assert.Equal(1, palette.Clicks);
        Assert.Equal("go", host.MainWindow.Page!.FocusedElement.Id);
        Chord(Key.N);
        Assert.Equal("name", host.MainWindow.Page!.FocusedElement.Id);
        Assert.Equal(1, palette.Clicks);
        // Without Alt the key is just a key.
        inj.KeyPress(id, Key.G);
        host.Step(0);
        Assert.Equal(1, palette.Clicks);
    }

    [Fact]
    public void TheAccessKeyChordIsAltOnWindowsAndLinuxAndControlOptionOnMac()
    {
        Assert.True(AppWindow.IsAccessKeyChord(OnePlatform.KeyModifiers.Alt, mac: false));
        Assert.True(AppWindow.IsAccessKeyChord(OnePlatform.KeyModifiers.Alt | OnePlatform.KeyModifiers.Shift, mac: false));
        Assert.False(AppWindow.IsAccessKeyChord(OnePlatform.KeyModifiers.None, mac: false));
        Assert.False(AppWindow.IsAccessKeyChord(OnePlatform.KeyModifiers.Alt | OnePlatform.KeyModifiers.Control, mac: false));
        Assert.True(AppWindow.IsAccessKeyChord(OnePlatform.KeyModifiers.Alt | OnePlatform.KeyModifiers.Control, mac: true));
        Assert.False(AppWindow.IsAccessKeyChord(OnePlatform.KeyModifiers.Alt, mac: true));
    }

    [Fact]
    public void ThePreventedKeydownSkipsTheAccessKey()
    {
        var (host, _) = Open("<button id=b accesskey=b>b</button>", p => p.Events.AddEventListener(EventTarget.Window, "keydown", e => e.PreventDefault()));
        using var _ = host;
        var inj = host.Platform.Injector;
        inj.Key(host.Window.Id, Key.LeftAlt, true);
        inj.KeyPress(host.Window.Id, Key.B);
        inj.Key(host.Window.Id, Key.LeftAlt, false);
        host.Step(0);
        Assert.True(host.MainWindow.Page!.FocusedElement.IsNull);
    }
}
