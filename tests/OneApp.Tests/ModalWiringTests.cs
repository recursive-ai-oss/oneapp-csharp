using OnePlatform;

namespace OneApp.Tests;

/// <summary>
/// A modal dialog behaves as HTML's showModal does: the page behind is inert, focus moves in and comes back, and a form submission and a fragment
/// that points into hidden=until-found content reach the host.
/// </summary>
public sealed class ModalWiringTests
{
    private static string Captures(string name)
    {
        var dir = Path.Combine(Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") ?? Path.GetTempPath(), "modal-wiring");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, name);
    }

    private static AppHost Open(object content, int w = 400, int h = 360)
    {
        var host = content is string html
            ? AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = w, Height = h })
            : AppHost.Create(new AppOptions((OneUI.Components.Component)content) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = w, Height = h });
        host.Step(0);
        return host;
    }

    private static void Click(AppHost host, float x, float y)
    {
        var inj = host.Platform.Injector;
        inj.PointerMove(host.Window.Id, x, y);
        inj.PointerButton(host.Window.Id, MouseButton.Left, true);
        inj.PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
    }

    private static void Click(AppHost host, string id)
    {
        var b = host.BoundsOf(id)!.Value;
        Click(host, b.X + (b.W / 2), b.Y + (b.H / 2));
    }

    private static void Press(AppHost host, Key key)
    {
        var inj = host.Platform.Injector;
        inj.Key(host.Window.Id, key, true);
        inj.Key(host.Window.Id, key, false);
        host.Step(0);
    }

    [Fact]
    public void AModalWithNothingFocusableTakesFocusItselfAndTheRestOfThePageIsInert()
    {
        var stage = new ElementEventsStage();
        using var host = Open(stage);
        Click(host, "sum");
        Assert.NotNull(host.Page!.GetAttribute(host.Page.FindElement("more"), "open"));
        Click(host, "sum");

        Assert.True(host.MainWindow.ShowModalDialog("dlg"));
        host.Step(0);
        Assert.Equal("dlg", host.Page.FocusedElement.Id);
        host.CaptureRasterized().SavePng(Captures("modal-open.png"));

        // Clicks outside do nothing: the details stay shut and no popover shows.
        Click(host, "sum");
        Assert.Null(host.Page.GetAttribute(host.Page.FindElement("more"), "open"));
        Click(host, "invoker");
        Assert.Equal("", stage.Log.Replace("toggle;", ""));
        Assert.Equal("dlg", host.Page.FocusedElement.Id);

        // Tab stays inside: nothing behind the dialog takes focus.
        Press(host, Key.Tab);
        Assert.NotEqual("invoker", host.Page.FocusedElement.Id);

        Press(host, Key.Escape);
        Assert.Null(host.Page.GetAttribute(host.Page.FindElement("dlg"), "open"));
        Assert.Null(host.Page.GetAttribute(host.Page.FindElement("dlg"), "tabindex"));
        host.CaptureRasterized().SavePng(Captures("modal-closed.png"));

        // The page is live again.
        Click(host, "sum");
        Assert.NotNull(host.Page.GetAttribute(host.Page.FindElement("more"), "open"));
    }

    [Fact]
    public void AModalFocusesItsFirstControlAndEscapeGivesFocusBackToTheOpener()
    {
        var stage = new DialogStage();
        using var host = Open(stage);
        Click(host, "open");
        Assert.Equal("name", host.Page!.FocusedElement.Id);
        Click(host, "outside");
        Assert.NotEqual("outside", host.Page.FocusedElement.Id);
        host.CaptureRasterized().SavePng(Captures("modal-input.png"));
        Press(host, Key.Escape);
        Assert.Equal("open", host.Page.FocusedElement.Id);
    }

    [Fact]
    public void ASubmittedFormReachesTheHostWithItsEntriesAfterFormdata()
    {
        const string html = """
            <body><form id="f" action="/go" method="post">
            <input name="who" value="ada"><input type="checkbox" name="on" checked><input type="checkbox" name="off">
            <button id="go" name="act" value="save">Save</button></form>
            <script></script></body>
            """;
        using var host = Open(html.Replace("<script></script>", ""), 300, 200);
        var seen = new List<FormSubmission>();
        host.MainWindow.FormSubmitted += seen.Add;
        host.Page!.Events.AddEventListener(OneRender.Interaction.EventTarget.Of(host.Page.FindElement("f")), "formdata", e =>
            ((OneRender.Interaction.FormDataEvent)e).FormData.Append("extra", "1"));
        Click(host, "go");
        var s = Assert.Single(seen);
        Assert.Equal("f", s.Id);
        Assert.Equal("/go", s.Action);
        Assert.Equal("ada", s.Get("who"));
        Assert.Equal("save", s.Get("act"));
        Assert.Equal("1", s.Get("extra"));
        Assert.Null(s.Get("off"));
        Assert.NotNull(s.Get("on"));
    }

    [Fact]
    public void FollowingAFragmentIntoHiddenUntilFoundContentRevealsItAndFiresBeforematch()
    {
        const string html = """
            <body style="margin:0"><a id="l" href="#t">Go</a>
            <div id="box" hidden="until-found"><p id="t">Found</p></div>
            <p id="after">After</p></body>
            """;
        using var host = Open(html, 300, 200);
        var fired = 0;
        host.Page!.Events.AddEventListener(OneRender.Interaction.EventTarget.Of(host.Page.FindElement("box")), "beforematch", _ => fired++);
        Click(host, "l");
        Assert.Equal(1, fired);
        Assert.Null(host.Page.GetAttribute(host.Page.FindElement("box"), "hidden"));
        var b = host.BoundsOf("t")!.Value;
        Assert.True(b.H > 0);
    }
}
