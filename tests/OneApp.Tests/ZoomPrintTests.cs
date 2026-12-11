#if ONEAPP_HARNESS
using System.Text.Json;
using OnePlatform;
using Xunit;

namespace OneApp.Tests;

/// <summary>Page zoom and printing, driven through the harness the way the keyboard and the print dialog drive them.</summary>
[Collection("Harness listeners")]
public sealed class ZoomPrintTests : IDisposable
{
    private const string Html = """
        <title>Zoom page</title>
        <style>
          body { margin: 0; font: 16px sans-serif }
          /* No line here starts with '#': the file sits in an #if region, where such a line reads as a directive when the harness is off. */
          body { } #box { width: 200px; height: 100px; background: #3b82f6; color: white }
          body { } #btn { display: block; margin-top: 20px; width: 120px; height: 40px }
          body { } #dpr { margin-top: 10px }
          @media (min-resolution: 2dppx) { #box { background: #dc2626 } }
          @media print { #btn { display: none } #box { background: #000 } }
        </style>
        <div id=box>Zoom me</div><button id=btn>Count</button><div id=dpr>ratio</div>
        """;

    private readonly HarnessTests _h = new();

    public void Dispose() => _h.Dispose();

    internal static string Out(string name) => Path.Combine(Environment.GetEnvironmentVariable("ONEAPP_TEST_OUT") ?? Path.Combine(Path.GetTempPath(), "oneapp-test-out"), name);

    private AppHost Start(double zoom = 1, bool shortcuts = true, bool printShortcut = true) =>
        AppHost.Create(new AppOptions(Html)
        {
            Title = "Zoom",
            Width = 800,
            Height = 560,
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Zoom = zoom,
            ZoomShortcuts = shortcuts,
            PrintShortcut = printShortcut,
            Harness = "unix:" + _h.SocketPath("zp"),
        });

    private static string Ctrl => OperatingSystem.IsMacOS() ? "Meta" : "Ctrl";

    private static (int W, int H) PngSize(string path)
    {
        var b = File.ReadAllBytes(path);
        return (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(16)), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(20)));
    }

    [Fact]
    public void ZoomReflowsThePageAndFollowsInHitTestingResolutionAndCaptures()
    {
        using var host = Start();
        var shots = Out("zoom");
        Directory.CreateDirectory(shots);
        HarnessTests.Drive(host, null, async s =>
        {
            foreach (var (zoom, name) in new[] { (0.5, "50"), (1.0, "100"), (2.0, "200") })
            {
                var z = (await s.Call("zoom", "{\"zoom\":" + zoom.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}")).Json;
                Assert.Equal(zoom, z.GetProperty("zoom").GetDouble());
                Assert.Equal(zoom, z.GetProperty("devicePixelRatio").GetDouble());
                // The window keeps its size; the page lays out in window / zoom CSS pixels.
                Assert.Equal(800 / zoom, z.GetProperty("viewport").GetProperty("width").GetDouble());
                Assert.Equal(560 / zoom, z.GetProperty("viewport").GetProperty("height").GetDouble());
                // Lengths in the page are CSS pixels and do not move; the pixels they take do.
                var box = (await s.Call("query", "{\"selector\":\"#btn\"}")).Json.GetProperty("matches")[0].GetProperty("bounds");
                Assert.Equal(120, box.GetProperty("width").GetDouble());
                // Resolution media queries follow the ratio.
                var color = (await s.Call("computed_style", "{\"selector\":\"#box\",\"properties\":[\"background-color\"]}")).Json.ToString();
                Assert.Contains(zoom >= 2 ? "rgb(220, 38, 38)" : "rgb(59, 130, 246)", color);
                var path = Path.Combine(shots, "zoom-" + name + ".png");
                await s.Call("capture", "{\"source\":\"raster\",\"path\":\"" + path.Replace("\\", "\\\\") + "\"}");
                Assert.Equal((800, 560), PngSize(path));
                // The pointer reaches the same element at every zoom: the verbs convert with the page's own scale.
                var hit = (await s.Call("click", "{\"selector\":\"#btn\"}")).Json.ToString();
                Assert.DoesNotContain("covered", hit);
            }

            return 0;
        });

        // The button's pixels at 200% are twice the size they are at 100%: its bounds in a capture, checked on the accessibility tree's boxes below.
        Assert.Equal(2.0, host.MainWindow.Zoom);
        Assert.Equal(2.0, host.MainWindow.Screen.Size.Scale);
    }

    [Fact]
    public void TheShortcutsStepThroughTheLevelsAndAPageOrAnAppCanKeepThem()
    {
        using var host = Start();
        var seen = new List<double>();
        host.MainWindow.ZoomChanged += seen.Add;
        HarnessTests.Drive(host, null, async s =>
        {
            await s.Call("press", "{\"keys\":\"" + Ctrl + "+Equal\"}");
            Assert.Equal(1.1, host.MainWindow.Zoom);
            await s.Call("press", "{\"keys\":\"" + Ctrl + "+Shift+Equal\"}");
            Assert.Equal(1.25, host.MainWindow.Zoom);
            await s.Call("press", "{\"keys\":\"" + Ctrl + "+Minus\"}");
            Assert.Equal(1.1, host.MainWindow.Zoom);
            await s.Call("press", "{\"keys\":\"" + Ctrl + "+Digit0\"}");
            Assert.Equal(1.0, host.MainWindow.Zoom);
            await s.Call("press", "{\"keys\":\"" + Ctrl + "+Minus\",\"repeat\":30}");
            Assert.Equal(0.25, host.MainWindow.Zoom);
            await s.Call("press", "{\"keys\":\"" + Ctrl + "+Equal\",\"repeat\":30}");
            Assert.Equal(5.0, host.MainWindow.Zoom);
            await s.Call("zoom", "{\"step\":\"reset\"}");

            // Ctrl and the wheel: up zooms in. The page does not scroll under it.
            await s.Call("wheel", "{\"selector\":\"#box\",\"dy\":-1,\"modifiers\":\"" + Ctrl + "\"}");
            Assert.Equal(1.1, host.MainWindow.Zoom);
            await s.Call("wheel", "{\"selector\":\"#box\",\"dy\":1,\"modifiers\":\"" + Ctrl + "\"}");
            Assert.Equal(1.0, host.MainWindow.Zoom);

            // A key the page or the app handles first is not a zoom key.
            host.MainWindow.ZoomShortcuts = false;
            await s.Call("press", "{\"keys\":\"" + Ctrl + "+Equal\"}");
            Assert.Equal(1.0, host.MainWindow.Zoom);
            host.MainWindow.ZoomShortcuts = true;
            host.MainWindow.PreviewKey += k => k.Handled = true;
            await s.Call("press", "{\"keys\":\"" + Ctrl + "+Equal\"}");
            Assert.Equal(1.0, host.MainWindow.Zoom);
            return 0;
        });

        Assert.Contains(1.1, seen);
        Assert.Contains(0.25, seen);
        Assert.Throws<ArgumentOutOfRangeException>(() => host.MainWindow.Zoom = 6);
        Assert.Throws<ArgumentOutOfRangeException>(() => host.MainWindow.Zoom = double.NaN);
    }

    [Fact]
    public void AnInitialZoomAndTurnedOffShortcutsComeFromTheOptions()
    {
        using var host = Start(zoom: 1.5, shortcuts: false);
        Assert.Equal(1.5, host.MainWindow.Zoom);
        Assert.False(host.MainWindow.ZoomShortcuts);
        host.Step(10);
        var viewport = host.MainWindow.Screen.Viewport;
        Assert.Equal(800 / 1.5, viewport.Width, 3);
        var inner = host.OpenWindow(new AppWindowOptions("<p>x</p>") { Zoom = 0.5, ZoomShortcuts = true });
        Assert.Equal(0.5, inner.Zoom);
        Assert.True(inner.ZoomShortcuts);
    }

    [Fact]
    public void TheAccessibilityBoxesFollowTheZoom()
    {
        using var host = Start();
        host.Step(10);
        var before = AtspiBox(host);
        host.MainWindow.Zoom = 2;
        host.Step(10);
        var after = AtspiBox(host);
        Assert.Equal(before.W * 2, after.W);
        Assert.Equal(before.H * 2, after.H);
        Assert.Equal(before.Y * 2, after.Y);
    }

    private static (int X, int Y, int W, int H) AtspiBox(AppHost host)
    {
        var next = 0;
        var snapshot = OneApp.Accessibility.AtspiSnapshot.Build(host, "zoom", _ => ++next);
        return snapshot.ById.Values.First(n => n.RoleName == "push button").Box;
    }

    [Fact]
    public void ThePrintVerbLaysTheCurrentPageOutForTheChosenPaperWithItsPrintRules()
    {
        using var host = Start();
        host.Step(10);
        var window = host.MainWindow;
        var order = new List<string>();
        window.BeforePrint += () => order.Add("before");
        window.AfterPrint += () => order.Add("after");
        host.MainWindow.Screen.Interactive!.Events.AddEventListener(OneRender.Interaction.EventTarget.Window, "beforeprint", _ => order.Add("dom-before"));
        host.MainWindow.Screen.Interactive.Events.AddEventListener(OneRender.Interaction.EventTarget.Window, "afterprint", _ => order.Add("dom-after"));
        var dir = Out("print");
        Directory.CreateDirectory(dir);
        var a4 = Path.Combine(dir, "print-a4.pdf");
        var letter = Path.Combine(dir, "print-letter-landscape.pdf");
        var (first, second, cancelled, afterCancel) = HarnessTests.Drive(host, null, async s =>
        {
            var one = (await s.Call("print", "{\"path\":\"" + a4.Replace("\\", "\\\\") + "\"}")).Json;
            var two = (await s.Call("print", "{\"paper\":\"letter\",\"landscape\":true,\"path\":\"" + letter.Replace("\\", "\\\\") + "\"}")).Json;
            var cancel = (await s.Call("print", "{\"cancel\":true}")).Json;
            var status = (await s.Call("print", "{\"action\":\"status\"}")).Json;
            return (one, two, cancel, status);
        });

        Assert.Equal("done", first.GetProperty("state").GetString());
        Assert.False(first.GetProperty("cancelled").GetBoolean());
        Assert.Equal(1, first.GetProperty("pages").GetInt32());
        Assert.Equal(2, second.GetProperty("jobs").GetInt32());
        Assert.True(second.GetProperty("paper").GetProperty("landscape").GetBoolean());
        Assert.True(cancelled.GetProperty("cancelled").GetBoolean());
        Assert.Equal(2, afterCancel.GetProperty("jobs").GetInt32());

        var a4Pdf = File.ReadAllBytes(a4);
        var text = PdfTools.Text(a4Pdf, "printed-a4");
        Assert.Contains("Zoom me", text);
        Assert.DoesNotContain("Count", text);
        Assert.Contains("(A4)", PdfTools.Info(a4Pdf, "Page size", "info-a4"));
        Assert.Contains("792 x 612 pts", PdfTools.Info(File.ReadAllBytes(letter), "Page size", "info-letter"));
        // Before and after bracket every print the person accepted, in the page and for the app; a cancelled dialog prints nothing and says nothing.
        Assert.Equal(["dom-before", "before", "after", "dom-after", "dom-before", "before", "after", "dom-after"], order);
    }

    [Fact]
    public void CtrlPPrintsAndReportsHowItEnded()
    {
        using var host = Start();
        var results = new List<PrintResult>();
        host.MainWindow.PrintCompleted += results.Add;
        HarnessTests.Drive(host, null, async s =>
        {
            await s.Call("press", "{\"keys\":\"" + Ctrl + "+P\"}");
            for (var i = 0; i < 20 && results.Count == 0; i++)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }

            return 0;
        });
        for (var i = 0; i < 20 && results.Count == 0; i++)
        {
            host.Step(10);
        }

        Assert.Single(results);
        Assert.False(results[0].Cancelled);
        Assert.Equal(1, results[0].Pages);
        Assert.Single(host.Shell.Simulation.Printer.Jobs);
    }

    [Fact]
    public void PrintingFromAnotherThreadIsRefusedWithATypedError()
    {
        using var host = Start();
        host.Step(10);
        Task<PrintResult>? refused = null;
        var thread = new Thread(() => refused = host.MainWindow.PrintAsync());
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        Assert.True(refused!.IsFaulted);
        Assert.IsType<InvalidOperationException>(refused.Exception!.InnerException);
    }

    [Fact]
    public async Task PrintAsyncCompletesOnTheLoopThread()
    {
        using var host = Start();
        host.Step(10);
        var task = host.MainWindow.PrintAsync(null, TestContext.Current.CancellationToken);
        for (var i = 0; i < 100 && !task.IsCompleted; i++)
        {
            host.Step(5);
        }

        Assert.True(task.IsCompletedSuccessfully);
        Assert.False((await task).Cancelled);
    }
}
#endif
