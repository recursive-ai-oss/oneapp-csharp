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

    // Records the focus events the opener and the dialog's input see, in the order they arrive.
    private static List<string> WatchFocus(AppHost host)
    {
        var seen = new List<string>();
        foreach (var id in new[] { "open", "name", "ok", "cancel" })
        {
            var target = OneRender.Interaction.EventTarget.Of(host.Page!.FindElement(id));
            foreach (var type in new[] { "blur", "focus", "focusout", "focusin" })
            {
                host.Page.Events.AddEventListener(target, type, _ => seen.Add(type + ":" + id));
            }
        }

        return seen;
    }

    [Fact]
    public void ASubmittedDialogFormClosesItAndFocusReturnsToTheOpenerInChromesOrder()
    {
        var stage = new FormDialogStage();
        using var host = Open(stage);
        Click(host, "open");
        Assert.Equal("name", host.Page!.FocusedElement.Id);
        host.CaptureRasterized().SavePng(Captures("form-dialog-open.png"));
        var seen = WatchFocus(host);
        Click(host, "ok");
        Assert.Null(host.Page.GetAttribute(host.Page.FindElement("dlg"), "open"));
        Assert.Equal("open", host.Page.FocusedElement.Id);
        Assert.Equal("close:saved;", stage.Log);
        // Chrome fires blur and focus first and the bubbling pair after them when a form closes the dialog (focusout and focusin come last).
        Assert.Equal("blur:ok,focus:open,focusout:ok,focusin:open", string.Join(",", seen.TakeLast(4)));
        host.CaptureRasterized().SavePng(Captures("form-dialog-closed.png"));
    }

    [Fact]
    public void EnterInTheDialogsInputSubmitsItAndClosingByScriptOrEscapeKeepsTheStandardOrder()
    {
        var stage = new FormDialogStage();
        using var host = Open(stage);
        Click(host, "open");
        var seen = WatchFocus(host);
        Press(host, Key.Enter);
        Assert.Equal("open", host.Page!.FocusedElement.Id);
        Assert.Equal("blur:name,focus:open,focusout:name,focusin:open", string.Join(",", seen));

        // close() from script (here a button in the dialog) and Escape: blur, focusout, focus, focusin.
        Click(host, "open");
        seen.Clear();
        Click(host, "cancel");
        Assert.Equal("open", host.Page.FocusedElement.Id);
        Assert.Contains("close:scripted;", stage.Log);
        Assert.Equal("blur:cancel,focusout:cancel,focus:open,focusin:open", string.Join(",", seen.TakeLast(4)));

        Click(host, "open");
        seen.Clear();
        Press(host, Key.Escape);
        Assert.Equal("open", host.Page.FocusedElement.Id);
        Assert.Equal("blur:name,focusout:name,focus:open,focusin:open", string.Join(",", seen));
    }

    [Fact]
    public void TheKitDialogTrapsTabAndGivesFocusBackToItsTriggerOnTheEngine()
    {
        var stage = new KitDialogStage();
        using var host = Open(stage, 500, 400);
        Click(host, "trigger");
        Assert.True(stage.DialogOpen);
        host.Step(0);
        var inside = new[] { "first", "cancel", "save" };
        Assert.Contains(host.Page!.FocusedElement.Id, inside.Concat(["", null!]));
        host.CaptureRasterized().SavePng(Captures("kit-dialog-open.png"));

        // Tab walks the dialog's controls and wraps at the end: the page's buttons before and after never get focus.
        var visited = new HashSet<string?>();
        for (var i = 0; i < 8; i++)
        {
            Press(host, Key.Tab);
            visited.Add(host.Page.FocusedElement.Id);
        }

        Assert.DoesNotContain("before", visited);
        Assert.DoesNotContain("after", visited);
        Assert.Contains("save", visited);
        for (var i = 0; i < 8; i++)
        {
            Press(host, Key.Tab);
            Press(host, Key.Tab);
            Assert.NotEqual("after", host.Page.FocusedElement.Id);
        }

        Press(host, Key.Escape);
        Assert.False(stage.DialogOpen);
        Assert.Equal("trigger", host.Page.FocusedElement.Id);
        host.CaptureRasterized().SavePng(Captures("kit-dialog-closed.png"));

        // Closed with a button inside: focus goes back to the trigger as well.
        Click(host, "trigger");
        Click(host, "save");
        Assert.False(stage.DialogOpen);
        Assert.Equal("trigger", host.Page.FocusedElement.Id);
    }

    [Fact]
    public void ASubmittedFormReachesTheHostWithItsEntriesAfterFormdata()
    {
        const string html = """
            <body><form id="f" action="/go" method="post">
            <input name="who" value="ada"><input type="checkbox" name="on" checked><input type="checkbox" name="off">
            <input type="file" name="file">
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
        Assert.Equal("", s.Get("file"));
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
