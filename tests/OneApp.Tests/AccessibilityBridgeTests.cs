using System.Collections.Concurrent;
using OneApp;
using OnePlatform;
using OnePlatform.DBus;

namespace OneApp.Tests;

// The AT-SPI bridge against a fake accessibility bus: a private daemon that stands for the session bus (with org.a11y.Bus on it), a second one
// that stands for the accessibility bus (with the registry on it), and a client written from the AT-SPI interface definitions.
public sealed partial class AccessibilityBridgeTests : IDisposable
{
    private const string Page = """
        <html><head><title>Bridge test</title></head><body style="margin:0;font-size:14px">
        <h1 id="title">Hello</h1>
        <p>A paragraph.</p>
        <button id="go" style="width:100px;height:30px">Go</button>
        <button id="off" disabled style="width:100px;height:30px">Off</button>
        <input id="name" type="text" aria-label="Your name" value="Ada" style="width:150px;height:24px">
        <div id="status">idle</div>
        </body></html>
        """;

    private readonly PrivateBus _session = new();
    private readonly PrivateBus _a11y = new();
    private readonly List<AppHost> _hosts = [];
    private readonly FakeRegistry _registry;
    private readonly FakeSessionService _service;
    private readonly DBusConnection? _client;
    private readonly ConcurrentQueue<DBusMessage> _events = new();
    private AppHost? _host;

    public AccessibilityBridgeTests()
    {
        if (!_session.Available)
        {
            _registry = null!;
            _service = null!;
            return;
        }

        var reg = _a11y.Connect();
        reg.RequestName("org.a11y.atspi.Registry");
        _registry = new FakeRegistry(reg);
        var svc = _session.Connect();
        svc.RequestName("org.a11y.Bus");
        _service = new FakeSessionService(svc, _a11y.Address!) { Enabled = true };
        _client = _a11y.Connect();
    }

    public void Dispose()
    {
        foreach (var h in _hosts)
        {
            h.Dispose();
        }

        _session.Dispose();
        _a11y.Dispose();
    }

    private AppHost Start(AccessibilityMode mode = AccessibilityMode.Auto, string? sessionAddress = null, string html = Page)
    {
        _session.RequireBus();
        var host = AppHost.Create(new AppOptions(html)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 400,
            Height = 300,
            Title = "Bridge test",
            AppId = "org.example.Bridge",
            Accessibility = mode,
            SessionBusAddress = sessionAddress ?? _session.Address,
        });
        _hosts.Add(host);
        _host = host;
        return host;
    }

    // Runs host.Step on this thread while a client call runs on another: the app answers only when its loop runs.
    private T Ask<T>(Func<T> call)
    {
        var task = Task.Run(call);
        var end = DateTime.UtcNow.AddSeconds(15);
        while (!task.IsCompleted && DateTime.UtcNow < end)
        {
            _host!.Step(10);
        }

        Assert.True(task.IsCompleted, "the client call got no answer");
        return task.GetAwaiter().GetResult();
    }

    private void PumpUntil(Func<bool> done, string what)
    {
        var end = DateTime.UtcNow.AddSeconds(15);
        while (!done() && DateTime.UtcNow < end)
        {
            _host!.Step(10);
        }

        Assert.True(done(), what);
    }

    private (string Name, string Path) Connected()
    {
        PumpUntil(() => _registry.Embedded is not null, "the app never registered with the registry");
        return _registry.Embedded!.Value;
    }

    private DBusMessage Call((string Name, string Path) o, string iface, string member, params DBusValue[] args) =>
        Ask(() => _client!.Call(DBusMessage.MethodCall(o.Name, o.Path, iface, member, args), TimeSpan.FromSeconds(10)));

    private DBusValue Prop((string Name, string Path) o, string iface, string name) =>
        Call(o, "org.freedesktop.DBus.Properties", "Get", DBusValue.FromString(iface), DBusValue.FromString(name)).Body[0].GetVariant();

    private static (string, string) Ref(DBusValue v) => (v.Items[0].GetString(), v.Items[1].GetString());

    private List<(string, string)> Children((string, string) o) =>
        Call(o, "org.a11y.atspi.Accessible", "GetChildren").Body[0].Items.Select(Ref).ToList();

    private string NameOf((string, string) o) => Prop(o, "org.a11y.atspi.Accessible", "Name").GetString();

    private uint RoleOf((string, string) o) => Call(o, "org.a11y.atspi.Accessible", "GetRole").Body[0].GetUInt32();

    private ulong StatesOf((string, string) o)
    {
        var a = Call(o, "org.a11y.atspi.Accessible", "GetState").Body[0].Items;
        return a[0].GetUInt32() | ((ulong)a[1].GetUInt32() << 32);
    }

    private static bool Has(ulong states, int state) => (states & (1UL << state)) != 0;

    // Finds a descendant by role and name.
    private (string, string) Find((string, string) from, uint role, string name)
    {
        foreach (var c in Children(from))
        {
            if (RoleOf(c) == role && NameOf(c) == name)
            {
                return c;
            }

            try
            {
                return Find(c, role, name);
            }
            catch (InvalidOperationException)
            {
            }
        }

        throw new InvalidOperationException("No object with role " + role + " and name '" + name + "'.");
    }

    private void Listen()
    {
        _client!.Subscribe(new DBusMatchRule { PathNamespace = "/org/a11y/atspi/accessible", Interface = "org.a11y.atspi.Event.Object" }, _events.Enqueue);
        _client.Subscribe(new DBusMatchRule { PathNamespace = "/org/a11y/atspi/accessible", Interface = "org.a11y.atspi.Event.Window" }, _events.Enqueue);
    }

    private bool SawEvent(string member, string minor, int? detail1 = null, string? path = null) =>
        _events.ToArray().Any(m => m.Member == member && m.Body[0].GetString() == minor && (detail1 is null || m.Body[1].GetInt32() == detail1) && (path is null || m.Path == path));

    [Fact]
    public void TheAppRegistersAndItsTreeIsWalkable()
    {
        Start();
        var app = Connected();
        Assert.Equal("/org/a11y/atspi/accessible/root", app.Path);
        Assert.Equal(75u, RoleOf(app));
        Assert.Equal("OneApp", Prop(app, "org.a11y.atspi.Application", "ToolkitName").GetString());

        var windows = Children(app);
        var frame = Assert.Single(windows);
        Assert.Equal(23u, RoleOf(frame));
        Assert.Equal(Ref(Call(frame, "org.a11y.atspi.Accessible", "GetApplication").Body[0]), app);
        Assert.Equal(app, Ref(Prop(frame, "org.a11y.atspi.Accessible", "Parent")));

        var heading = Find(frame, 83, "Hello");
        Assert.Equal("1", Ask(() => ReadAttributes(heading))["level"]);
        var go = Find(frame, 43, "Go");
        var off = Find(frame, 43, "Off");
        Assert.True(Has(StatesOf(go), 11), "a button is focusable");
        Assert.True(Has(StatesOf(go), 24), "an enabled button is sensitive");
        Assert.False(Has(StatesOf(off), 24), "a disabled button is not");
        var entry = Find(frame, 79, "Your name");
        Assert.Equal("Ada", Call(entry, "org.a11y.atspi.Text", "GetText", DBusValue.FromInt32(0), DBusValue.FromInt32(-1)).Body[0].GetString());
        Assert.Contains("org.a11y.atspi.EditableText", Call(entry, "org.a11y.atspi.Accessible", "GetInterfaces").Body[0].GetStrings());
        _ = Find(frame, 116, "idle");
        var siblings = Children(Children(frame)[0]);
        Assert.Equal(siblings.IndexOf(heading), Call(heading, "org.a11y.atspi.Accessible", "GetIndexInParent").Body[0].GetInt32());

        var box = Call(go, "org.a11y.atspi.Component", "GetExtents", DBusValue.FromUInt32(1)).Body[0].Items;
        Assert.Equal(100, box[2].GetInt32());
        Assert.Equal(30, box[3].GetInt32());
        Assert.True(_host!.AccessibilityStatus.IsActive);
    }

    private Dictionary<string, string> ReadAttributes((string Name, string Path) o) =>
        _client!.Call(DBusMessage.MethodCall(o.Name, o.Path, "org.a11y.atspi.Accessible", "GetAttributes")).Body[0].Items
            .ToDictionary(e => e.Items[0].GetString(), e => e.Items[1].GetString());

    [Fact]
    public void AutoWaitsUntilTheDesktopAsksThenRegisters()
    {
        _session.RequireBus();
        _service.Enabled = false;
        var host = Start();
        Assert.Equal(AccessibilityState.Waiting, host.AccessibilityStatus.State);
        Assert.Equal(AccessibilityReason.NotRequested, host.AccessibilityStatus.Reason);
        for (var i = 0; i < 5; i++)
        {
            host.Step(10);
        }

        Assert.Null(_registry.Embedded);

        _service.Enabled = true;
        PumpUntil(() => host.AccessibilityStatus.IsActive, "the app did not start the bridge when the desktop asked");
        Assert.NotNull(_registry.Embedded);
    }

    [Fact]
    public void OnRegistersWithoutBeingAsked()
    {
        _session.RequireBus();
        _service.Enabled = false;
        Start(AccessibilityMode.On);
        Connected();
        PumpUntil(() => _host!.AccessibilityStatus.IsActive, "the bridge did not become active after registering");
    }

    [Fact]
    public void OffNeverConnects()
    {
        var host = Start(AccessibilityMode.Off);
        host.Step(0);
        Assert.Equal(AccessibilityState.Off, host.AccessibilityStatus.State);
        Assert.Equal(AccessibilityReason.Disabled, host.AccessibilityStatus.Reason);
        Assert.Null(_registry.Embedded);
    }

    [Fact]
    public void WithoutAnAccessibilityBusTheBridgeSaysWhyAndTheAppRuns()
    {
        _session.RequireBus();
        using var bare = new PrivateBus();
        var host = Start(sessionAddress: bare.Address);
        Assert.Equal(AccessibilityState.Unavailable, host.AccessibilityStatus.State);
        Assert.Equal(AccessibilityReason.NoAccessibilityBus, host.AccessibilityStatus.Reason);
        Assert.Contains("org.a11y.Bus", host.AccessibilityStatus.Detail);
        Assert.True(host.Step(0));
        Assert.Equal(1, host.MainWindow.Page!.Generation >= 0 ? 1 : 0);
    }

    [Fact]
    public void WithoutASessionBusTheBridgeSaysWhy()
    {
        _session.RequireBus();
        var host = Start(sessionAddress: "unix:path=/nonexistent/oneapp-test-bus");
        Assert.Equal(AccessibilityReason.NoSessionBus, host.AccessibilityStatus.Reason);
        Assert.True(host.Step(0));
    }

    [Fact]
    public void ARefusedRegistrationIsReportedNotThrown()
    {
        _session.RequireBus();
        _registry.Refuse = true;
        var host = Start();
        PumpUntil(() => host.AccessibilityStatus.State == AccessibilityState.Unavailable, "the refusal was not reported");
        Assert.Equal(AccessibilityReason.ConnectionFailed, host.AccessibilityStatus.Reason);
        Assert.True(host.Step(0));
    }

    [Fact]
    public void DoActionPressesTheButtonThroughThePointerPath()
    {
        var host = Start();
        var clicks = new List<string>();
        var page = host.MainWindow.Page ?? PageOf(host);
        var go = page.FindElement("go");
        page.Events.AddEventListener(OneRender.Interaction.EventTarget.Of(go), "pointerdown", _ => clicks.Add("pointerdown"));
        page.Events.AddEventListener(OneRender.Interaction.EventTarget.Of(go), "click", _ =>
        {
            clicks.Add("click");
            page.SetTextContent(page.FindElement("status"), "pressed", TestContext.Current.CancellationToken);
        });
        Listen();
        var app = Connected();
        var frame = Children(app)[0];
        var button = Find(frame, 43, "Go");
        Assert.Single(Call(button, "org.a11y.atspi.Action", "GetActions").Body[0].Items);
        Assert.True(Call(button, "org.a11y.atspi.Action", "DoAction", DBusValue.FromInt32(0)).Body[0].GetBoolean());
        Assert.Equal(["pointerdown", "click"], clicks);
        Assert.Equal("pressed", host.TextOf("status"));
        PumpUntil(() => SawEvent("PropertyChange", "accessible-name"), "no name change was announced for the status line");
        Assert.True(SawEvent("StateChanged", "focused", 1), "pressing a button focuses it");
        _ = Find(frame, 116, "pressed");
    }

    private static OneRender.Interaction.InteractivePage PageOf(AppHost host)
    {
        host.Step(0);
        return host.MainWindow.Page!;
    }

    [Fact]
    public void TabMovesFocusAndTheClientSeesIt()
    {
        var host = Start();
        PageOf(host);
        Listen();
        var app = Connected();
        var frame = Children(app)[0];
        var go = Find(frame, 43, "Go");
        var entry = Find(frame, 79, "Your name");
        var w = host.MainWindow.Window.Id;

        host.Platform.Injector.KeyPress(w, Key.Tab);
        PumpUntil(() => SawEvent("StateChanged", "focused", 1, go.Item2), "no focus event for the first button");
        Assert.True(Has(StatesOf(go), 12));

        // The disabled button is skipped; the next Tab lands in the text field.
        host.Platform.Injector.KeyPress(w, Key.Tab);
        PumpUntil(() => SawEvent("StateChanged", "focused", 1, entry.Item2), "no focus event for the text field");
        PumpUntil(() => SawEvent("StateChanged", "focused", 0, go.Item2), "the first button was not told it lost focus");
        Assert.False(Has(StatesOf(go), 12));
        Assert.True(Has(StatesOf(entry), 12));
    }

    [Fact]
    public void TypingIsAnnouncedAsTextChangesAndEditableTextTypesToo()
    {
        var host = Start();
        PageOf(host);
        Listen();
        var app = Connected();
        var frame = Children(app)[0];
        var entry = Find(frame, 79, "Your name");
        var w = host.MainWindow.Window.Id;
        host.Platform.Injector.KeyPress(w, Key.Tab);
        host.Platform.Injector.KeyPress(w, Key.Tab);
        PumpUntil(() => SawEvent("StateChanged", "focused", 1, entry.Item2), "no focus in the field");

        host.Platform.Injector.Text(w, "!!");
        PumpUntil(() => SawEvent("TextChanged", "insert"), "typing was not announced");
        var inserted = _events.ToArray().Last(m => m.Member == "TextChanged" && m.Body[0].GetString() == "insert");
        Assert.Equal("!!", inserted.Body[3].GetVariant().GetString());
        Assert.Equal(2, inserted.Body[2].GetInt32());
        Assert.Equal(0, inserted.Body[1].GetInt32());
        // Tab into a text field selects what is in it, as in a browser, so the typed text replaces "Ada".
        Assert.Equal("!!", host.TextOf("name"));
        Assert.True(SawEvent("TextChanged", "delete"));
        Assert.Equal(2, Prop(entry, "org.a11y.atspi.Text", "CaretOffset").GetInt32());
        PumpUntil(() => SawEvent("TextCaretMoved", "", 2), "no caret event");

        Assert.True(Call(entry, "org.a11y.atspi.EditableText", "SetTextContents", DBusValue.FromString("Grace")).Body[0].GetBoolean());
        Assert.Equal("Grace", host.TextOf("name"));
        Assert.Equal("Grace", Call(entry, "org.a11y.atspi.Text", "GetText", DBusValue.FromInt32(0), DBusValue.FromInt32(-1)).Body[0].GetString());
        Assert.Equal(("Grace", 0, 5), TextAt(entry, 2, 3));

        Assert.True(Call(entry, "org.a11y.atspi.EditableText", "InsertText", DBusValue.FromInt32(0), DBusValue.FromString("Dr "), DBusValue.FromInt32(3)).Body[0].GetBoolean());
        Assert.Equal("Dr Grace", host.TextOf("name"));
        Assert.Equal(("Dr ", 0, 3), TextAt(entry, 1, 1));
        Assert.True(Call(entry, "org.a11y.atspi.EditableText", "DeleteText", DBusValue.FromInt32(0), DBusValue.FromInt32(3)).Body[0].GetBoolean());
        Assert.Equal("Grace", host.TextOf("name"));
    }

    private (string, int, int) TextAt((string, string) o, int offset, uint granularity)
    {
        var r = Call(o, "org.a11y.atspi.Text", "GetStringAtOffset", DBusValue.FromInt32(offset), DBusValue.FromUInt32(granularity)).Body;
        return (r[0].GetString(), r[1].GetInt32(), r[2].GetInt32());
    }

    [Fact]
    public void StateChangesAreAnnounced()
    {
        var host = Start();
        var page = PageOf(host);
        Listen();
        var app = Connected();
        var frame = Children(app)[0];
        var off = Find(frame, 43, "Off");
        Assert.False(Has(StatesOf(off), 24));

        page.RemoveAttribute(page.FindElement("off"), "disabled", TestContext.Current.CancellationToken);
        host.MainWindow.Invalidate();
        PumpUntil(() => SawEvent("StateChanged", "sensitive", 1, off.Item2), "enabling the button was not announced");
        Assert.True(Has(StatesOf(off), 24));
    }

    [Fact]
    public void WindowsComingAndGoingAreChildrenOfTheApp()
    {
        var host = Start();
        PageOf(host);
        Listen();
        var app = Connected();
        Assert.Single(Children(app));

        var dialog = host.OpenWindow(new AppWindowOptions("<html><body><h2>Sure?</h2><button>Yes</button></body></html>") { Title = "Confirm", Parent = host.MainWindow });
        PumpUntil(() => SawEvent("ChildrenChanged", "add"), "the new window was not announced");
        PumpUntil(() => SawEvent("Create", ""), "no Window:Create");
        var windows = Children(app);
        Assert.Equal(2, windows.Count);
        Assert.Equal(16u, RoleOf(windows[1]));
        Assert.Equal("Confirm", NameOf(windows[1]));
        _ = Find(windows[1], 43, "Yes");

        dialog.Close();
        PumpUntil(() => SawEvent("ChildrenChanged", "remove"), "the closed window was not announced");
        Assert.Single(Children(app));
    }

    [Fact]
    public void ACallToAGoneObjectIsAnErrorNotStaleData()
    {
        var host = Start();
        PageOf(host);
        var app = Connected();
        var dialog = host.OpenWindow(new AppWindowOptions("<html><body><button>Yes</button></body></html>") { Parent = host.MainWindow });
        PumpUntil(() => Children(app).Count == 2, "no second window");
        var gone = Children(app)[1];
        dialog.Close();
        PumpUntil(() => Children(app).Count == 1, "the window stayed");
        var ex = Assert.Throws<DBusErrorException>(() => Call(gone, "org.a11y.atspi.Accessible", "GetRole"));
        Assert.Equal("org.freedesktop.DBus.Error.UnknownObject", ex.ErrorName);
    }

    [Fact]
    public void MalformedArgumentsAreRefused()
    {
        var host = Start();
        PageOf(host);
        var app = Connected();
        var frame = Children(app)[0];
        var ex = Assert.Throws<DBusErrorException>(() => Call(frame, "org.a11y.atspi.Accessible", "GetChildAtIndex", DBusValue.FromString("zero")));
        Assert.Equal("org.freedesktop.DBus.Error.InvalidArgs", ex.ErrorName);
        ex = Assert.Throws<DBusErrorException>(() => Call(frame, "org.a11y.atspi.Accessible", "GetChildAtIndex", DBusValue.FromInt32(99)));
        Assert.Equal("org.freedesktop.DBus.Error.InvalidArgs", ex.ErrorName);
    }

    [Fact]
    public void AnIdleAppDoesNoWorkForTheBridge()
    {
        var host = Start();
        PageOf(host);
        Connected();
        for (var i = 0; i < 5; i++)
        {
            host.Step(5);
        }

        var looks = host.AccessibilityLooks;
        var frames = host.PresentedFrames;
        for (var i = 0; i < 20; i++)
        {
            host.Step(5);
        }

        Assert.Equal(looks, host.AccessibilityLooks);
        Assert.Equal(frames, host.PresentedFrames);
    }

    // The fake registry: records the app that embeds itself and answers with its own root, as the real one does.
    private sealed class FakeRegistry
    {
        public FakeRegistry(DBusConnection bus)
        {
            Bus = bus;
            bus.Export("/org/a11y/atspi/accessible/root", new Socket(this));
        }

        public DBusConnection Bus { get; }

        public (string Name, string Path)? Embedded { get; private set; }

        public bool Refuse { get; set; }

        private sealed class Socket(FakeRegistry owner) : DBusInterfaceHandler("org.a11y.atspi.Socket")
        {
            public override DBusValue[]? HandleMethodCall(DBusMessage message)
            {
                if (message.Member != "Embed")
                {
                    return null;
                }

                if (owner.Refuse)
                {
                    throw new DBusErrorException("org.freedesktop.DBus.Error.AccessDenied", "no");
                }

                var app = message.Body[0];
                owner.Embedded = (app.Items[0].GetString(), app.Items[1].GetString());
                return [DBusValue.FromStruct(DBusValue.FromString(owner.Bus.UniqueName), DBusValue.FromObjectPath("/org/a11y/atspi/accessible/root"))];
            }
        }
    }

    // The fake of the session bus's side: org.a11y.Bus.GetAddress and org.a11y.Status.
    private sealed class FakeSessionService
    {
        private readonly DBusConnection _bus;

        public FakeSessionService(DBusConnection bus, string address)
        {
            _bus = bus;
            bus.Export("/org/a11y/bus", new Bus(address));
            bus.Export("/org/a11y/bus", new Status(this));
        }

        private bool _enabled;

        public bool Enabled
        {
            get => _enabled;
            set
            {
                _enabled = value;
                _bus.EmitPropertiesChanged("/org/a11y/bus", "org.a11y.Status", [new("IsEnabled", DBusValue.FromBoolean(value))]);
            }
        }

        private sealed class Bus(string address) : DBusInterfaceHandler("org.a11y.Bus")
        {
            public override DBusValue[]? HandleMethodCall(DBusMessage message) => message.Member == "GetAddress" ? [DBusValue.FromString(address)] : null;
        }

        private sealed class Status(FakeSessionService owner) : DBusInterfaceHandler("org.a11y.Status")
        {
            public override DBusValue[]? HandleMethodCall(DBusMessage message) => null;

            public override DBusValue? GetProperty(string name) => name switch
            {
                "IsEnabled" => DBusValue.FromBoolean(owner.Enabled),
                "ScreenReaderEnabled" => DBusValue.FromBoolean(false),
                _ => null,
            };
        }
    }
}
