using OneApp;
using OnePlatform;
using OnePlatform.DBus;

namespace OneApp.Tests;

// Global hotkeys against a stand-in GlobalShortcuts portal on a private bus: a press and a release reach the app's callbacks in order.
public sealed class HotkeyTests : IDisposable
{
    private const string Iface = "org.freedesktop.portal.GlobalShortcuts";
    private const string PortalPath = "/org/freedesktop/portal/desktop";
    private const string Session = "/org/freedesktop/portal/desktop/session/test/s1";

    private readonly PrivateBus _bus = new();

    public void Dispose() => _bus.Dispose();

    [Fact]
    public async Task PressAndReleaseReachTheHotkeyCallbacks()
    {
        _bus.RequireBus();
        using var desk = _bus.Connect();
        desk.RequestName("org.freedesktop.portal.Desktop");
        desk.RequestName("org.freedesktop.impl.portal.desktop.test"); // the backend the frontend needs
        desk.Export(PortalPath, new Shortcuts(desk));

        using var host = AppHost.Create(new AppOptions("<html><body>x</body></html>")
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 200,
            Height = 100,
            AppId = "org.example.Hotkeys",
            SessionBusAddress = _bus.Address,
        });

        var events = new List<string>();
        var task = host.Shell.BindHotkeysAsync(
        [
            new Hotkey("talk", "Hold to talk", () => events.Add("down")) { PreferredTrigger = "CTRL+ALT+t", Released = () => events.Add("up") },
            new Hotkey("tap", "Tap only", () => events.Add("tap")),
        ], TestContext.Current.CancellationToken);
        Pump(host, () => task.IsCompleted, "the bind did not finish");
        Assert.Equal(2, (await task).Count);

        Emit(desk, "Activated", "talk", 100);
        Pump(host, () => events.Count == 1, "the press never arrived");
        Emit(desk, "Deactivated", "talk", 900);
        Pump(host, () => events.Count == 2, "the release never arrived");
        Assert.Equal(["down", "up"], events);

        // A hotkey given no Released callback ignores the portal's release, and an unknown id is dropped.
        Emit(desk, "Activated", "tap", 1000);
        Emit(desk, "Deactivated", "tap", 1100);
        Emit(desk, "Deactivated", "nobody", 1200);
        Emit(desk, "Activated", "talk", 1300);
        Pump(host, () => events.Count == 4, "the later press never arrived");
        Assert.Equal(["down", "up", "tap", "down"], events);
    }

    private static void Emit(DBusConnection desk, string member, string id, ulong time) =>
        desk.EmitSignal(PortalPath, Iface, member, DBusValue.FromObjectPath(Session), DBusValue.FromString(id), DBusValue.FromUInt64(time), DBusValue.FromEmptyOptions());

    private static void Pump(AppHost host, Func<bool> done, string what)
    {
        var end = DateTime.UtcNow.AddSeconds(15);
        while (!done() && DateTime.UtcNow < end)
        {
            host.Step(10);
        }

        Assert.True(done(), what);
    }

    // The portal side, written from the portal documentation: CreateSession and BindShortcuts answer through a Response signal on the request path.
    private sealed class Shortcuts(DBusConnection desk) : DBusInterfaceHandler(Iface)
    {
        public override DBusValue[]? HandleMethodCall(DBusMessage message)
        {
            Dictionary<string, DBusValue> results;
            switch (message.Member)
            {
                case "CreateSession":
                    results = new() { ["session_handle"] = DBusValue.FromString(Session) };
                    break;
                case "BindShortcuts":
                    results = new()
                    {
                        ["shortcuts"] = DBusValue.FromArray("(sa{sv})", message.Body[1].Items.Select(s => DBusValue.FromStruct(
                            s.Items[0],
                            DBusValue.FromOptions(new KeyValuePair<string, DBusValue>[]
                            {
                                new("description", s.Items[1].GetOptions()["description"]),
                                new("trigger_description", DBusValue.FromString("Press Ctrl+Alt+T")),
                            })))),
                    };
                    break;
                default:
                    return null;
            }

            var token = message.Body[^1].GetOptions()["handle_token"].GetString();
            var handle = PortalPath + "/request/" + message.Sender![1..].Replace('.', '_') + "/" + token;
            desk.Export(handle, new Request());
            desk.EmitSignal(handle, "org.freedesktop.portal.Request", "Response", DBusValue.FromUInt32(0), DBusValue.FromOptions(results));
            return [DBusValue.FromObjectPath(handle)];
        }

        public override DBusValue? GetProperty(string name) => name == "version" ? DBusValue.FromUInt32(1) : null;

        public override IReadOnlyDictionary<string, DBusValue> GetAllProperties() => new Dictionary<string, DBusValue> { ["version"] = DBusValue.FromUInt32(1) };
    }

    private sealed class Request() : DBusInterfaceHandler("org.freedesktop.portal.Request")
    {
        public override DBusValue[]? HandleMethodCall(DBusMessage message) => message.Member == "Close" ? [] : null;
    }
}
