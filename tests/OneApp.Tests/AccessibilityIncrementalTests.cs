using OnePlatform;
using Xunit;

namespace OneApp.Tests;

// A screen reader is attached and someone types in a text field: the bridge follows the field in place, whatever the size of the page, and the
// client is told what it needs (the text that was inserted and where the caret went).
public sealed partial class AccessibilityBridgeTests
{
    [Theory]
    [InlineData(1000)]
    [InlineData(20000)]
    [InlineData(100000)]
    public void TypingBuildsTheSameFewObjectsWhateverTheSizeOfThePage(int rowCount)
    {
        var rows = string.Concat(Enumerable.Range(0, rowCount).Select(i => $"<p style=\"margin:0\">row {i}</p>"));
        var host = Start(AccessibilityMode.On, html: $"<!DOCTYPE html><body style=\"margin:0;font:14px/20px sans-serif\"><label for=f>Name</label><input id=f style=\"width:300px\"><div>{rows}</div></body>");
        PumpUntil(() => _registry.Embedded is not null, "the app never registered with the registry");
        host.Step(0);
        var b = host.BoundsOf("f")!.Value;
        var input = host.Platform.Injector;
        var id = host.Window.Id;
        input.PointerMove(id, b.X + 5, b.Y + 5);
        input.PointerButton(id, MouseButton.Left, true);
        input.PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        host.Step(0);
        Listen();

        var before = host.AccessibilityWork;
        for (var i = 0; i < 5; i++)
        {
            input.Text(id, "k");
            host.Step(0);
            host.Step(0);
        }

        var after = host.AccessibilityWork;
        Assert.True(after.Rebuilds == before.Rebuilds, "the whole picture was built again while typing: " + after.Reason);
        Assert.True(after.Patches >= before.Patches + 5, "each character is followed in place");
        Assert.True(after.ObjectsBuilt - before.ObjectsBuilt <= 10, (after.ObjectsBuilt - before.ObjectsBuilt) + " objects were worked out for 5 characters");
        PumpUntil(() => SawEvent("TextChanged", "insert"), "the client was not told what was typed");
        // The bridge sends the caret event in the same patch, but the client reads signals as they arrive: wait for it as for the text.
        PumpUntil(() => SawEvent("TextCaretMoved", ""), "the client was not told the caret moved");
    }
}
