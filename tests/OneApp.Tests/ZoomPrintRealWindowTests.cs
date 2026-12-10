using System.Diagnostics;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>
/// A real X11 window on a display the run owns (an Xvfb the job started), driven by real key events from the X server's input extension: Ctrl and + zooms the window, and
/// Ctrl and P prints through a stand-in for the Print portal on a private bus. Runs only when <c>ONEAPP_REAL_WINDOW=1</c> and <c>xdotool</c> is installed; the keys go to the focused
/// window of that display, which is the app's own.
/// </summary>
public sealed class ZoomPrintRealWindowTests : IClassFixture<PrivateBus>
{
    private const string Html = "<title>Real window</title><style>body{margin:0;font:16px sans-serif} #box{width:240px;height:120px;background:#3b82f6;color:#fff;font-size:20px} @media print{#box{background:#000}}</style><div id=box>Zoom and print</div>";
    private readonly PrivateBus _bus;

    public ZoomPrintRealWindowTests(PrivateBus bus) => _bus = bus;

    private static void Keys(AppHost host, string chord)
    {
        var start = new ProcessStartInfo("xdotool") { UseShellExecute = false };
        start.ArgumentList.Add("key");
        start.ArgumentList.Add("--clearmodifiers");
        start.ArgumentList.Add(chord);
        using var p = Process.Start(start)!;
        var clock = Stopwatch.StartNew();
        while (!p.HasExited && clock.Elapsed < TimeSpan.FromSeconds(10))
        {
            host.Step(5);
        }

        Assert.True(p.HasExited, "xdotool did not finish");
        for (var i = 0; i < 20; i++)
        {
            host.Step(10);
        }
    }

    [Fact]
    public void RealKeysZoomTheWindowAndPrintThroughThePortal()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("ONEAPP_REAL_WINDOW") == "1" && OperatingSystem.IsLinux(), "set ONEAPP_REAL_WINDOW=1 on a display the run owns to drive a real window");
        _bus.RequireBus();
        var outDir = Environment.GetEnvironmentVariable("ONEAPP_TEST_OUT") is { Length: > 0 } d ? d : Path.Combine(Path.GetTempPath(), "oneapp-real-window");
        Directory.CreateDirectory(outDir);
        using var desk = _bus.ConnectWithUnixFds();
        using var portal = new PrintPortalTests.Portal(desk);
        using var host = AppHost.Create(new AppOptions(Html)
        {
            Title = "OneApp real window",
            Width = 640,
            Height = 400,
            Backend = PlatformBackendKind.X11,
            AppId = "org.example.RealWindow",
            SessionBusAddress = _bus.Address,
            Accessibility = AccessibilityMode.Off,
        });
        var window = host.MainWindow;
        for (var i = 0; i < 100 && window.PresentedFrames < 2; i++)
        {
            host.Step(20);
        }

        Assert.True(window.PresentedFrames >= 1, "the window drew nothing");
        var id = window.Window.NativeHandle.Window.ToString(System.Globalization.CultureInfo.InvariantCulture);
        using (var focus = Process.Start(new ProcessStartInfo("xdotool", ["windowfocus", "--sync", id]) { UseShellExecute = false })!)
        {
            Assert.True(focus.WaitForExit(10_000), "xdotool windowfocus did not finish");
        }

        host.Step(50);
        window.CaptureWindow().SavePng(Path.Combine(outDir, "real-100.png"));
        Assert.Equal(1.0, window.Zoom);

        Keys(host, "ctrl+equal");
        Keys(host, "ctrl+equal");
        Assert.Equal(1.25, window.Zoom);
        for (var i = 0; i < 10; i++)
        {
            host.Step(20);
        }

        window.CaptureWindow().SavePng(Path.Combine(outDir, "real-125.png"));
        Keys(host, "ctrl+0");
        Assert.Equal(1.0, window.Zoom);
        Keys(host, "ctrl+minus");
        Assert.Equal(0.9, window.Zoom);
        Keys(host, "ctrl+0");

        var results = new List<PrintResult>();
        window.PrintCompleted += results.Add;
        Keys(host, "ctrl+p");
        for (var i = 0; i < 200 && results.Count == 0; i++)
        {
            host.Step(20);
        }

        Assert.Single(results);
        Assert.False(results[0].Cancelled);
        Assert.NotNull(portal.Printed);
        File.WriteAllBytes(Path.Combine(outDir, "real-print.pdf"), portal.Printed);
        Assert.Contains("Zoom and print", PdfTools.Text(portal.Printed, "real-print-text"));
    }
}
