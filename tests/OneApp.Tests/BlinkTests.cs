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

    [Fact]
    public void ARunningAnimationDoesNotAskForTheCursorAtEveryFrame()
    {
        var rows = string.Concat(Enumerable.Range(0, 3000).Select(i => $"<p style=\"margin:0\">Row {i}</p>"));
        var html = "<style>@keyframes s{from{transform:rotate(0)}to{transform:rotate(360deg)}}</style>" +
                   $"<body style=\"margin:0\"><div>{rows}</div><div style=\"width:20px;height:20px;animation:s 1s linear infinite\"></div></body>";
        using var host = AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
        double now = 0;
        host.TimeSource = () => now;
        host.Step(0);
        var id = host.Window.Id;
        host.Platform.Injector.PointerMove(id, 50, 50);
        host.Step(0);
        var window = host.MainWindow;
        var hitTests = window.CursorHitTests;
        for (var i = 0; i < 60; i++)
        {
            now += 16;
            host.Step(0);
        }

        // About a second of frames at sixty a second: the pointer was looked at on a timer (ten times), not at each frame.
        Assert.InRange(window.CursorHitTests - hitTests, 0, 12);

        // A pointer move still asks at once.
        host.Platform.Injector.PointerMove(id, 60, 60);
        host.Step(0);
        Assert.True(window.CursorHitTests > hitTests);
    }
}
