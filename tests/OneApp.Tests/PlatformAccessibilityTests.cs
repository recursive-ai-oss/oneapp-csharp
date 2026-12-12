using OneApp.Accessibility;
using OnePlatform;
using OnePlatform.Accessibility;

namespace OneApp.Tests;

// The provider the platform's accessibility service reads (macOS: NSAccessibility), driven directly. Only attaching it to a window needs the
// platform bridge, so these run on the headless backend everywhere.
public sealed class PlatformAccessibilityTests : IDisposable
{
    private const string Page = """
        <html><head><title>Provider test</title></head><body style="margin:0;font-size:14px">
        <h1 id="title">Hello</h1>
        <button id="go" style="width:100px;height:30px">Go</button>
        <button id="off" disabled style="width:100px;height:30px">Off</button>
        <input id="name" type="text" aria-label="Your name" value="Ada" style="width:150px;height:24px">
        <input id="agree" type="checkbox" aria-label="Agree" style="width:20px;height:20px">
        <div id="vol" role="slider" aria-label="Volume" aria-valuenow="3" aria-valuemin="0" aria-valuemax="10" tabindex="0" style="width:100px;height:20px"></div>
        <div id="status">idle</div>
        <div id="notes" contenteditable="true" aria-label="Notes" style="width:200px;height:60px">Some notes</div>
        </body></html>
        """;

    private readonly AppHost _host;
    private readonly PlatformAccessibility _hub;
    private readonly IAccessibilityProvider _provider;

    public PlatformAccessibilityTests()
    {
        _host = AppHost.Create(new AppOptions(Page)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 400,
            Height = 300,
            Title = "Provider test",
            AppId = "org.example.Provider",
            Accessibility = AccessibilityMode.Off,
        });
        _host.Step(0);
        _hub = new PlatformAccessibility(_host, AccessibilityMode.On, "Provider test", requireSupport: false);
        _hub.Attach(_host.MainWindow);
        _provider = _hub.ProviderOf(_host.MainWindow)!;
    }

    public void Dispose()
    {
        _hub.Dispose();
        _host.Dispose();
    }

    private AccessibleNode? Find(AccessibleRole role, string? name, int from = 0)
    {
        var n = _provider.GetNode(from == 0 ? _provider.RootId : from)!;
        if (n.Role == role && (name is null || n.Name == name))
        {
            return n;
        }

        return n.Children.Select(c => Find(role, name, c)).FirstOrDefault(x => x is not null);
    }

    private void Settle()
    {
        _host.Step(0);
    }

    [Fact]
    public void AContentEditableElementIsATextAreaWithItsTextAndCaret()
    {
        var notes = Find(AccessibleRole.TextArea, "Notes");
        Assert.NotNull(notes);
        Assert.Equal("Some notes", notes!.Text);
        Assert.True(notes.States.HasFlag(AccessibleStates.Focusable));
    }

    [Fact]
    public void TheFindBarIsReachableFromTheRootWithItsFieldCountAndButtons()
    {
        Assert.Null(Find(AccessibleRole.Search, "Find in page"));

        _host.MainWindow.OpenFind("the");
        Settle();
        _hub.MarkDirty(); // on the platforms with a bridge the host does this; here the hub is not the host's
        var root = _provider.GetNode(_provider.RootId)!;
        var bar = Find(AccessibleRole.Search, "Find in page")!;
        Assert.Equal(root.Id, bar.ParentId);
        Assert.Equal(bar.Id, root.Children[^1]);

        var names = bar.Children.Select(c => _provider.GetNode(c)!).ToList();
        var field = names.Single(n => n.Name == "Find in page");
        Assert.Equal("the", field.Text);
        Assert.True(field.States.HasFlag(AccessibleStates.Focused));
        Assert.Contains(names, n => n.Role == AccessibleRole.Button && n.Name == "Next match" && n.Actions.HasFlag(AccessibleActions.Press));
        Assert.Contains(names, n => n.Name == "Previous match");
        Assert.Contains(names, n => n.Name == "Close find bar");
        Assert.Contains(names, n => n.Live == AccessibleLive.Polite);

        // A hit on the bar finds the bar's control, not the page under it.
        var f = field.Bounds;
        Assert.Equal(field.Id, _provider.HitTest(f.X + 2, f.Y + (f.Height / 2)));

        _host.MainWindow.CloseFind();
        Settle();
        _hub.MarkDirty();
        Assert.Null(Find(AccessibleRole.Search, "Find in page"));
        Assert.DoesNotContain(_provider.GetNode(_provider.RootId)!.Children, c => _provider.GetNode(c)?.Role == AccessibleRole.Search);
    }

    [Fact]
    public void RolesNamesValuesAndStatesComeFromThePage()
    {
        var root = _provider.GetNode(_provider.RootId)!;
        Assert.Equal(AccessibleRole.Document, root.Role);
        Assert.Equal(0, root.ParentId);

        var go = Find(AccessibleRole.Button, "Go")!;
        Assert.True(go.Actions.HasFlag(AccessibleActions.Press));
        Assert.True(go.Actions.HasFlag(AccessibleActions.Focus));
        Assert.Equal(root.Id, go.ParentId);
        Assert.True(go.Bounds.Width > 90 && go.Bounds.Height > 25, "bounds are the button's box in window pixels");

        var off = Find(AccessibleRole.Button, "Off")!;
        Assert.True(off.States.HasFlag(AccessibleStates.Disabled));
        Assert.False(off.Actions.HasFlag(AccessibleActions.Press));

        var field = Find(AccessibleRole.TextField, "Your name")!;
        Assert.Equal("Ada", field.Text);
        Assert.True(field.Actions.HasFlag(AccessibleActions.SetValue));
        Assert.True(field.Actions.HasFlag(AccessibleActions.SetSelection));

        var box = Find(AccessibleRole.CheckBox, "Agree")!;
        Assert.False(box.States.HasFlag(AccessibleStates.Checked));

        var slider = Find(AccessibleRole.Slider, "Volume")!;
        Assert.True(slider.HasRange);
        Assert.Equal((3d, 0d, 10d), (slider.NumberValue, slider.Minimum, slider.Maximum));

        var heading = Find(AccessibleRole.Heading, "Hello")!;
        Assert.NotNull(heading);
        Assert.Contains(_hub.Snapshot.ById.Values, n => n.Role == Atspi.Static && n.Name == "idle");
    }

    [Fact]
    public void IdsStayTheSameWhenThePageChanges()
    {
        var goBefore = Find(AccessibleRole.Button, "Go")!.Id;
        var fieldBefore = Find(AccessibleRole.TextField, "Your name")!.Id;
        var rootBefore = _provider.RootId;
        var page = _host.MainWindow.Page!;
        page.SetTextContent(page.FindElement("status"), "changed", TestContext.Current.CancellationToken);
        _host.MainWindow.Invalidate();
        _hub.MarkDirty(); // on macOS the host does this; here the hub is not the host's
        Settle();
        Assert.Equal(goBefore, Find(AccessibleRole.Button, "Go")!.Id);
        Assert.Equal(fieldBefore, Find(AccessibleRole.TextField, "Your name")!.Id);
        Assert.Equal(rootBefore, _provider.RootId);
        Assert.Contains(_hub.Snapshot.ById.Values, n => n.Name == "changed");
    }

    [Fact]
    public void PressReachesThePageThroughThePointer()
    {
        var page = _host.MainWindow.Page!;
        var events = new List<string>();
        var go = page.FindElement("go");
        page.Events.AddEventListener(OneRender.Interaction.EventTarget.Of(go), "pointerdown", _ => events.Add("pointerdown"));
        page.Events.AddEventListener(OneRender.Interaction.EventTarget.Of(go), "click", _ => events.Add("click"));
        var id = Find(AccessibleRole.Button, "Go")!.Id;
        Assert.True(_provider.Perform(id, AccessibleAction.Press, default));
        Assert.Equal(["pointerdown", "click"], events);
        Assert.Equal(id, _provider.FocusedId);
        Assert.False(_provider.Perform(Find(AccessibleRole.Button, "Off")!.Id, AccessibleAction.Press, default));
        Assert.False(_provider.Perform(int.MaxValue, AccessibleAction.Press, default));
    }

    [Fact]
    public void ThePlatformBridgeServesPhonesAndTheDesktopsThatHaveOne()
    {
        Assert.True(PlatformAccessibility.UsesPlatformBridge(onPhone: true), "iOS and Android go through the window's provider, not AT-SPI");
        Assert.Equal(OperatingSystem.IsMacOS() || OperatingSystem.IsWindows(), PlatformAccessibility.UsesPlatformBridge(onPhone: false));
    }

    [Fact]
    public void AnActionThatArrivesAsWorkInsideTheHostsPumpReachesThePageAndIsSeenAfterwards()
    {
        // On a phone the system's request is handed to the host as a work item, so it runs while the host steps.
        var page = _host.MainWindow.Page!;
        var clicks = 0;
        page.Events.AddEventListener(OneRender.Interaction.EventTarget.Of(page.FindElement("go")), "click", _ => clicks++);
        var go = Find(AccessibleRole.Button, "Go")!.Id;
        var field = Find(AccessibleRole.TextField, "Your name")!.Id;
        var results = new List<bool>();
        var looksBefore = _hub.Looks;
        _host.Post(() =>
        {
            results.Add(_provider.Perform(go, AccessibleAction.Press, default));
            results.Add(_provider.Perform(field, AccessibleAction.SetValue, new AccessibleActionArgs(Text: "Grace")));
        });
        _host.Step(0);
        Assert.Equal([true, true], results);
        Assert.Equal(1, clicks);
        Assert.Equal("Grace", page.GetValue(page.FindElement("name")));
        Settle();
        Assert.True(_hub.Looks > looksBefore, "the change is picked up and compared after the batch");
        Assert.Equal("Grace", _provider.GetNode(field)!.Text);
    }

    [Fact]
    public void SetValueTypesIntoTheFieldAndSelectionMoves()
    {
        var id = Find(AccessibleRole.TextField, "Your name")!.Id;
        Assert.True(_provider.Perform(id, AccessibleAction.SetValue, new AccessibleActionArgs(Text: "Grace")));
        Assert.Equal("Grace", _host.MainWindow.Page!.GetValue(_host.MainWindow.Page.FindElement("name")));
        var n = _provider.GetNode(id)!;
        Assert.Equal("Grace", n.Text);
        Assert.Equal(id, _provider.FocusedId);
        Assert.True(_provider.Perform(id, AccessibleAction.SetSelection, new AccessibleActionArgs(Start: 1, End: 3)));
        n = _provider.GetNode(id)!;
        Assert.Equal((1, 3), (n.SelectionStart, n.SelectionEnd));
        Assert.False(_provider.Perform(id, AccessibleAction.SetSelection, new AccessibleActionArgs(Start: 0, End: 99)), "a range outside the text is refused");
    }

    [Fact]
    public void FocusAndHitTestFindTheSameNode()
    {
        var box = Find(AccessibleRole.CheckBox, "Agree")!;
        Assert.True(_provider.Perform(box.Id, AccessibleAction.Focus, default));
        Assert.Equal(box.Id, _provider.FocusedId);
        Assert.True(_provider.GetNode(box.Id)!.States.HasFlag(AccessibleStates.Focused));
        var b = box.Bounds;
        Assert.Equal(box.Id, _provider.HitTest(b.X + b.Width / 2, b.Y + b.Height / 2));
        Assert.Equal(_provider.RootId, _provider.HitTest(399, 299));
        Assert.Equal(0, _provider.HitTest(-5, -5));
    }

    [Fact]
    public void PressingACheckboxChangesItsStateAndTheDiffSaysSo()
    {
        _hub.TakeChanges();
        var box = Find(AccessibleRole.CheckBox, "Agree")!;
        Assert.True(_provider.Perform(box.Id, AccessibleAction.Press, default));
        var after = _hub.Snapshot;
        Assert.True(_provider.GetNode(box.Id)!.States.HasFlag(AccessibleStates.Checked));
        var changes = AccessibilityDiff.Compare(_hub.TakeChanges(), after);
        Assert.Contains(changes, c => c.Kind == AccessibilityNotificationKind.StatesChanged && c.Id == box.Id);
        Assert.Contains(changes, c => c.Kind == AccessibilityNotificationKind.FocusChanged && c.Id == box.Id);
    }

    [Fact]
    public void TypingAndTextChangesAreDiffedAsValueChangesOfThatNode()
    {
        var field = Find(AccessibleRole.TextField, "Your name")!;
        _hub.TakeChanges();
        Assert.True(_provider.Perform(field.Id, AccessibleAction.SetValue, new AccessibleActionArgs(Text: "Linus")));
        var next = _hub.Snapshot;
        var changes = AccessibilityDiff.Compare(_hub.TakeChanges(), next);
        Assert.Contains(changes, c => c.Kind == AccessibilityNotificationKind.ValueChanged && c.Id == field.Id);
        Assert.DoesNotContain(changes, c => c.Kind == AccessibilityNotificationKind.NameChanged);
    }

    [Fact]
    public void ANewNodeIsAStructureChangeOfItsParent()
    {
        _hub.TakeChanges();
        var page = _host.MainWindow.Page!;
        page.SetTextContent(page.FindElement("title"), "Bonjour", TestContext.Current.CancellationToken);
        _host.MainWindow.Invalidate();
        _hub.MarkDirty(); // on macOS the host does this; here the hub is not the host's
        var next = _hub.Snapshot;
        var changes = AccessibilityDiff.Compare(_hub.TakeChanges(), next);
        var heading = Find(AccessibleRole.Heading, null)!;
        Assert.Equal("Bonjour", heading.Name);
        Assert.Contains(changes, c => c.Kind == AccessibilityNotificationKind.NameChanged && c.Id == heading.Id);
    }

    [Fact]
    public void NothingIsBuiltWhileNoClientIsConnected()
    {
        var looks = _hub.Looks;
        for (var i = 0; i < 20; i++)
        {
            _hub.MarkDirty();
            _hub.Flush();
        }

        Assert.Equal(looks, _hub.Looks);
    }

    [Fact]
    public void OffAttachesNothingAndAutoWaitsForAClient()
    {
        using var off = new PlatformAccessibility(_host, AccessibilityMode.Off, "x", requireSupport: false);
        off.Attach(_host.MainWindow);
        Assert.Null(off.ProviderOf(_host.MainWindow));
        Assert.Equal(AccessibilityState.Off, off.Status.State);
        using var auto = new PlatformAccessibility(_host, AccessibilityMode.Auto, "x", requireSupport: false);
        Assert.Equal(AccessibilityState.Waiting, auto.Status.State);
        Assert.Equal(AccessibilityState.Active, _hub.Status.State);
    }

    [Fact]
    public void AWindowWithoutABridgeIsLeftAloneWhenSupportIsRequired()
    {
        using var strict = new PlatformAccessibility(_host, AccessibilityMode.On, "x");
        strict.Attach(_host.MainWindow);
        Assert.Null(strict.ProviderOf(_host.MainWindow));
        Assert.Equal(AccessibilityReason.UnsupportedPlatform, strict.Status.Reason);
    }

    [Fact]
    public void AValueNodeStepsByTheKeysItsPageHandles()
    {
        var page = _host.MainWindow.Page!;
        var keys = new List<string>();
        var vol = page.FindElement("vol");
        page.Events.AddEventListener(OneRender.Interaction.EventTarget.Of(vol), "keydown", e => keys.Add(((OneRender.Interaction.KeyboardEvent)e).Key));
        var id = Find(AccessibleRole.Slider, "Volume")!.Id;
        Assert.True(_provider.Perform(id, AccessibleAction.Increment, default));
        Assert.True(_provider.Perform(id, AccessibleAction.Decrement, default));
        Assert.Equal(["ArrowUp", "ArrowDown"], keys);
    }
}
