using OnePlatform;
using Xunit;

namespace OneApp.Tests;

// A screen reader is attached and a text field has the focus: the caret's blink changes nothing a reader would hear, so it must not
// make the bridge look at the whole page again.
public sealed partial class AccessibilityBridgeTests
{
    [Theory]
    [InlineData(3000)]
    [InlineData(20000)]
    public void ACaretBlinkDoesNotRebuildTheAccessibilityTree(int rowCount)
    {
        var rows = string.Concat(Enumerable.Range(0, rowCount).Select(i => $"<p style=\"margin:0\">row {i}</p>"));
        var host = Start(AccessibilityMode.On, html: $"<body style=\"margin:0;font:14px/20px sans-serif\"><input id=f aria-label=Name style=\"width:300px\"><div>{rows}</div></body>");
        double now = 0;
        host.TimeSource = () => now;
        PumpUntil(() => _registry.Embedded is not null, "the app never registered with the registry");
        host.Step(0);
        var b = host.BoundsOf("f")!.Value;
        var input = host.Platform.Injector;
        var id = host.Window.Id;
        input.PointerMove(id, b.X + 5, b.Y + 5);
        host.Step(0);
        input.PointerButton(id, MouseButton.Left, true);
        input.PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        host.Step(0);
        for (var i = 0; i < 3; i++)
        {
            now += 530;
            host.Step(0);
        }

        var looks = host.AccessibilityLooks;
        for (var i = 0; i < 10; i++)
        {
            now += 530;
            host.Step(0);
        }

        Assert.Equal(looks, host.AccessibilityLooks);

        // A real change still reaches the bridge.
        input.Text(id, "a");
        host.Step(0);
        Assert.True(host.AccessibilityLooks > looks);
    }

    [Fact]
    public void ARunningAnimationDoesNotRebuildTheAccessibilityTree()
    {
        var rows = string.Concat(Enumerable.Range(0, 3000).Select(i => $"<p style=\"margin:0\">row {i}</p>"));
        var host = Start(AccessibilityMode.On, html: "<style>@keyframes s{from{transform:rotate(0)}to{transform:rotate(360deg)}}</style>" +
            $"<body style=\"margin:0\"><div>{rows}</div><div style=\"width:20px;height:20px;animation:s 1s linear infinite\"></div></body>");
        double now = 0;
        host.TimeSource = () => now;
        PumpUntil(() => _registry.Embedded is not null, "the app never registered with the registry");
        host.Step(0);
        for (var i = 0; i < 3; i++)
        {
            now += 16;
            host.Step(0);
        }

        var looks = host.AccessibilityLooks;
        for (var i = 0; i < 30; i++)
        {
            now += 16;
            host.Step(0);
        }

        Assert.Equal(looks, host.AccessibilityLooks);
    }
}
