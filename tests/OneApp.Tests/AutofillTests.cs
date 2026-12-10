using OneApp;
using OnePlatform;
using OneRender.Interaction;

namespace OneApp.Tests;

/// <summary>Autofill and password managers: the focused form is described to the window system, what the system fills arrives as typing, a submission offers to save, a replaced page ends the session.</summary>
public sealed class AutofillTests
{
    private const string Login = """
        <body style="margin:0;font:14px sans-serif">
        <form id="login" action="/session">
          <label for="user">Email</label>
          <input id="user" name="user" type="text" style="display:block;width:180px;height:24px">
          <input id="pass" name="pass" type="password" style="display:block;width:180px;height:24px">
          <input id="code" type="text" autocomplete="one-time-code" style="display:block;width:180px;height:24px">
          <button id="go" type="submit" style="width:80px;height:28px">Sign in</button>
        </form>
        <input id="search" type="text" style="display:block;width:180px;height:24px">
        </body>
        """;

    private static readonly string[] InputAndChange = ["input", "change"];

    private static AppHost Open(string html = Login, Action<OneRender.Interaction.InteractivePage>? setup = null)
    {
        var host = AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, Setup = setup });
        host.Step(0);
        return host;
    }

    private static void Click(AppHost host, string id)
    {
        var b = host.BoundsOf(id)!.Value;
        var inj = host.Platform.Injector;
        var w = host.MainWindow.Window.Id;
        inj.PointerMove(w, b.X + 5, b.Y + 5);
        inj.PointerButton(w, MouseButton.Left, true);
        inj.PointerButton(w, MouseButton.Left, false);
        host.Step(0);
    }

    [Fact]
    public void TheFocusedFormIsDescribedWithTheRolesBrowsersInfer()
    {
        using var host = Open();
        var window = host.MainWindow.Window;
        Assert.Empty(window.AutofillFields);
        Click(host, "user");
        var fields = window.AutofillFields;
        Assert.Equal(3, fields.Count);
        Assert.Equal([AutofillHint.Username, AutofillHint.CurrentPassword, AutofillHint.OneTimeCode], fields.Select(f => f.Hint));
        Assert.Equal([false, true, false], fields.Select(f => f.IsSecret));
        Assert.Equal("Email", fields[0].Label);
        Assert.All(fields, f => Assert.True(f.IsVisible && f.Bounds.Width > 100));
        Assert.Equal(fields[0].Id, window.AutofillFocusedId);
        // The form stays described while the focus moves within it, and it is the field that has focus that the system hears about.
        Click(host, "pass");
        Assert.Equal(fields[1].Id, window.AutofillFocusedId);
        Assert.Equal(3, window.AutofillFields.Count);
    }

    [Fact]
    public void AFieldOutsideTheFormIsNotPartOfIt()
    {
        using var host = Open();
        Click(host, "search");
        // A text field alone (no password beside it) is a form of its own with no hint: nothing for a password manager, but the system hears of it.
        var fields = host.MainWindow.Window.AutofillFields;
        Assert.Single(fields);
        Assert.Equal(AutofillHint.None, fields[0].Hint);
        Click(host, "user");
        Assert.Equal(3, host.MainWindow.Window.AutofillFields.Count);
    }

    [Fact]
    public void TwoPasswordFieldsAreANewPasswordAndAutocompleteTokensWin()
    {
        using var host = Open("""
            <body style="margin:0"><form>
            <input id="a" type="text" autocomplete="section-bill billing email" style="display:block;width:150px;height:24px">
            <input id="b" type="password" style="display:block;width:150px;height:24px">
            <input id="c" type="password" autocomplete="off" style="display:block;width:150px;height:24px">
            <input id="d" type="text" autocomplete="off" style="display:block;width:150px;height:24px">
            </form></body>
            """);
        Click(host, "a");
        var f = host.MainWindow.Window.AutofillFields;
        Assert.Equal([AutofillHint.Email, AutofillHint.NewPassword, AutofillHint.NewPassword, AutofillHint.Off], f.Select(x => x.Hint));
    }

    [Fact]
    public void WhatTheSystemFillsIsTypedInputForThePage()
    {
        var events = new List<string>();
        using var host = Open(setup: page =>
        {
            foreach (var type in InputAndChange)
            {
                page.Events.AddEventListener(EventTarget.Of(page.FindElement("user")), type, _ => events.Add(type + ":user"));
                page.Events.AddEventListener(EventTarget.Of(page.FindElement("pass")), type, _ => events.Add(type + ":pass"));
            }
        });
        Click(host, "user");
        var window = host.MainWindow.Window;
        var fields = window.AutofillFields;
        var inj = host.Platform.Injector;
        inj.Autofill(window.Id, fields[0].Id, "tester@example.test");
        inj.Autofill(window.Id, fields[1].Id, "made-up-credential");
        host.Step(0);
        Assert.Equal("tester@example.test", host.TextOf("user"));
        Assert.Equal("made-up-credential", host.TextOf("pass"));
        Assert.Equal(["input:user", "change:user", "input:pass", "change:pass"], events);
        // The new values are what the system hears next, so it can offer to save what the person ends up with.
        Assert.Equal("made-up-credential", window.AutofillFields[1].Value);
        Assert.Equal(fields[0].Id, window.AutofillFocusedId);
    }

    [Fact]
    public void AFillForAFieldThePageDisabledOrDroppedChangesNothing()
    {
        using var host = Open("""
            <body style="margin:0"><form>
            <input id="a" type="text" style="display:block;width:150px;height:24px">
            <input id="b" type="password" readonly style="display:block;width:150px;height:24px">
            </form></body>
            """);
        Click(host, "a");
        var window = host.MainWindow.Window;
        host.Platform.Injector.Autofill(window.Id, window.AutofillFields[1].Id, "x");
        host.Platform.Injector.Autofill(window.Id, 4242, "y");
        host.Step(0);
        Assert.Equal("", host.TextOf("b"));
    }

    [Fact]
    public void SubmittingTheFormOffersToSaveEvenWhenThePageHandlesItItself()
    {
        using var host = Open(setup: page =>
            page.Events.AddEventListener(EventTarget.Of(page.FindElement("login")), "submit", e => e.PreventDefault()));
        Click(host, "user");
        var window = host.MainWindow.Window;
        host.Platform.Injector.Text(window.Id, "ada");
        Click(host, "pass");
        host.Platform.Injector.Text(window.Id, "secret");
        Assert.Equal((0, 0), window.TestHooks.AutofillEnds);
        host.Platform.Injector.KeyPress(window.Id, Key.Enter);
        host.Step(0);
        Assert.Equal((1, 0), window.TestHooks.AutofillEnds);
        // The form is submitted once: staying in the same field does not start a second session.
        host.Step(0);
        Assert.Equal((1, 0), window.TestHooks.AutofillEnds);
    }

    [Fact]
    public void LeavingTheFormDropsTheSession()
    {
        using var host = Open();
        Click(host, "user");
        var window = host.MainWindow.Window;
        Click(host, "search");
        Assert.Equal((0, 1), window.TestHooks.AutofillEnds);
        Assert.Single(window.AutofillFields);
    }

    [Fact]
    public void TheFormsNodesGoingAwayDropsTheSession()
    {
        using var host = Open("""
            <body style="margin:0;font:14px sans-serif"><div id="screen">
            <form id="login" action="/session">
              <input id="user" type="text" autocomplete="username" style="display:block;width:180px;height:24px">
              <input id="pass" type="password" style="display:block;width:180px;height:24px">
            </form></div></body>
            """);
        Click(host, "user");
        var window = host.MainWindow.Window;
        Assert.Equal(2, window.AutofillFields.Count);
        Assert.Equal((0, 0), window.TestHooks.AutofillEnds);
        // The app replaces the screen's content: the system must be told the form is gone, not submitted, so it offers nothing to save.
        var page = host.MainWindow.Screen.Interactive!;
        page.SetTextContent(page.FindElement("screen"), "Signed in", TestContext.Current.CancellationToken);
        host.Step(0);
        Assert.Equal((0, 1), window.TestHooks.AutofillEnds);
    }

    [Fact]
    public void PressingTheSubmitButtonCompletesTheSession()
    {
        using var host = Open();
        Click(host, "user");
        var window = host.MainWindow.Window;
        // The pointer going down on the button moves focus there: the form stays described, with no field in focus, until the click submits it.
        Click(host, "go");
        Assert.Equal((1, 0), window.TestHooks.AutofillEnds);
    }

    [Fact]
    public void TheFocusedFieldsHintReachesTheKeyboard()
    {
        using var host = Open();
        Click(host, "pass");
        Assert.Equal(AutofillHint.CurrentPassword, host.MainWindow.Screen.AutofillFocusedHint);
        Assert.Equal(AutofillHint.CurrentPassword, host.MainWindow.Screen.TextInputOptions().Autofill);
    }
}
