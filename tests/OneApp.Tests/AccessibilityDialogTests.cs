using OnePlatform;
using OnePlatform.DBus;
using Xunit;

namespace OneApp.Tests;

// A dialog opened with showModal() as a screen reader meets it: the dialog appears among the page's objects marked modal, the object that had focus
// says it lost it, and the dialog's first control says it has it, in that order.
public sealed partial class AccessibilityBridgeTests
{
    private IEnumerable<(string, string)> Walk((string, string) from)
    {
        foreach (var c in Children(from))
        {
            yield return c;
            foreach (var d in Walk(c))
            {
                yield return d;
            }
        }
    }

    [Fact]
    public void AModalDialogAppearsMarkedModalAndFocusMovesIntoIt()
    {
        _session.RequireBus();
        var stage = new DialogStage();
        var host = AppHost.Create(new AppOptions(stage)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 400,
            Height = 300,
            Title = "Bridge test",
            AppId = "org.example.Bridge",
            Accessibility = AccessibilityMode.On,
            SessionBusAddress = _session.Address,
        });
        _hosts.Add(host);
        _host = host;
        Listen();
        _client!.Subscribe(new DBusMatchRule { PathNamespace = "/org/a11y/atspi/accessible", Interface = "org.a11y.atspi.Event.Focus" }, _events.Enqueue);
        var frame = Children(Connected())[0];
        var open = Find(frame, 43, "Open");
        Assert.False(Walk(frame).Any(n => RoleOf(n) == 16), "no dialog before it is opened");

        // A person tabs to Open and presses Enter.
        var inj = host.Platform.Injector;
        inj.Key(host.Window.Id, Key.Tab, true);
        inj.Key(host.Window.Id, Key.Tab, false);
        PumpUntil(() => _events.ToArray().Any(m => m.Member == "StateChanged" && m.Body[0].GetString() == "focused" && m.Body[1].GetInt32() == 1 && m.Path == open.Item2), "Open was not focused");
        inj.Key(host.Window.Id, Key.Enter, true);
        inj.Key(host.Window.Id, Key.Enter, false);
        PumpUntil(() => _events.ToArray().Any(m => m.Member == "StateChanged" && m.Body[0].GetString() == "focused" && m.Body[1].GetInt32() == 1 && m.Path != open.Item2), "no object said it was focused");

        var dialog = Walk(frame).Single(n => RoleOf(n) == 16);
        Assert.True(Has(StatesOf(dialog), 16), "STATE_MODAL on a dialog opened by showModal");
        Assert.False(Has(StatesOf(Find(frame, 43, "Outside")), 16));

        var entry = Walk(dialog).First(n => Has(StatesOf(n), 12));
        Assert.True(Has(StatesOf(entry), 12), "the dialog's first control is focused");

        var order = _events.ToArray().Select((m, i) => (m, i)).ToList();
        int At(Func<DBusMessage, bool> f) => order.FirstOrDefault(x => f(x.m)) is { m: not null } hit ? hit.i : throw new InvalidOperationException("no such event in: " + string.Join(" | ", order.Select(x => x.m.Member + ":" + x.m.Body[0].GetString() + ":" + x.m.Path)));
        var added = At(m => m.Member == "ChildrenChanged" && m.Body[0].GetString() == "add");
        var lost = At(m => m.Member == "StateChanged" && m.Body[0].GetString() == "focused" && m.Body[1].GetInt32() == 0 && m.Path == open.Item2);
        var gained = At(m => m.Member == "StateChanged" && m.Body[0].GetString() == "focused" && m.Body[1].GetInt32() == 1 && m.Path == entry.Item2);
        Assert.True(added < gained, "the dialog is announced as a new child before focus moves into it");
        Assert.True(lost < gained, "the control that lost focus says so before the new one says it has it");
        Assert.True(_events.ToArray().Any(m => m.Member == "Focus" && m.Path == entry.Item2), "the focus event of the legacy interface for the new control");
    }
}
