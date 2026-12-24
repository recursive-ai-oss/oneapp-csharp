using OnePlatform;
using Xunit;

namespace OneApp.Tests;

// A combobox keeps the focus in its field and names the current option with aria-activedescendant: that option is what a screen reader is on.
public sealed partial class AccessibilityBridgeTests
{
    [Fact]
    public void TheActiveDescendantOfTheFocusedElementHasTheFocus()
    {
        var host = Start(AccessibilityMode.On, html: "<!DOCTYPE html><body><input id=f role=combobox aria-label=fruit aria-controls=l aria-activedescendant=a>"
            + "<ul id=l role=listbox><li id=a role=option>apple</li><li id=b role=option>pear</li></ul></body>");
        PumpUntil(() => _registry.Embedded is not null, "the app never registered with the registry");
        host.Step(0);
        var frame = Assert.Single(Children(Connected()));
        Listen();
        var b = host.BoundsOf("f")!.Value;
        var input = host.Platform.Injector;
        input.PointerMove(host.Window.Id, b.X + 5, b.Y + 5);
        input.PointerButton(host.Window.Id, MouseButton.Left, true);
        input.PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
        host.Step(0);
        var apple = Find(frame, 32, "apple");
        Assert.True(Has(StatesOf(apple), 12), "the current option has the focus");
        PumpUntil(() => SawEvent("StateChanged", "focused", 1, apple.Item2), "the client was not told the option has the focus");

        var page = PageOf(host);
        page.MutableDocument!.GetElementById("f").SetAttribute("aria-activedescendant", "b");
        page.Flush(TestContext.Current.CancellationToken);
        host.Step(0);
        host.Step(0);
        var pear = Find(frame, 32, "pear");
        PumpUntil(() => SawEvent("StateChanged", "focused", 1, pear.Item2), "the client was not told the focus moved to the next option");
        Assert.True(Has(StatesOf(pear), 12));
        Assert.False(Has(StatesOf(apple), 12));
    }
}
