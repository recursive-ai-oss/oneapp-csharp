using OnePlatform;
using Xunit;

namespace OneApp.Tests;

// A focused text field blinks its caret; on a page of thousands of elements a blink must not cost work in proportion to the page.
public sealed class BlinkTests
{
    [Fact]
    public void ACaretBlinkDoesNotDescribeTheFormAgain()
    {
        var rows = string.Concat(Enumerable.Range(0, 3000).Select(i => $"<li><span>Row {i}</span><button>Go</button></li>"));
        var html = $"<body style=\"margin:0\"><input id=f><ul>{rows}</ul></body>";
        using var host = AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
        double now = 0;
        host.TimeSource = () => now;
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
        var window = host.MainWindow;
        for (var i = 0; i < 2; i++)
        {
            now += 530;
            host.Step(0);
        }

        var runs = window.AutofillRuns;
        var hitTests = window.CursorHitTests;
        var scans = window.ViewportFitScans;
        Assert.True(runs > 0, "focusing the field described its form");
        for (var i = 0; i < 12; i++)
        {
            now += 530;
            host.Step(0);
        }

        // Twelve blinks, and the form was not described for any of them.
        Assert.Equal(runs, window.AutofillRuns);

        // Nor was the page asked for the cursor under the pointer: a blink moves nothing beneath it.
        Assert.Equal(hitTests, window.CursorHitTests);

        // Nor was the document searched for its viewport tag again.
        Assert.Equal(scans, window.ViewportFitScans);

        // A real change still reaches the system.
        host.Platform.Injector.Text(id, "a");
        host.Step(0);
        Assert.True(window.AutofillRuns > runs);

        // A pointer move still asks.
        input.PointerMove(id, b.X + 6, b.Y + 6);
        host.Step(0);
        Assert.True(window.CursorHitTests > hitTests);
    }
}
